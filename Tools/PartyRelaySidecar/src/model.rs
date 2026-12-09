use serde::{Deserialize, Serialize};
use serde_json::Value;
use std::net::Ipv4Addr;
use std::sync::atomic::{AtomicI64, AtomicU64, Ordering};
use std::time::{Duration, Instant};

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
pub enum GroupScope {
    Party,
    Arena,
}

impl GroupScope {
    pub fn parse(text: &str) -> Option<Self> {
        match text.to_ascii_lowercase().as_str() {
            "party" => Some(Self::Party),
            "arena" => Some(Self::Arena),
            _ => None,
        }
    }

    pub fn as_str(self) -> &'static str {
        match self {
            Self::Party => "party",
            Self::Arena => "arena",
        }
    }
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
pub struct GroupKey {
    pub scope: GroupScope,
    pub id: u16,
}

impl GroupKey {
    pub fn display_string(self) -> String {
        format!("{}:{}", self.scope.as_str(), self.id)
    }
}

/// 单调时钟，允许测试模式通过 /v1/test/advance-clock 推进虚拟时间以验证超时重绑与端口冷却。
pub struct RelayClock {
    origin: Instant,
    offset_ns: AtomicI64,
    allow_advance: bool,
}

impl RelayClock {
    pub fn new(allow_advance: bool) -> Self {
        Self {
            origin: Instant::now(),
            offset_ns: AtomicI64::new(0),
            allow_advance,
        }
    }

    #[inline]
    pub fn now_ns(&self) -> u64 {
        let base = self.origin.elapsed().as_nanos() as i128;
        let offset = self.offset_ns.load(Ordering::Relaxed) as i128;
        // 保证最小返回 1，避免与 0（未设置时间戳）冲突。
        (base + offset + 1_000_000).max(1) as u64
    }

    pub fn advance(&self, delta: Duration) -> bool {
        if !self.allow_advance {
            return false;
        }
        let add = delta.as_nanos().min(i64::MAX as u128) as i64;
        self.offset_ns.fetch_add(add, Ordering::Relaxed);
        true
    }

    pub fn uptime_secs(&self) -> f64 {
        self.origin.elapsed().as_secs_f64()
    }
}

/// 进程级数据面原子统计与转发延迟直方图（微秒桶）。
#[derive(Default)]
pub struct GlobalMetrics {
    pub rx_packets: AtomicU64,
    pub rx_bytes: AtomicU64,
    pub tx_packets: AtomicU64,
    pub tx_bytes: AtomicU64,
    pub hot_path_hits: AtomicU64,
    pub slow_path_hits: AtomicU64,
    pub unassigned_drops_total: AtomicU64,
    pub send_failed_total: AtomicU64,
    pub bind_rejects_total: AtomicU64,
    pub source_rebinds_total: AtomicU64,
    pub exhausted_total: AtomicU64,
    // 转发延迟直方图桶：<50us, <200us, <1ms, <5ms, >=5ms
    pub lat_le_50us: AtomicU64,
    pub lat_le_200us: AtomicU64,
    pub lat_le_1ms: AtomicU64,
    pub lat_le_5ms: AtomicU64,
    pub lat_gt_5ms: AtomicU64,
}

impl GlobalMetrics {
    #[inline]
    pub fn record_latency_ns(&self, elapsed_ns: u64) {
        if elapsed_ns <= 50_000 {
            self.lat_le_50us.fetch_add(1, Ordering::Relaxed);
        } else if elapsed_ns <= 200_000 {
            self.lat_le_200us.fetch_add(1, Ordering::Relaxed);
        } else if elapsed_ns <= 1_000_000 {
            self.lat_le_1ms.fetch_add(1, Ordering::Relaxed);
        } else if elapsed_ns <= 5_000_000 {
            self.lat_le_5ms.fetch_add(1, Ordering::Relaxed);
        } else {
            self.lat_gt_5ms.fetch_add(1, Ordering::Relaxed);
        }
    }
}

/// 组级热路径原子计数器，避免每个 UDP 包回锁更新统计。
#[derive(Default)]
pub struct GroupAtomics {
    pub datagrams: AtomicU64,
    pub forwarded: AtomicU64,
    pub drops: AtomicU64,
    pub send_failed: AtomicU64,
    pub last_used_seq: AtomicU64,
}

impl GroupAtomics {
    pub fn take_window(&self) -> (u64, u64, u64, u64) {
        (
            self.datagrams.swap(0, Ordering::Relaxed),
            self.forwarded.swap(0, Ordering::Relaxed),
            self.drops.swap(0, Ordering::Relaxed),
            self.send_failed.swap(0, Ordering::Relaxed),
        )
    }
}

#[derive(Debug, Clone)]
pub struct RelayConfig {
    pub bind_ip: Ipv4Addr,
    pub public_address: Option<Ipv4Addr>,
    pub base_port: u16,
    pub pool_size: u16,
    pub rebind_timeout_secs: u64,
    pub allow_test_clock: bool,
}

// === 控制面 JSON DTO（camelCase，与 SidecarPartyRelayClient 一一对应） ===

#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct HealthResponse {
    pub epoch: String,
    pub pid: u32,
    pub base_port: u16,
    pub pool_size: u16,
    pub bound_ports: usize,
    pub bind_address: String,
    pub public_address: Option<String>,
    pub uptime_sec: f64,
}

#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct EpochResponse {
    pub epoch: String,
}

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct ObserveRequest {
    pub actor: u16,
    pub peer_ip: String,
}

#[derive(Debug, Deserialize, Clone)]
#[serde(rename_all = "camelCase")]
pub struct MemberSpec {
    pub actor: u16,
    pub reported_port: u16,
}

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct RewriteRequest {
    pub scope: String,
    pub group_id: u16,
    pub recipient_actor: u16,
    pub server_ip: String,
    pub members: Vec<MemberSpec>,
}

#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct AssignmentItem {
    pub actor: u16,
    pub relay_port: u16,
}

#[derive(Debug, Serialize, Clone)]
#[serde(rename_all = "camelCase")]
pub struct RelayEventEnvelope {
    pub kind: String,
    pub detail: Value,
}

#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct RewriteResponse {
    pub epoch: String,
    pub allocated: bool,
    pub mode: Option<String>,
    pub assignments: Vec<AssignmentItem>,
    pub events: Vec<RelayEventEnvelope>,
}

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct ReleaseRequest {
    pub scope: String,
    pub group_id: u16,
    pub actors: Vec<u16>,
}

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct SyncGroupSpec {
    pub scope: String,
    pub group_id: u16,
    pub prefer_directed: bool,
    pub server_ip: String,
    pub members: Vec<MemberSpec>,
}

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct SyncRequest {
    pub peers: Vec<ObserveRequest>,
    pub groups: Vec<SyncGroupSpec>,
}

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct DrainEventsRequest {
    pub max_count: Option<usize>,
}

#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct DrainEventsResponse {
    pub epoch: String,
    pub events: Vec<RelayEventEnvelope>,
}

#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct FlushStatsResponse {
    pub epoch: String,
    pub stats: Value,
    pub forward: Vec<Value>,
    pub drop: Vec<Value>,
}

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct AdvanceClockRequest {
    pub seconds: f64,
}
