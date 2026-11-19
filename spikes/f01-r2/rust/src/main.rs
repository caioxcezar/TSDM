use odbc_api::{ConnectionOptions, Environment, handles::Statement, sys::*};
use serde_json::{Value, json};
use std::{
    env, fs,
    io::{self, BufRead, Read},
    ptr::null_mut,
    sync::mpsc,
    time::{Duration, Instant},
};
type Result<T> = std::result::Result<T, Box<dyn std::error::Error + Send + Sync>>;
type Emit<'a> = &'a mut dyn FnMut(Value);

fn check(status: SqlReturn) -> Result<()> {
    if status.0 < 0 {
        Err(format!("ODBC return {}", status.0).into())
    } else {
        Ok(())
    }
}

fn diagnostics(stmt: HStmt, emit: Emit) {
    for rec in 1..=i16::MAX {
        let mut text = [0u16; 4096];
        let mut number = 0;
        let mut state = [0u16; 6];
        let mut len = 0;
        let rc = unsafe {
            SQLGetDiagRecW(
                HandleType::Stmt,
                stmt.as_handle(),
                rec,
                state.as_mut_ptr(),
                &mut number,
                text.as_mut_ptr(),
                4096,
                &mut len,
            )
        };
        if rc.0 != 0 && rc.0 != 1 {
            break;
        }
        let field = |id| {
            let mut v = 0i32;
            unsafe {
                SQLGetDiagFieldW(
                    HandleType::Stmt,
                    stmt.as_handle(),
                    rec,
                    id,
                    (&mut v as *mut i32).cast(),
                    4,
                    null_mut(),
                )
            };
            v
        };
        let mut procname = [0u16; 256];
        unsafe {
            SQLGetDiagFieldW(
                HandleType::Stmt,
                stmt.as_handle(),
                rec,
                -1153,
                procname.as_mut_ptr().cast(),
                512,
                null_mut(),
            )
        };
        let wide = |v: &[u16]| {
            String::from_utf16_lossy(&v[..v.iter().position(|c| *c == 0).unwrap_or(v.len())])
        };
        let name = wide(&procname);
        let msg = wide(&text);
        let severity = field(-1151);
        emit(
            json!({"ev":if severity>=11 || state[0]!=48 || state[1]!=49 && state[1]!=48 {"error"}else{"message"},
            "number":number,"severity":severity,"state":field(-1150),"line":field(-1154),"proc":(!name.is_empty()).then_some(name),"text":msg.strip_prefix("[Microsoft][ODBC Driver 18 for SQL Server][SQL Server]").unwrap_or(&msg)}),
        );
    }
}

fn attr(stmt: HStmt, col: u16, id: Desc) -> Result<String> {
    let mut buf = [0u16; 512];
    let mut len = 0;
    check(unsafe {
        SQLColAttributeW(
            stmt,
            col,
            id,
            buf.as_mut_ptr().cast(),
            1024,
            &mut len,
            null_mut(),
        )
    })?;
    Ok(String::from_utf16_lossy(&buf[..usize::try_from(len)? / 2]))
}

fn display(kind: &str, raw: String, comma: bool) -> String {
    match kind {
        "binary" | "varbinary" | "udt" => format!("0x{raw}"),
        "money" | "smallmoney" => {
            let mut s = raw;
            if s.starts_with('.') {
                s.insert(0, '0')
            } else if s.starts_with("-.") {
                s.insert(1, '0')
            }
            if let Some(dot) = s.find('.') {
                while s.ends_with('0') && s.len() > dot + 3 {
                    s.pop();
                }
            }
            if comma { s.replace('.', ",") } else { s }
        }
        "real" | "float" if comma => raw.replace('.', ","),
        _ => raw,
    }
}

fn batch(stmt: HStmt, sql: &str, emit: Emit, stream_cancel: bool) -> Result<()> {
    let sql: Vec<_> = sql.encode_utf16().collect();
    let mut rc = unsafe { SQLExecDirectW(stmt, sql.as_ptr(), sql.len().try_into()?) };
    let (mut set, mut statement, mut rows) = (0, 0, 0);
    loop {
        if rc == SqlReturn::NO_DATA {
            break;
        }
        if rc != SqlReturn::SUCCESS {
            diagnostics(stmt, emit);
            check(rc)?
        }
        let mut n = 0;
        check(unsafe { SQLNumResultCols(stmt, &mut n) })?;
        if n > 0 {
            let mut cols = Vec::new();
            let mut kinds = Vec::new();
            let comma = env::var("TSDM_CULTURE").as_deref() == Ok("pt-BR");
            for col in 1..=n as u16 {
                let mut nullable = 0;
                check(unsafe {
                    SQLColAttributeW(
                        stmt,
                        col,
                        Desc::Nullable,
                        null_mut(),
                        0,
                        null_mut(),
                        &mut nullable,
                    )
                })?;
                kinds.push(attr(stmt, col, Desc::TypeName)?);
                cols.push(json!({"name":attr(stmt,col,Desc::Name)?,"type":kinds.last(),"nullable":nullable!=0}));
            }
            emit(json!({"ev":"columns","set":set,"cols":cols}));
            loop {
                let rc = unsafe { SQLFetch(stmt) };
                if rc == SqlReturn::NO_DATA {
                    break;
                }
                if rc != SqlReturn::SUCCESS {
                    diagnostics(stmt, emit);
                    check(rc)?
                }
                let mut cells = Vec::with_capacity(n as usize);
                for col in 1..=n as u16 {
                    let mut value = Vec::new();
                    let mut len = 0;
                    loop {
                        let mut buf = [0u16; 1024];
                        let rc = unsafe {
                            SQLGetData(
                                stmt,
                                col,
                                CDataType::WChar,
                                buf.as_mut_ptr().cast(),
                                2048,
                                &mut len,
                            )
                        };
                        if rc.0 < 0 {
                            diagnostics(stmt, emit);
                            check(rc)?
                        }
                        if len == -1 || rc == SqlReturn::NO_DATA {
                            break;
                        }
                        let used = if len < 0 {
                            1023
                        } else {
                            (len as usize / 2).min(1023)
                        };
                        value.extend_from_slice(&buf[..used]);
                        if rc != SqlReturn::SUCCESS_WITH_INFO || (0..2048).contains(&len) {
                            break;
                        }
                    }
                    cells.push((len != -1).then(|| {
                        display(
                            &kinds[col as usize - 1],
                            String::from_utf16_lossy(&value),
                            comma,
                        )
                    }));
                }
                emit(json!({"ev":"row","set":set,"cells":cells}));
                rows += 1;
                if stream_cancel && rows == 10000 {
                    eprintln!("cancel requested");
                    check(unsafe { SQLCancel(stmt) })?;
                }
            }
            emit(json!({"ev":"set_end","set":set}));
            set += 1;
        }
        let mut count = 0;
        check(unsafe { SQLRowCount(stmt, &mut count) })?;
        if count >= 0 {
            emit(json!({"ev":"row_count","stmt":statement,"count":count}));
            statement += 1
        }
        rc = unsafe { SQLMoreResults(stmt) };
    }
    Ok(())
}

fn session(tx: mpsc::SyncSender<Value>) -> Result<()> {
    let args: Vec<_> = env::args().collect();
    let host = args.get(1).ok_or("expected server and SQL file")?;
    let azure = host == "entra";
    if azure {
        for key in ["SERVER", "DATABASE", "TENANT", "CLIENT_ID"] {
            if env::var(format!("TSDM_ENTRA_{key}"))
                .unwrap_or_default()
                .is_empty()
            {
                return Err("incomplete Entra configuration".into());
            }
        }
    }
    if !azure && !["sql2017", "sql2022", "sql2025", "sql2022.f01.test"].contains(&host.as_str()) {
        return Err("unknown fixture".into());
    }
    let password = io::stdin()
        .lock()
        .lines()
        .next()
        .transpose()?
        .unwrap_or_default();
    let auth = if host.ends_with(".test") {
        "Trusted_Connection=Yes".into()
    } else {
        format!("UID=sa;PWD={}", odbc_api::escape_attribute_value(&password))
    };
    let tls = env::var("TLS").unwrap_or("Mandatory".into());
    if !["Strict", "Optional", "Mandatory"].contains(&tls.as_str()) {
        return Err("unknown TLS mode".into());
    }
    let trust = if env::var("TRUST").as_deref() == Ok("1") {
        "Yes"
    } else {
        "No"
    };
    let env = Environment::new()?;
    let opts = ConnectionOptions {
        login_timeout_sec: Some(5),
        ..Default::default()
    };
    let token = azure.then(|| SsAccessToken::from_text(&password));
    let connection = if let Some(token) = token.as_deref() {
        let server = env::var("TSDM_ENTRA_SERVER")?;
        let db = env::var("TSDM_ENTRA_DATABASE")?;
        let profile = format!(
            "Driver={{ODBC Driver 18 for SQL Server}};Server={};Database={};Encrypt=Mandatory;TrustServerCertificate=No",
            odbc_api::escape_attribute_value(&server),
            odbc_api::escape_attribute_value(&db)
        );
        // This is Microsoft's ODBC driver and the token allocation outlives the connection.
        unsafe {
            env.connect_with_connection_string_and_driver_specific_options(
                &profile,
                opts,
                odbc_api::MicrosoftConnectionOptions {
                    access_token: Some(token),
                },
            )
        }
    } else {
        env.connect_with_connection_string(&format!("Driver={{ODBC Driver 18 for SQL Server}};Server={host};{auth};Encrypt={tls};TrustServerCertificate={trust}"),opts)
    };
    let conn = match connection {
        Ok(conn) => conn,
        Err(err) => {
            if let odbc_api::Error::Diagnostics { ref record, .. } = err {
                let text = record.to_string();
                tx.send(json!({"ev":"error","number":record.native_error,"severity":0,"state":0,"line":0,"proc":null,"text":text}))?;
            }
            tx.send(json!({"ev":"batch_end","ok":false}))?;
            return Err(err.into());
        }
    };
    let mode = env::var("MODE").unwrap_or_default();
    let cancel = mode.starts_with("cancel");
    let path = args.get(2).ok_or("missing SQL file")?;
    let query = if path == "-" {
        let mut sql = String::new();
        io::stdin().read_to_string(&mut sql)?;
        sql
    } else {
        fs::read_to_string(path)?
    };
    let mut queries = vec![query];
    if mode == "estimated" {
        queries.insert(0, "SET SHOWPLAN_XML ON".into())
    }
    if cancel {
        queries.insert(0, "SELECT @@SPID".into());
        queries.push("SELECT @@SPID".into())
    }
    for (i, sql) in queries.iter().enumerate() {
        let h = conn.preallocate()?.into_handle();
        if mode == "timeout" {
            check(unsafe {
                SQLSetStmtAttr(
                    h.as_sys(),
                    StatementAttribute::QueryTimeout,
                    1usize as Pointer,
                    0,
                )
            })?
        }
        tx.send(json!({"ev":"timer_start"}))?;
        let start = Instant::now();
        let raw = h.as_sys().0 as usize; // Scoped join keeps the statement alive through SQLCancel.
        let result = std::thread::scope(|s| {
            if mode == "cancel-delay" && i == 1 {
                s.spawn(move || {
                    std::thread::sleep(Duration::from_millis(500));
                    unsafe { SQLCancel(HStmt(raw as Pointer)) };
                });
            }
            batch(
                h.as_sys(),
                sql,
                &mut |ev| tx.send(ev).expect("output consumer"),
                mode == "cancel-stream" && i == 1,
            )
        });
        tx.send(json!({"ev":"batch_end","ok":result.is_ok()}))?;
        eprintln!("batch {i} {:.3} ms", start.elapsed().as_secs_f64() * 1000.);
        if !cancel || i != 1 {
            result?
        }
    }
    Ok(())
}
fn main() -> Result<()> {
    let (tx, rx) = mpsc::sync_channel(128);
    let worker = std::thread::spawn(move || session(tx));
    let summary = env::var_os("SUMMARY").is_some();
    let mut rows = 0;
    let mut start = Instant::now();
    for ev in rx {
        if ev["ev"] == "timer_start" {
            start = Instant::now();
            rows = 0;
            continue;
        }
        if ev["ev"] == "message" {
            eprintln!("diagnostic at {:?}: {}", start.elapsed(), ev["text"]);
        }
        if ev["ev"] == "columns" {
            eprintln!(
                "columns received after {:.3} ms",
                start.elapsed().as_secs_f64() * 1000.
            )
        }
        if ev["ev"] == "row" {
            rows += 1;
            if rows == 1 || rows % 100000 == 0 {
                eprintln!(
                    "rows={rows} elapsed={:?} {}",
                    start.elapsed(),
                    fs::read_to_string("/proc/self/status")?
                        .lines()
                        .find(|s| s.starts_with("VmRSS:"))
                        .unwrap_or("")
                )
            }
        }
        if !summary || ev["ev"] != "row" || rows == 1 {
            println!("{ev}")
        }
        if ev["ev"] == "batch_end" {
            start = Instant::now()
        }
    }
    worker.join().expect("driver worker")
}
