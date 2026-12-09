mod control;
mod model;
mod relay;

use crate::model::RelayConfig;
use crate::relay::RelayEngine;
use socket2::{Domain, Protocol, Socket, Type};
use std::net::{Ipv4Addr, SocketAddr, SocketAddrV4};
use std::sync::Arc;
use std::time::Duration;
use tokio::net::UdpSocket;

const RELAY_SOCKET_BUFFER_BYTES: usize = 4 << 20;
const MAX_DATAGRAM_BYTES: usize = 65535;

struct CliArgs {
    bind_ip: Ipv4Addr,
    public_address: Option<Ipv4Addr>,
    base_port: u16,
    pool_size: u16,
    rebind_timeout_secs: u64,
    control_endpoint: String,
    allow_test_clock: bool,
}

fn parse_args() -> Result<CliArgs, String> {
    let mut bind_ip = Ipv4Addr::UNSPECIFIED;
    let mut public_address: Option<Ipv4Addr> = None;
    let mut base_port: u16 = 30000;
    let mut pool_size: u16 = 128;
    let mut rebind_timeout_secs: u64 = 60;
    let mut control_endpoint = if cfg!(unix) {
        "unix:///run/dnf95/party-relay.sock".to_string()
    } else {
        "http://127.0.0.1:29999".to_string()
    };
    let mut allow_test_clock = false;

    let args: Vec<String> = std::env::args().skip(1).collect();
    let mut i = 0;
    while i < args.len() {
        let key = args[i].as_str();
        match key {
            "--test-clock" => {
                allow_test_clock = true;
                i += 1;
            }
            "--bind-ip" | "--public-address" | "--base-port" | "--pool-size"
            | "--rebind-timeout" | "--control" => {
                if i + 1 >= args.len() {
                    return Err(format!("missing value for {}", key));
                }
                let val = &args[i + 1];
                match key {
                    "--bind-ip" => {
                        bind_ip = val
                            .parse()
                            .map_err(|_| format!("invalid --bind-ip: {}", val))?;
                    }
                    "--public-address" => {
                        if !val.trim().is_empty() {
                            public_address = Some(
                                val.parse()
                                    .map_err(|_| format!("invalid --public-address: {}", val))?,
                            );
                        }
                    }
                    "--base-port" => {
                        base_port = val
                            .parse()
                            .map_err(|_| format!("invalid --base-port: {}", val))?;
                    }
                    "--pool-size" => {
                        pool_size = val
                            .parse()
                            .map_err(|_| format!("invalid --pool-size: {}", val))?;
                    }
                    "--rebind-timeout" => {
                        rebind_timeout_secs = val
                            .parse()
                            .map_err(|_| format!("invalid --rebind-timeout: {}", val))?;
                    }
                    "--control" => {
                        control_endpoint = val.clone();
                    }
                    _ => unreachable!(),
                }
                i += 2;
            }
            "--help" | "-h" => {
                println!(
                    "dnf95-party-relay --bind-ip 0.0.0.0 --public-address <ip> --base-port 30000 --pool-size 128 --rebind-timeout 60 --control unix:///run/dnf95/party-relay.sock"
                );
                std::process::exit(0);
            }
            other => return Err(format!("unknown argument: {}", other)),
        }
    }

    if pool_size == 0 || pool_size > 4096 || (base_port as u32) + (pool_size as u32) - 1 > 65535 {
        return Err(format!(
            "invalid UDP port range: base={} pool={}",
            base_port, pool_size
        ));
    }

    Ok(CliArgs {
        bind_ip,
        public_address,
        base_port,
        pool_size,
        rebind_timeout_secs,
        control_endpoint,
        allow_test_clock,
    })
}

fn resolve_bind_address(requested: Ipv4Addr, public: Option<Ipv4Addr>) -> Ipv4Addr {
    if !requested.is_unspecified() {
        return requested;
    }
    let Some(pub_ip) = public else {
        return requested;
    };
    if std::net::UdpSocket::bind(SocketAddrV4::new(pub_ip, 0)).is_ok() {
        pub_ip
    } else {
        requested
    }
}

#[cfg(windows)]
fn disable_udp_connreset(sock: &Socket) {
    use std::os::windows::io::AsRawSocket;
    const SIO_UDP_CONNRESET: u32 = 0x9800_000C;
    extern "system" {
        fn WSAIoctl(
            s: usize,
            dw_io_control_code: u32,
            lpv_in_buffer: *mut u8,
            cb_in_buffer: u32,
            lpv_out_buffer: *mut u8,
            cb_out_buffer: u32,
            lpcb_bytes_returned: *mut u32,
            lp_overlapped: *mut u8,
            lp_completion_routine: *mut u8,
        ) -> i32;
    }
    let mut enable: u32 = 0;
    let mut returned: u32 = 0;
    unsafe {
        let _ = WSAIoctl(
            sock.as_raw_socket() as usize,
            SIO_UDP_CONNRESET,
            (&mut enable as *mut u32).cast::<u8>(),
            std::mem::size_of::<u32>() as u32,
            std::ptr::null_mut(),
            0,
            &mut returned,
            std::ptr::null_mut(),
            std::ptr::null_mut(),
        );
    }
}

#[cfg(not(windows))]
fn disable_udp_connreset(_sock: &Socket) {}

fn bind_udp_pool(bind_ip: Ipv4Addr, base_port: u16, pool_size: u16) -> Vec<(u16, Arc<UdpSocket>)> {
    let mut bound = Vec::with_capacity(pool_size as usize);
    let mut failed = 0usize;
    for offset in 0..pool_size {
        let port = base_port + offset;
        let result = (|| -> std::io::Result<UdpSocket> {
            let sock = Socket::new(Domain::IPV4, Type::DGRAM, Some(Protocol::UDP))?;
            let _ = sock.set_recv_buffer_size(RELAY_SOCKET_BUFFER_BYTES);
            let _ = sock.set_send_buffer_size(RELAY_SOCKET_BUFFER_BYTES);
            disable_udp_connreset(&sock);
            sock.set_nonblocking(true)?;
            sock.bind(&SocketAddr::V4(SocketAddrV4::new(bind_ip, port)).into())?;
            let std_sock: std::net::UdpSocket = sock.into();
            UdpSocket::from_std(std_sock)
        })();
        match result {
            Ok(udp) => bound.push((port, Arc::new(udp))),
            Err(err) => {
                failed += 1;
                if failed <= 5 {
                    eprintln!("[party-relay] failed to bind UDP {}:{}: {}", bind_ip, port, err);
                }
            }
        }
    }
    eprintln!(
        "[party-relay] bound UDP {}-{} on {}: {}/{}",
        base_port,
        base_port + pool_size - 1,
        bind_ip,
        bound.len(),
        pool_size
    );
    bound
}

#[tokio::main]
async fn main() {
    let cli = match parse_args() {
        Ok(c) => c,
        Err(e) => {
            eprintln!("[party-relay] argument error: {}", e);
            std::process::exit(2);
        }
    };

    let effective_bind = resolve_bind_address(cli.bind_ip, cli.public_address);
    let bound = bind_udp_pool(effective_bind, cli.base_port, cli.pool_size);
    if bound.is_empty() {
        eprintln!("[party-relay] fatal: zero UDP ports bound");
        std::process::exit(1);
    }

    let config = RelayConfig {
        bind_ip: effective_bind,
        public_address: cli.public_address,
        base_port: cli.base_port,
        pool_size: cli.pool_size,
        rebind_timeout_secs: cli.rebind_timeout_secs,
        allow_test_clock: cli.allow_test_clock,
    };
    let engine = RelayEngine::new(config, bound);

    // 为每个已绑定 UDP 端口启动零分配异步接收协程（由 Tokio epoll/IOCP 多核调度）
    for slot in &engine.ports {
        let eng = Arc::clone(&engine);
        let port_idx = slot.index;
        let sock = Arc::clone(&slot.socket);
        tokio::spawn(async move {
            let mut buf = vec![0u8; MAX_DATAGRAM_BYTES];
            loop {
                match sock.recv_from(&mut buf).await {
                    Ok((len, SocketAddr::V4(src))) if len > 0 => {
                        eng.handle_datagram(port_idx, src, &buf[..len]).await;
                    }
                    Ok(_) => continue,
                    Err(err) => {
                        use std::io::ErrorKind;
                        match err.kind() {
                            ErrorKind::ConnectionReset
                            | ErrorKind::WouldBlock
                            | ErrorKind::Interrupted => continue,
                            _ => {
                                tokio::time::sleep(Duration::from_millis(10)).await;
                            }
                        }
                    }
                }
            }
        });
    }

    let control_endpoint = cli.control_endpoint.clone();
    let control_engine = Arc::clone(&engine);
    let control_task = tokio::spawn(async move {
        if let Err(err) = control::serve_control(control_endpoint, control_engine).await {
            eprintln!("[party-relay] control plane failed: {}", err);
            std::process::exit(1);
        }
    });

    wait_for_shutdown_signal().await;
    eprintln!("[party-relay] shutting down cleanly");
    control_task.abort();
    #[cfg(unix)]
    if let Some(uds_path) = cli.control_endpoint.strip_prefix("unix://") {
        let _ = std::fs::remove_file(uds_path);
    }
}

async fn wait_for_shutdown_signal() {
    #[cfg(unix)]
    {
        use tokio::signal::unix::{signal, SignalKind};
        let mut sigterm = signal(SignalKind::terminate()).expect("register SIGTERM");
        tokio::select! {
            _ = tokio::signal::ctrl_c() => {}
            _ = sigterm.recv() => {}
        }
    }
    #[cfg(not(unix))]
    {
        let _ = tokio::signal::ctrl_c().await;
    }
}
