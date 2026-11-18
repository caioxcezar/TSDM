use driver_probe::{Driver, Event, Result, Session};
use std::time::{Duration, Instant};
use tokio::time::timeout;
#[tokio::main]
async fn main() -> Result<()> {
    let mut args = std::env::args().skip(1);
    let port = args.next().unwrap_or("15422".into()).parse()?;
    let sql = args
        .next()
        .unwrap_or("SELECT @@SPID, DB_NAME(), @@VERSION".into());
    let mut session = timeout(Duration::from_secs(10), Session::connect(port)).await??;
    if sql == "cancel" {
        timeout(
            Duration::from_millis(500),
            session.batch("WAITFOR DELAY '00:01:00'", |_| Ok(())),
        )
        .await
        .err()
        .ok_or("WAITFOR completed early")?;
        let start = Instant::now();
        if let Err(err) = timeout(Duration::from_secs(2), session.cancel()).await? {
            eprintln!("attention error: {err}");
            // Probe whether the server still accepts a batch on this session.
            timeout(
                Duration::from_secs(2),
                session.batch("SELECT @@SPID", |event| {
                    println!("reuse {event:?}");
                    Ok(())
                }),
            )
            .await??;
            return Err(err);
        }
        println!("cancel_ms={}", start.elapsed().as_millis());
    }
    if sql == "plan" {
        session.batch("SET SHOWPLAN_XML ON", |_| Ok(())).await?;
    }
    let sql = if sql == "plan" {
        "SELECT id FROM TsdmSpike.dbo.Mixed WHERE id=1"
    } else if sql == "cancel" {
        "SELECT @@SPID"
    } else {
        &sql
    };
    let start = Instant::now();
    let mut rows = 0u64;
    timeout(
        Duration::from_secs(
            std::env::var("TSDM_TIMEOUT")
                .unwrap_or_else(|_| "120".into())
                .parse()?,
        ),
        session.batch(sql, |e| {
            if let Event::Row(_) = e {
                rows += 1;
                if rows == 1 {
                    println!("first_row_ms={}", start.elapsed().as_millis());
                }
            }
            if rows < 4 {
                println!("{e:?}");
            }
            if rows > 0 && rows % 100000 == 0 {
                let status = std::fs::read_to_string("/proc/self/status")?;
                println!(
                    "{rows} {}",
                    status
                        .lines()
                        .find(|s| s.starts_with("VmRSS"))
                        .unwrap_or("")
                );
            }
            Ok(())
        }),
    )
    .await??;
    println!(
        "rows={rows} rows_per_second={:.0}",
        rows as f64 / start.elapsed().as_secs_f64()
    );
    session.close().await
}
