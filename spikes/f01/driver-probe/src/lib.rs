use futures_util::TryStreamExt;
use tiberius::{AuthMethod, Client, ColumnData, Config, EncryptionLevel, QueryItem};
use tokio::net::TcpStream;
use tokio_util::compat::{Compat, TokioAsyncWriteCompatExt};

pub type Error = Box<dyn std::error::Error + Send + Sync>;
pub type Result<T> = std::result::Result<T, Error>;
#[derive(Debug)]
pub enum Event {
    Columns(Vec<String>),
    Row(Vec<Option<String>>),
    Message {
        text: String,
        severity: u8,
        state: u8,
        line: u32,
        procedure: String,
    },
    Count(u64),
}
#[allow(async_fn_in_trait)]
pub trait Driver: Sized {
    async fn connect(port: u16) -> Result<Self>;
    async fn batch(&mut self, sql: &str, emit: impl FnMut(Event) -> Result<()>) -> Result<()>;
    async fn cancel(&mut self) -> Result<()>;
    async fn close(self) -> Result<()>;
}
pub struct Session(Client<Compat<TcpStream>>);
impl Driver for Session {
    async fn connect(port: u16) -> Result<Self> {
        let mut cfg = Config::new();
        cfg.host("127.0.0.1");
        cfg.port(port);
        if let Ok(token) = std::env::var("TSDM_ACCESS_TOKEN") {
            cfg.host(std::env::var("TSDM_ENTRA_SERVER")?);
            cfg.database(std::env::var("TSDM_ENTRA_DATABASE")?);
            cfg.port(1433);
            cfg.authentication(AuthMethod::aad_token(token));
            cfg.encryption(EncryptionLevel::Required);
        } else if let Ok(endpoint) = std::env::var("TSDM_KRB_SERVER") {
            let (host, port) = endpoint.rsplit_once(',').ok_or("expected host,port")?;
            cfg.host(host);
            cfg.port(port.parse()?);
            cfg.authentication(AuthMethod::Integrated);
            if host == "localhost" && std::env::var("TSDM_TRUST").as_deref() == Ok("1") {
                cfg.trust_cert();
            }
            cfg.encryption(EncryptionLevel::Required);
        } else {
            cfg.authentication(AuthMethod::sql_server(
                "sa",
                std::env::var("MSSQL_SA_PASSWORD")?,
            ));
            cfg.encryption(
                match std::env::var("TSDM_TLS").as_deref().unwrap_or("mandatory") {
                    "optional" => EncryptionLevel::Off,
                    "mandatory" => EncryptionLevel::Required,
                    "strict" => EncryptionLevel::Strict,
                    _ => return Err("unknown encryption mode".into()),
                },
            );
            if std::env::var("TSDM_TRUST").as_deref() == Ok("1") {
                cfg.trust_cert();
            }
        }
        let tcp = TcpStream::connect(cfg.get_addr()).await?;
        tcp.set_nodelay(true)?;
        Ok(Self(Client::connect(cfg, tcp.compat_write()).await?))
    }
    async fn batch(&mut self, sql: &str, mut emit: impl FnMut(Event) -> Result<()>) -> Result<()> {
        let mut stream = self.0.simple_query(sql).await?;
        while let Some(item) = stream.try_next().await? {
            emit(match item {
                QueryItem::Metadata(meta) => {
                    Event::Columns(meta.columns().iter().map(|c| c.name().to_owned()).collect())
                }
                QueryItem::Row(row) => Event::Row(
                    row.cells()
                        .map(|(_, v)| match v {
                            ColumnData::String(s) => s.as_deref().map(str::to_owned),
                            ColumnData::I32(n) => n.map(|v| v.to_string()),
                            other => {
                                let s = format!("{other:?}");
                                if s.ends_with("(None)") { None } else { Some(s) }
                            }
                        })
                        .collect(),
                ),
            })?;
        }
        Ok(())
    }
    async fn cancel(&mut self) -> Result<()> {
        Ok(self.0.cancel_query().await?)
    }
    async fn close(self) -> Result<()> {
        Ok(self.0.close().await?)
    }
}
