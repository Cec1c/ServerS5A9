use crate::model::*;
use crate::relay::RelayEngine;
use serde_json::json;
use std::sync::Arc;
use std::time::Duration;
use tokio::io::{AsyncRead, AsyncReadExt, AsyncWrite, AsyncWriteExt};

const MAX_HEADER_BYTES: usize = 16 * 1024;
const MAX_BODY_BYTES: usize = 2 * 1024 * 1024;

pub async fn serve_control(
    endpoint: String,
    engine: Arc<RelayEngine>,
) -> Result<(), Box<dyn std::error::Error + Send + Sync>> {
    if let Some(uds_path) = endpoint.strip_prefix("unix://") {
        #[cfg(unix)]
        {
            use std::path::Path;
            use tokio::net::UnixListener;
            let path = Path::new(uds_path);
            if let Some(parent) = path.parent() {
                let _ = std::fs::create_dir_all(parent);
            }
            if path.exists() {
                let _ = std::fs::remove_file(path);
            }
            let listener = UnixListener::bind(path)?;
            eprintln!("[party-relay] control listening on unix://{}", uds_path);
            loop {
                let (stream, _) = listener.accept().await?;
                let eng = Arc::clone(&engine);
                tokio::spawn(async move {
                    let _ = handle_http_connection(stream, eng).await;
                });
            }
        }
        #[cfg(not(unix))]
        {
            let _ = uds_path;
            return Err("unix:// control socket is only supported on Unix/Linux".into());
        }
    }

    let addr = endpoint
        .strip_prefix("http://")
        .unwrap_or(endpoint.as_str())
        .trim_end_matches('/');
    let listener = tokio::net::TcpListener::bind(addr).await?;
    eprintln!("[party-relay] control listening on http://{}", listener.local_addr()?);
    loop {
        let (stream, _) = listener.accept().await?;
        let _ = stream.set_nodelay(true);
        let eng = Arc::clone(&engine);
        tokio::spawn(async move {
            let _ = handle_http_connection(stream, eng).await;
        });
    }
}

async fn handle_http_connection<S>(mut stream: S, engine: Arc<RelayEngine>) -> std::io::Result<()>
where
    S: AsyncRead + AsyncWrite + Unpin,
{
    let mut buf = Vec::with_capacity(4096);
    let mut tmp = [0u8; 4096];

    loop {
        // 读取直到找到 \r\n\r\n
        let header_end = loop {
            if let Some(pos) = find_header_end(&buf) {
                break pos;
            }
            if buf.len() > MAX_HEADER_BYTES {
                return Ok(());
            }
            let n = stream.read(&mut tmp).await?;
            if n == 0 {
                return Ok(());
            }
            buf.extend_from_slice(&tmp[..n]);
        };

        let header_bytes = &buf[..header_end];
        let header_str = match std::str::from_utf8(header_bytes) {
            Ok(s) => s,
            Err(_) => return Ok(()),
        };
        let mut lines = header_str.split("\r\n");
        let Some(request_line) = lines.next() else {
            return Ok(());
        };
        let mut parts = request_line.split_whitespace();
        let (Some(method), Some(raw_path)) = (parts.next(), parts.next()) else {
            return Ok(());
        };
        let path = raw_path.split('?').next().unwrap_or(raw_path).to_string();
        let method = method.to_string();

        let mut content_length: usize = 0;
        let mut close_after = false;
        for line in lines {
            if let Some((k, v)) = line.split_once(':') {
                if k.eq_ignore_ascii_case("content-length") {
                    content_length = v.trim().parse().unwrap_or(0);
                } else if k.eq_ignore_ascii_case("connection")
                    && v.trim().eq_ignore_ascii_case("close")
                {
                    close_after = true;
                }
            }
        }
        if content_length > MAX_BODY_BYTES {
            write_response(
                &mut stream,
                413,
                "Payload Too Large",
                "application/json",
                b"{\"error\":\"body too large\"}",
                true,
            )
            .await?;
            return Ok(());
        }

        let body_start = header_end + 4;
        while buf.len() < body_start + content_length {
            let n = stream.read(&mut tmp).await?;
            if n == 0 {
                return Ok(());
            }
            buf.extend_from_slice(&tmp[..n]);
        }

        let body = buf[body_start..body_start + content_length].to_vec();
        buf.drain(..body_start + content_length);

        let (status, reason, content_type, resp_body) = dispatch(&engine, &method, &path, &body);
        write_response(
            &mut stream,
            status,
            reason,
            content_type,
            &resp_body,
            close_after,
        )
        .await?;
        if close_after {
            return Ok(());
        }
    }
}

fn find_header_end(buf: &[u8]) -> Option<usize> {
    buf.windows(4).position(|w| w == b"\r\n\r\n")
}

async fn write_response<S: AsyncWrite + Unpin>(
    stream: &mut S,
    status: u16,
    reason: &str,
    content_type: &str,
    body: &[u8],
    close: bool,
) -> std::io::Result<()> {
    let conn = if close { "close" } else { "keep-alive" };
    let header = format!(
        "HTTP/1.1 {} {}\r\nContent-Type: {}\r\nContent-Length: {}\r\nConnection: {}\r\n\r\n",
        status,
        reason,
        content_type,
        body.len(),
        conn
    );
    stream.write_all(header.as_bytes()).await?;
    stream.write_all(body).await?;
    stream.flush().await
}

fn dispatch(
    engine: &RelayEngine,
    method: &str,
    path: &str,
    body: &[u8],
) -> (u16, &'static str, &'static str, Vec<u8>) {
    match (method, path) {
        ("GET", "/v1/health") => ok_json(&engine.health()),
        ("GET", "/v1/metrics") => ok_json(&engine.metrics_json()),
        ("POST", "/v1/observe") => match serde_json::from_slice::<ObserveRequest>(body) {
            Ok(req) => {
                if let Ok(ip) = req.peer_ip.parse() {
                    engine.observe(req.actor, ip);
                }
                ok_json(&EpochResponse {
                    epoch: engine.epoch.clone(),
                })
            }
            Err(e) => bad_request(&e.to_string()),
        },
        ("POST", "/v1/rewrite") => match serde_json::from_slice::<RewriteRequest>(body) {
            Ok(req) => ok_json(&engine.rewrite(req)),
            Err(e) => bad_request(&e.to_string()),
        },
        ("POST", "/v1/release") => match serde_json::from_slice::<ReleaseRequest>(body) {
            Ok(req) => {
                engine.release(&req.scope, req.group_id, &req.actors);
                ok_json(&EpochResponse {
                    epoch: engine.epoch.clone(),
                })
            }
            Err(e) => bad_request(&e.to_string()),
        },
        ("POST", "/v1/sync") => match serde_json::from_slice::<SyncRequest>(body) {
            Ok(req) => {
                engine.sync_shadow(req);
                ok_json(&EpochResponse {
                    epoch: engine.epoch.clone(),
                })
            }
            Err(e) => bad_request(&e.to_string()),
        },
        ("POST", "/v1/events/drain") => {
            let max_count = serde_json::from_slice::<DrainEventsRequest>(body)
                .ok()
                .and_then(|r| r.max_count)
                .unwrap_or(256);
            ok_json(&engine.drain_events(max_count))
        }
        ("POST", "/v1/stats/flush") => ok_json(&engine.flush_stats()),
        ("POST", "/v1/test/advance-clock") => {
            match serde_json::from_slice::<AdvanceClockRequest>(body) {
                Ok(req) if req.seconds >= 0.0 => {
                    if engine
                        .clock
                        .advance(Duration::from_secs_f64(req.seconds))
                    {
                        ok_json(&EpochResponse {
                            epoch: engine.epoch.clone(),
                        })
                    } else {
                        (
                            403,
                            "Forbidden",
                            "application/json",
                            b"{\"error\":\"test clock disabled\"}".to_vec(),
                        )
                    }
                }
                _ => bad_request("invalid seconds"),
            }
        }
        _ => (
            404,
            "Not Found",
            "application/json",
            b"{\"error\":\"not found\"}".to_vec(),
        ),
    }
}

fn ok_json<T: serde::Serialize>(val: &T) -> (u16, &'static str, &'static str, Vec<u8>) {
    let bytes = serde_json::to_vec(val).unwrap_or_else(|_| b"{}".to_vec());
    (200, "OK", "application/json", bytes)
}

fn bad_request(msg: &str) -> (u16, &'static str, &'static str, Vec<u8>) {
    let bytes = serde_json::to_vec(&json!({ "error": msg })).unwrap_or_else(|_| b"{}".to_vec());
    (400, "Bad Request", "application/json", bytes)
}
