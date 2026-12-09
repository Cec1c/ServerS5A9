use crate::model::*;
use serde_json::{json, Value};
use std::collections::{HashMap, HashSet, VecDeque};
use std::net::{Ipv4Addr, SocketAddr, SocketAddrV4};
use std::sync::atomic::{AtomicU64, Ordering};
use std::sync::{Arc, Mutex, RwLock};
use std::time::{Duration, Instant, SystemTime, UNIX_EPOCH};
use tokio::net::UdpSocket;

const MAX_PENDING_FIRST_PACKETS: usize = 4;
const PENDING_FIRST_PACKET_TTL_NS: u64 = 5_000_000_000;
const PORT_REUSE_COOLDOWN_NS: u64 = 30_000_000_000;
const UNTHROTTLED_REJECT_LOGS_PER_WINDOW: u64 = 10;
const MAX_QUEUED_EVENTS: usize = 8192;

/// 有向点对点热路径路由表项：双方均已学习且无待补发首包时激活。
/// 热路径转发仅持该端口独立读锁（无竞争），完全绕过控制面全局锁。
pub struct HotDirectedRoute {
    pub expected_src: SocketAddrV4,
    pub reverse_port_idx: usize,
    pub peer_dst: SocketAddrV4,
    pub last_seen_ns: Arc<AtomicU64>,
    pub group_atomics: Arc<GroupAtomics>,
}

pub struct PortSlot {
    pub index: usize,
    pub socket: Arc<UdpSocket>,
    pub hot_route: RwLock<Option<HotDirectedRoute>>,
}

#[derive(Clone)]
struct PendingPacket {
    payload: Vec<u8>,
    arrived_at_ns: u64,
}

struct RelayLeg {
    from_actor: u16,
    port_idx: usize,
    peer_address: Option<Ipv4Addr>,
    source: Option<SocketAddrV4>,
    last_seen_ns: Arc<AtomicU64>,
    pending: Vec<PendingPacket>,
}

struct RelayMember {
    actor: u16,
    peer_address: Option<Ipv4Addr>,
    reported_port: u16,
    source: Option<SocketAddrV4>,
    last_seen_ns: u64,
}

struct RelayGroupState {
    group: GroupKey,
    shared_port_idx: Option<usize>,
    directed_mode: bool,
    legs: HashMap<(u16, u16), RelayLeg>,
    members: HashMap<u16, RelayMember>,
    atomics: Arc<GroupAtomics>,
    // 慢路径统计（在 core 锁内更新，FlushStats 时与 atomics 合并归零）
    slow_datagrams: u64,
    slow_forwarded: u64,
    slow_no_peer: u64,
    slow_drops: u64,
    slow_unknown_source: u64,
    slow_send_failed: u64,
    slow_bind_rejects: u64,
    slow_source_rebinds: u64,
    reject_logs_in_window: u64,
}

impl RelayGroupState {
    fn new(group: GroupKey) -> Self {
        Self {
            group,
            shared_port_idx: None,
            directed_mode: false,
            legs: HashMap::new(),
            members: HashMap::new(),
            atomics: Arc::new(GroupAtomics::default()),
            slow_datagrams: 0,
            slow_forwarded: 0,
            slow_no_peer: 0,
            slow_drops: 0,
            slow_unknown_source: 0,
            slow_send_failed: 0,
            slow_bind_rejects: 0,
            slow_source_rebinds: 0,
            reject_logs_in_window: 0,
        }
    }

    fn is_active(&self) -> bool {
        self.shared_port_idx.is_some() || !self.legs.is_empty()
    }

    fn touch(&self, seq: u64) {
        self.atomics.last_used_seq.store(seq, Ordering::Relaxed);
    }

    fn last_used(&self) -> u64 {
        self.atomics.last_used_seq.load(Ordering::Relaxed)
    }

    fn reset_window(&mut self) {
        self.slow_datagrams = 0;
        self.slow_forwarded = 0;
        self.slow_no_peer = 0;
        self.slow_drops = 0;
        self.slow_unknown_source = 0;
        self.slow_send_failed = 0;
        self.slow_bind_rejects = 0;
        self.slow_source_rebinds = 0;
        self.reject_logs_in_window = 0;
    }
}

#[derive(Clone, Copy)]
enum PortOwner {
    Free,
    Shared(GroupKey),
    Directed {
        group: GroupKey,
        from_actor: u16,
        to_actor: u16,
    },
}

struct PortMeta {
    number: u16,
    owner: PortOwner,
    released_at_ns: u64,
    last_released_actor: u16,
    last_released_endpoint: Option<SocketAddrV4>,
}

struct RelayCore {
    ports_meta: Vec<PortMeta>,
    groups: HashMap<GroupKey, RelayGroupState>,
    peers: HashMap<u16, Ipv4Addr>,
    directed_alloc_cursor: usize,
    exhausted_window: u64,
    events: VecDeque<RelayEventEnvelope>,
}

impl RelayCore {
    fn push_event(&mut self, kind: &str, detail: Value) {
        if self.events.len() >= MAX_QUEUED_EVENTS {
            self.events.pop_front();
        }
        self.events.push_back(RelayEventEnvelope {
            kind: kind.to_string(),
            detail,
        });
    }
}

pub enum SlowForwardPlan {
    Drop,
    Directed {
        flush_port_idx: Option<usize>,
        flush_target: Option<SocketAddrV4>,
        flush_payloads: Vec<Vec<u8>>,
        forward_port_idx: Option<usize>,
        forward_target: Option<SocketAddrV4>,
        group_atomics: Arc<GroupAtomics>,
    },
    Shared {
        port_idx: usize,
        targets: Vec<SocketAddrV4>,
        group_atomics: Arc<GroupAtomics>,
    },
}

pub struct RelayEngine {
    pub epoch: String,
    pub config: RelayConfig,
    pub clock: RelayClock,
    pub metrics: GlobalMetrics,
    pub ports: Vec<PortSlot>,
    use_sequence: AtomicU64,
    unassigned_drops_window: AtomicU64,
    core: Mutex<RelayCore>,
}

impl RelayEngine {
    pub fn new(config: RelayConfig, bound_sockets: Vec<(u16, Arc<UdpSocket>)>) -> Arc<Self> {
        let now_ms = SystemTime::now()
            .duration_since(UNIX_EPOCH)
            .map(|d| d.as_millis())
            .unwrap_or(0);
        let epoch = format!("{}-{}", std::process::id(), now_ms);

        let mut ports = Vec::with_capacity(bound_sockets.len());
        let mut ports_meta = Vec::with_capacity(bound_sockets.len());
        for (index, (number, socket)) in bound_sockets.into_iter().enumerate() {
            ports.push(PortSlot {
                index,
                socket,
                hot_route: RwLock::new(None),
            });
            ports_meta.push(PortMeta {
                number,
                owner: PortOwner::Free,
                released_at_ns: 0,
                last_released_actor: 0,
                last_released_endpoint: None,
            });
        }

        let allow_advance = config.allow_test_clock;
        Arc::new(Self {
            epoch,
            config,
            clock: RelayClock::new(allow_advance),
            metrics: GlobalMetrics::default(),
            ports,
            use_sequence: AtomicU64::new(0),
            unassigned_drops_window: AtomicU64::new(0),
            core: Mutex::new(RelayCore {
                ports_meta,
                groups: HashMap::new(),
                peers: HashMap::new(),
                directed_alloc_cursor: 0,
                exhausted_window: 0,
                events: VecDeque::with_capacity(256),
            }),
        })
    }

    pub fn health(&self) -> HealthResponse {
        HealthResponse {
            epoch: self.epoch.clone(),
            pid: std::process::id(),
            base_port: self.config.base_port,
            pool_size: self.config.pool_size,
            bound_ports: self.ports.len(),
            bind_address: self.config.bind_ip.to_string(),
            public_address: self.config.public_address.map(|ip| ip.to_string()),
            uptime_sec: (self.clock.uptime_secs() * 1000.0).round() / 1000.0,
        }
    }

    #[inline]
    fn next_seq(&self) -> u64 {
        self.use_sequence.fetch_add(1, Ordering::Relaxed) + 1
    }

    #[inline]
    fn rebind_timeout_ns(&self) -> u64 {
        self.config.rebind_timeout_secs.saturating_mul(1_000_000_000)
    }

    fn clear_hot_route(&self, port_idx: usize) {
        if let Some(slot) = self.ports.get(port_idx) {
            if let Ok(mut guard) = slot.hot_route.write() {
                *guard = None;
            }
        }
    }

    fn refresh_hot_routes_for_pair(&self, state: &RelayGroupState, a: u16, b: u16) {
        let Some(leg_ab) = state.legs.get(&(a, b)) else {
            return;
        };
        let Some(leg_ba) = state.legs.get(&(b, a)) else {
            self.clear_hot_route(leg_ab.port_idx);
            return;
        };
        if let (Some(src_a), Some(src_b)) = (leg_ab.source, leg_ba.source) {
            if leg_ab.pending.is_empty() && leg_ba.pending.is_empty() {
                if let Ok(mut guard) = self.ports[leg_ab.port_idx].hot_route.write() {
                    *guard = Some(HotDirectedRoute {
                        expected_src: src_a,
                        reverse_port_idx: leg_ba.port_idx,
                        peer_dst: src_b,
                        last_seen_ns: Arc::clone(&leg_ab.last_seen_ns),
                        group_atomics: Arc::clone(&state.atomics),
                    });
                }
                if let Ok(mut guard) = self.ports[leg_ba.port_idx].hot_route.write() {
                    *guard = Some(HotDirectedRoute {
                        expected_src: src_b,
                        reverse_port_idx: leg_ab.port_idx,
                        peer_dst: src_a,
                        last_seen_ns: Arc::clone(&leg_ba.last_seen_ns),
                        group_atomics: Arc::clone(&state.atomics),
                    });
                }
                return;
            }
        }
        self.clear_hot_route(leg_ab.port_idx);
        self.clear_hot_route(leg_ba.port_idx);
    }

    pub fn observe(&self, actor: u16, peer_ip: Ipv4Addr) {
        if actor == 0 {
            return;
        }
        let mut core = self.core.lock().unwrap();
        core.peers.insert(actor, peer_ip);
        let mut invalidated_ports = Vec::new();
        for state in core.groups.values_mut() {
            if let Some(member) = state.members.get_mut(&actor) {
                if member.peer_address != Some(peer_ip) {
                    member.peer_address = Some(peer_ip);
                    member.source = None;
                }
            }
            let mut cleared_pairs = Vec::new();
            for (&(from, to), leg) in state.legs.iter_mut() {
                if from != actor || leg.peer_address == Some(peer_ip) {
                    continue;
                }
                leg.peer_address = Some(peer_ip);
                let keep = leg
                    .source
                    .map(|src| is_same_carrier_pool(*src.ip(), peer_ip))
                    .unwrap_or(false);
                if !keep {
                    leg.source = None;
                    invalidated_ports.push(leg.port_idx);
                    cleared_pairs.push((to, from));
                }
            }
            for rev_key in cleared_pairs {
                if let Some(rev) = state.legs.get(&rev_key) {
                    invalidated_ports.push(rev.port_idx);
                }
            }
        }
        drop(core);
        for idx in invalidated_ports {
            self.clear_hot_route(idx);
        }
    }

    pub fn rewrite(&self, req: RewriteRequest) -> RewriteResponse {
        let Some(scope) = GroupScope::parse(&req.scope) else {
            return RewriteResponse {
                epoch: self.epoch.clone(),
                allocated: false,
                mode: None,
                assignments: vec![],
                events: vec![],
            };
        };
        if req.members.is_empty() || self.ports.is_empty() {
            return RewriteResponse {
                epoch: self.epoch.clone(),
                allocated: false,
                mode: None,
                assignments: vec![],
                events: vec![],
            };
        }

        let group = GroupKey {
            scope,
            id: req.group_id,
        };
        let now = self.clock.now_ns();
        let mut inline_events = Vec::new();
        let mut invalidated_ports = Vec::new();

        let mut core = self.core.lock().unwrap();
        let mut distinct_actors = Vec::with_capacity(req.members.len());
        let mut seen = HashSet::with_capacity(req.members.len());
        for m in &req.members {
            if seen.insert(m.actor) {
                distinct_actors.push(m.actor);
            }
        }

        if !core.groups.contains_key(&group) {
            core.groups.insert(group, RelayGroupState::new(group));
        }

        let can_try_directed = {
            let state = core.groups.get(&group).unwrap();
            req.recipient_actor != 0
                && distinct_actors.len() >= 2
                && distinct_actors.contains(&req.recipient_actor)
                && self.ports.len() >= 2
                && (state.directed_mode || state.shared_port_idx.is_none())
        };

        let seq = self.next_seq();
        if can_try_directed
            && self.ensure_directed_legs_locked(
                &mut core,
                group,
                &distinct_actors,
                &req.server_ip,
                now,
                &mut inline_events,
                &mut invalidated_ports,
            )
        {
            let peers_snapshot = core.peers.clone();
            let RelayCore {
                groups, ports_meta, ..
            } = &mut *core;
            let state = groups.get_mut(&group).unwrap();
            state.touch(seq);
            for m in &req.members {
                ensure_member_locked(state, m.actor, m.reported_port, peers_snapshot.get(&m.actor).copied(), now);
            }
            let mut self_fallback_port: u16 = 0;
            let mut assignments = Vec::with_capacity(req.members.len());
            for m in &req.members {
                if m.actor != req.recipient_actor {
                    if let Some(leg) = state.legs.get(&(req.recipient_actor, m.actor)) {
                        let port_num = ports_meta[leg.port_idx].number;
                        if self_fallback_port == 0 {
                            self_fallback_port = port_num;
                        }
                        assignments.push(AssignmentItem {
                            actor: m.actor,
                            relay_port: port_num,
                        });
                    }
                }
            }
            for m in &req.members {
                if m.actor == req.recipient_actor {
                    let own_port = if self_fallback_port != 0 {
                        self_fallback_port
                    } else {
                        m.reported_port
                    };
                    assignments.push(AssignmentItem {
                        actor: m.actor,
                        relay_port: own_port,
                    });
                }
            }
            drop(core);
            for idx in invalidated_ports {
                self.clear_hot_route(idx);
            }
            return RewriteResponse {
                epoch: self.epoch.clone(),
                allocated: true,
                mode: Some("directed".to_string()),
                assignments,
                events: inline_events,
            };
        }

        // 回退至共享端口模式
        self.release_directed_legs_locked(&mut core, group, now, &mut invalidated_ports);
        let Some(port_idx) = self.ensure_shared_port_locked(
            &mut core,
            group,
            &req.server_ip,
            now,
            &mut inline_events,
            &mut invalidated_ports,
        ) else {
            drop(core);
            for idx in invalidated_ports {
                self.clear_hot_route(idx);
            }
            return RewriteResponse {
                epoch: self.epoch.clone(),
                allocated: false,
                mode: None,
                assignments: vec![],
                events: inline_events,
            };
        };

        let shared_port = core.ports_meta[port_idx].number;
        let peers_snapshot = core.peers.clone();
        let state = core.groups.get_mut(&group).unwrap();
        state.touch(seq);
        let mut assignments = Vec::with_capacity(req.members.len());
        for m in &req.members {
            ensure_member_locked(state, m.actor, m.reported_port, peers_snapshot.get(&m.actor).copied(), now);
            assignments.push(AssignmentItem {
                actor: m.actor,
                relay_port: shared_port,
            });
        }
        drop(core);
        for idx in invalidated_ports {
            self.clear_hot_route(idx);
        }
        RewriteResponse {
            epoch: self.epoch.clone(),
            allocated: true,
            mode: Some("shared".to_string()),
            assignments,
            events: inline_events,
        }
    }

    pub fn release(&self, scope_str: &str, group_id: u16, actors: &[u16]) {
        let Some(scope) = GroupScope::parse(scope_str) else {
            return;
        };
        if actors.is_empty() {
            return;
        }
        let group = GroupKey {
            scope,
            id: group_id,
        };
        let now = self.clock.now_ns();
        let mut invalidated_ports = Vec::new();
        {
            let mut core = self.core.lock().unwrap();
            let should_release_group = {
                let RelayCore {
                    groups, ports_meta, ..
                } = &mut *core;
                if let Some(state) = groups.get_mut(&group) {
                    let mut removed_legs = Vec::new();
                    for &actor in actors {
                        state.members.remove(&actor);
                        if !state.legs.is_empty() {
                            let keys: Vec<(u16, u16)> = state
                                .legs
                                .keys()
                                .copied()
                                .filter(|&(from, to)| from == actor || to == actor)
                                .collect();
                            for key in keys {
                                if let Some(leg) = state.legs.remove(&key) {
                                    removed_legs.push((leg.port_idx, leg.from_actor, leg.source));
                                }
                            }
                        }
                    }
                    for (port_idx, from_actor, source) in removed_legs {
                        release_leg_port_meta(&mut ports_meta[port_idx], from_actor, source, now);
                        invalidated_ports.push(port_idx);
                    }
                    state.members.is_empty() || (state.directed_mode && state.members.len() < 2)
                } else {
                    false
                }
            };
            if should_release_group {
                self.release_group_locked(&mut core, group, now, &mut invalidated_ports);
            }
        }
        for idx in invalidated_ports {
            self.clear_hot_route(idx);
        }
    }

    /// 边车重启后接收 C# 客户端全量影子状态重放，立即恢复所有已知成员 IP 与队伍路由。
    pub fn sync_shadow(&self, req: SyncRequest) {
        for peer in req.peers {
            if let Ok(ip) = peer.peer_ip.parse::<Ipv4Addr>() {
                self.observe(peer.actor, ip);
            }
        }
        for group in req.groups {
            if group.members.is_empty() {
                continue;
            }
            let recipient = if group.prefer_directed {
                group.members[0].actor
            } else {
                0
            };
            let _ = self.rewrite(RewriteRequest {
                scope: group.scope,
                group_id: group.group_id,
                recipient_actor: recipient,
                server_ip: group.server_ip,
                members: group.members,
            });
        }
    }

    /// 高频 UDP 数据面入口：优先走零全局锁热路径，未命中时再走完整学习/重绑慢路径。
    pub async fn handle_datagram(&self, port_idx: usize, source: SocketAddrV4, payload: &[u8]) {
        let start = Instant::now();
        self.metrics.rx_packets.fetch_add(1, Ordering::Relaxed);
        self.metrics
            .rx_bytes
            .fetch_add(payload.len() as u64, Ordering::Relaxed);

        let now = self.clock.now_ns();

        // 1. 零全局锁快速路径（有向腿双方已学习且来源精确匹配）
        let hot_target = {
            let slot = &self.ports[port_idx];
            if let Ok(guard) = slot.hot_route.read() {
                if let Some(ref hot) = *guard {
                    if hot.expected_src == source {
                        hot.last_seen_ns.store(now, Ordering::Relaxed);
                        hot.group_atomics.datagrams.fetch_add(1, Ordering::Relaxed);
                        hot.group_atomics
                            .last_used_seq
                            .store(self.next_seq(), Ordering::Relaxed);
                        Some((
                            hot.reverse_port_idx,
                            hot.peer_dst,
                            Arc::clone(&hot.group_atomics),
                        ))
                    } else {
                        None
                    }
                } else {
                    None
                }
            } else {
                None
            }
        };

        if let Some((rev_port_idx, peer_dst, atomics)) = hot_target {
            self.metrics.hot_path_hits.fetch_add(1, Ordering::Relaxed);
            match self.ports[rev_port_idx]
                .socket
                .send_to(payload, SocketAddr::V4(peer_dst))
                .await
            {
                Ok(sent_bytes) => {
                    atomics.forwarded.fetch_add(1, Ordering::Relaxed);
                    self.metrics.tx_packets.fetch_add(1, Ordering::Relaxed);
                    self.metrics
                        .tx_bytes
                        .fetch_add(sent_bytes as u64, Ordering::Relaxed);
                }
                Err(_) => {
                    atomics.drops.fetch_add(1, Ordering::Relaxed);
                    atomics.send_failed.fetch_add(1, Ordering::Relaxed);
                    self.metrics
                        .send_failed_total
                        .fetch_add(1, Ordering::Relaxed);
                }
            }
            self.metrics
                .record_latency_ns(start.elapsed().as_nanos() as u64);
            return;
        }

        // 2. 慢路径（首次学习、重绑、首包缓存补发、共享模式或拒绝）
        self.metrics.slow_path_hits.fetch_add(1, Ordering::Relaxed);
        let plan = self.handle_slow_path(port_idx, source, payload, now);
        match plan {
            SlowForwardPlan::Drop => {}
            SlowForwardPlan::Directed {
                flush_port_idx,
                flush_target,
                flush_payloads,
                forward_port_idx,
                forward_target,
                group_atomics,
            } => {
                let mut attempted: u64 = 0;
                let mut sent: u64 = 0;
                if let (Some(f_idx), Some(f_dst)) = (flush_port_idx, flush_target) {
                    for buffered in &flush_payloads {
                        attempted += 1;
                        match self.ports[f_idx]
                            .socket
                            .send_to(buffered, SocketAddr::V4(f_dst))
                            .await
                        {
                            Ok(n) => {
                                sent += 1;
                                self.metrics.tx_packets.fetch_add(1, Ordering::Relaxed);
                                self.metrics.tx_bytes.fetch_add(n as u64, Ordering::Relaxed);
                            }
                            Err(_) => {
                                self.metrics
                                    .send_failed_total
                                    .fetch_add(1, Ordering::Relaxed);
                            }
                        }
                    }
                }
                if let (Some(fwd_idx), Some(fwd_dst)) = (forward_port_idx, forward_target) {
                    attempted += 1;
                    match self.ports[fwd_idx]
                        .socket
                        .send_to(payload, SocketAddr::V4(fwd_dst))
                        .await
                    {
                        Ok(n) => {
                            sent += 1;
                            self.metrics.tx_packets.fetch_add(1, Ordering::Relaxed);
                            self.metrics.tx_bytes.fetch_add(n as u64, Ordering::Relaxed);
                        }
                        Err(_) => {
                            self.metrics
                                .send_failed_total
                                .fetch_add(1, Ordering::Relaxed);
                        }
                    }
                }
                if attempted > 0 {
                    group_atomics.forwarded.fetch_add(sent, Ordering::Relaxed);
                    let failed = attempted - sent;
                    if failed > 0 {
                        group_atomics.drops.fetch_add(failed, Ordering::Relaxed);
                        group_atomics
                            .send_failed
                            .fetch_add(failed, Ordering::Relaxed);
                    }
                }
            }
            SlowForwardPlan::Shared {
                port_idx: out_idx,
                targets,
                group_atomics,
            } => {
                if !targets.is_empty() {
                    let mut sent: u64 = 0;
                    for target in &targets {
                        match self.ports[out_idx]
                            .socket
                            .send_to(payload, SocketAddr::V4(*target))
                            .await
                        {
                            Ok(n) => {
                                sent += 1;
                                self.metrics.tx_packets.fetch_add(1, Ordering::Relaxed);
                                self.metrics.tx_bytes.fetch_add(n as u64, Ordering::Relaxed);
                            }
                            Err(_) => {
                                self.metrics
                                    .send_failed_total
                                    .fetch_add(1, Ordering::Relaxed);
                            }
                        }
                    }
                    group_atomics.forwarded.fetch_add(sent, Ordering::Relaxed);
                    let failed = targets.len() as u64 - sent;
                    if failed > 0 {
                        group_atomics.drops.fetch_add(failed, Ordering::Relaxed);
                        group_atomics
                            .send_failed
                            .fetch_add(failed, Ordering::Relaxed);
                    }
                }
            }
        }
        self.metrics
            .record_latency_ns(start.elapsed().as_nanos() as u64);
    }

    fn handle_slow_path(
        &self,
        port_idx: usize,
        source: SocketAddrV4,
        payload: &[u8],
        now: u64,
    ) -> SlowForwardPlan {
        let mut core = self.core.lock().unwrap();
        let owner = core.ports_meta[port_idx].owner;
        let port_number = core.ports_meta[port_idx].number;
        let seq = self.next_seq();
        let rebind_timeout_ns = self.rebind_timeout_ns();

        match owner {
            PortOwner::Free => {
                self.unassigned_drops_window.fetch_add(1, Ordering::Relaxed);
                self.metrics
                    .unassigned_drops_total
                    .fetch_add(1, Ordering::Relaxed);
                SlowForwardPlan::Drop
            }
            PortOwner::Directed {
                group,
                from_actor,
                to_actor,
            } => {
                let peers_snapshot = core.peers.clone();
                let port_released_at = core.ports_meta[port_idx].released_at_ns;
                let port_last_actor = core.ports_meta[port_idx].last_released_actor;
                let port_last_ep = core.ports_meta[port_idx].last_released_endpoint;

                let mut pending_events: Vec<(&'static str, Value)> = Vec::new();
                let plan = {
                    let Some(state) = core.groups.get_mut(&group) else {
                        return SlowForwardPlan::Drop;
                    };
                    state.slow_datagrams += 1;
                    state.touch(seq);

                    let current_source = state
                        .legs
                        .get(&(from_actor, to_actor))
                        .and_then(|leg| leg.source);

                    if current_source == Some(source) {
                        if let Some(leg) = state.legs.get_mut(&(from_actor, to_actor)) {
                            leg.last_seen_ns.store(now, Ordering::Relaxed);
                        }
                    } else {
                        let observed_peer = state
                            .legs
                            .get(&(from_actor, to_actor))
                            .and_then(|leg| leg.peer_address)
                            .or_else(|| peers_snapshot.get(&from_actor).copied());
                        if let (Some(leg), Some(obs)) =
                            (state.legs.get_mut(&(from_actor, to_actor)), observed_peer)
                        {
                            leg.peer_address = Some(obs);
                        }

                        let reject_reason = validate_directed_incoming(
                            port_released_at,
                            port_last_actor,
                            port_last_ep,
                            state,
                            from_actor,
                            to_actor,
                            source,
                            observed_peer,
                            &peers_snapshot,
                            now,
                            rebind_timeout_ns,
                        );
                        if let Some(reason) = reject_reason {
                            state.slow_drops += 1;
                            state.slow_unknown_source += 1;
                            state.slow_bind_rejects += 1;
                            self.metrics
                                .bind_rejects_total
                                .fetch_add(1, Ordering::Relaxed);
                            if should_log_reject(state) {
                                pending_events.push((
                                    "party_relay_bind_reject",
                                    json!({
                                        "Group": group.display_string(),
                                        "Port": port_number,
                                        "Address": source.ip().to_string(),
                                        "PeerPort": source.port(),
                                        "Actor": from_actor,
                                        "Reason": reason
                                    }),
                                ));
                            }
                            for (kind, detail) in pending_events {
                                core.push_event(kind, detail);
                            }
                            return SlowForwardPlan::Drop;
                        }

                        if let Some(leg) = state.legs.get_mut(&(from_actor, to_actor)) {
                            if let Some(previous) = leg.source {
                                let last_seen = leg.last_seen_ns.load(Ordering::Relaxed);
                                let interval = elapsed_seconds(last_seen, now);
                                leg.source = Some(source);
                                leg.last_seen_ns.store(now, Ordering::Relaxed);
                                state.slow_source_rebinds += 1;
                                self.metrics
                                    .source_rebinds_total
                                    .fetch_add(1, Ordering::Relaxed);
                                pending_events.push((
                                    "party_relay_rebind",
                                    json!({
                                        "Group": group.display_string(),
                                        "Port": port_number,
                                        "Actor": from_actor,
                                        "OldAddress": previous.ip().to_string(),
                                        "OldPort": previous.port(),
                                        "NewAddress": source.ip().to_string(),
                                        "NewPort": source.port(),
                                        "IntervalSeconds": (interval * 1000.0).round() / 1000.0,
                                        "Reason": "directed-rebind"
                                    }),
                                ));
                                pending_events.push((
                                    "party_relay_peer",
                                    json!({
                                        "Group": group.display_string(),
                                        "Port": port_number,
                                        "Actor": from_actor,
                                        "Address": source.ip().to_string(),
                                        "PeerPort": source.port(),
                                        "State": "rebound"
                                    }),
                                ));
                            } else {
                                leg.source = Some(source);
                                leg.last_seen_ns.store(now, Ordering::Relaxed);
                                pending_events.push((
                                    "party_relay_peer",
                                    json!({
                                        "Group": group.display_string(),
                                        "Port": port_number,
                                        "Actor": from_actor,
                                        "Address": source.ip().to_string(),
                                        "PeerPort": source.port(),
                                        "State": "learned"
                                    }),
                                ));
                            }
                        }
                    }

                    let mut flush_port_idx = None;
                    let mut flush_target = None;
                    let mut flush_payloads = Vec::new();
                    let mut forward_port_idx = None;
                    let mut forward_target = None;

                    let leg_port_idx = state
                        .legs
                        .get(&(from_actor, to_actor))
                        .map(|l| l.port_idx)
                        .unwrap_or(port_idx);

                    if let Some(reverse) = state.legs.get_mut(&(to_actor, from_actor)) {
                        if !reverse.pending.is_empty() {
                            flush_port_idx = Some(leg_port_idx);
                            flush_target = Some(source);
                            for queued in reverse.pending.drain(..) {
                                if now.saturating_sub(queued.arrived_at_ns)
                                    <= PENDING_FIRST_PACKET_TTL_NS
                                {
                                    flush_payloads.push(queued.payload);
                                }
                            }
                        }
                        if let Some(peer_ep) = reverse.source {
                            forward_port_idx = Some(reverse.port_idx);
                            forward_target = Some(peer_ep);
                        } else {
                            state.slow_no_peer += 1;
                            if let Some(leg) = state.legs.get_mut(&(from_actor, to_actor)) {
                                if leg.pending.len() >= MAX_PENDING_FIRST_PACKETS {
                                    leg.pending.remove(0);
                                }
                                leg.pending.push(PendingPacket {
                                    payload: payload.to_vec(),
                                    arrived_at_ns: now,
                                });
                            }
                        }
                    } else {
                        state.slow_no_peer += 1;
                    }

                    // 尝试激活/刷新热路径快表
                    self.refresh_hot_routes_for_pair(state, from_actor, to_actor);

                    SlowForwardPlan::Directed {
                        flush_port_idx,
                        flush_target,
                        flush_payloads,
                        forward_port_idx,
                        forward_target,
                        group_atomics: Arc::clone(&state.atomics),
                    }
                };

                for (kind, detail) in pending_events {
                    core.push_event(kind, detail);
                }
                plan
            }
            PortOwner::Shared(group) => {
                let mut pending_events: Vec<(&'static str, Value)> = Vec::new();
                let plan = {
                    let Some(state) = core.groups.get_mut(&group) else {
                        return SlowForwardPlan::Drop;
                    };
                    state.slow_datagrams += 1;
                    state.touch(seq);

                    let resolved = resolve_shared_sender(
                        state,
                        source,
                        now,
                        rebind_timeout_ns,
                        group,
                        port_number,
                        &mut pending_events,
                    );
                    match resolved {
                        SharedResolve::Matched {
                            actor,
                            rebound,
                        } => {
                            if rebound {
                                self.metrics
                                    .source_rebinds_total
                                    .fetch_add(1, Ordering::Relaxed);
                            }
                            let mut seen_targets = HashSet::new();
                            let mut targets = Vec::new();
                            for member in state.members.values() {
                                if member.actor == actor {
                                    continue;
                                }
                                if let Some(dst) = member.source {
                                    if seen_targets.insert(dst) {
                                        targets.push(dst);
                                    }
                                }
                            }
                            if targets.is_empty() {
                                state.slow_no_peer += 1;
                            }
                            SlowForwardPlan::Shared {
                                port_idx,
                                targets,
                                group_atomics: Arc::clone(&state.atomics),
                            }
                        }
                        SharedResolve::Rejected { reason, actor } => {
                            state.slow_drops += 1;
                            state.slow_unknown_source += 1;
                            if let Some(reason_str) = reason {
                                state.slow_bind_rejects += 1;
                                self.metrics
                                    .bind_rejects_total
                                    .fetch_add(1, Ordering::Relaxed);
                                if should_log_reject(state) {
                                    pending_events.push((
                                        "party_relay_bind_reject",
                                        json!({
                                            "Group": group.display_string(),
                                            "Port": port_number,
                                            "Address": source.ip().to_string(),
                                            "PeerPort": source.port(),
                                            "Actor": actor,
                                            "Reason": reason_str
                                        }),
                                    ));
                                }
                            }
                            SlowForwardPlan::Drop
                        }
                    }
                };
                for (kind, detail) in pending_events {
                    core.push_event(kind, detail);
                }
                plan
            }
        }
    }

    pub fn drain_events(&self, max_count: usize) -> DrainEventsResponse {
        let limit = max_count.clamp(1, 1024);
        let mut core = self.core.lock().unwrap();
        let take = core.events.len().min(limit);
        let mut events = Vec::with_capacity(take);
        for _ in 0..take {
            if let Some(ev) = core.events.pop_front() {
                events.push(ev);
            }
        }
        DrainEventsResponse {
            epoch: self.epoch.clone(),
            events,
        }
    }

    pub fn flush_stats(&self) -> FlushStatsResponse {
        let unassigned = self.unassigned_drops_window.swap(0, Ordering::Relaxed);
        let mut core = self.core.lock().unwrap();
        let exhausted = core.exhausted_window;
        core.exhausted_window = 0;

        let pool_used = core
            .ports_meta
            .iter()
            .filter(|p| !matches!(p.owner, PortOwner::Free))
            .count();

        let mut unlearned_total: u64 = 0;
        let mut bind_rejects_total: u64 = 0;
        let mut forward_list = Vec::new();
        let mut drop_list = Vec::new();

        let ports_numbers: Vec<u16> = core.ports_meta.iter().map(|p| p.number).collect();

        for state in core.groups.values_mut() {
            let (hot_dgrams, hot_fwd, hot_drops, hot_send_fail) = state.atomics.take_window();
            let datagrams = state.slow_datagrams + hot_dgrams;
            let forwarded = state.slow_forwarded + hot_fwd;
            let drops = state.slow_drops + hot_drops;
            let send_failed = state.slow_send_failed + hot_send_fail;
            let no_peer = state.slow_no_peer;
            let unknown_source = state.slow_unknown_source;
            let source_rebinds = state.slow_source_rebinds;
            let bind_rejects = state.slow_bind_rejects;

            let learned = if state.directed_mode {
                state.legs.values().filter(|l| l.source.is_some()).count()
            } else {
                state
                    .members
                    .values()
                    .filter(|m| m.source.is_some())
                    .count()
            };
            let total_endpoints = if state.directed_mode {
                state.legs.len()
            } else {
                state.members.len()
            };
            let unlearned = total_endpoints.saturating_sub(learned) as u64;
            unlearned_total += unlearned;
            bind_rejects_total += bind_rejects;

            if datagrams != 0 || forwarded != 0 || no_peer != 0 || drops != 0 {
                let display_port = state
                    .shared_port_idx
                    .map(|idx| ports_numbers[idx])
                    .or_else(|| state.legs.values().map(|l| ports_numbers[l.port_idx]).min())
                    .unwrap_or(0);
                forward_list.push(json!({
                    "Group": state.group.display_string(),
                    "Port": display_port,
                    "Mode": if state.directed_mode { "directed" } else { "shared" },
                    "Legs": state.legs.len(),
                    "Members": state.members.len(),
                    "Unlearned": unlearned,
                    "PeersLearned": learned,
                    "Datagrams": datagrams,
                    "Forwarded": forwarded,
                    "NoPeer": no_peer,
                    "SourceRebinds": source_rebinds,
                    "BindRejects": bind_rejects
                }));
                if drops != 0 {
                    drop_list.push(json!({
                        "Group": state.group.display_string(),
                        "Port": display_port,
                        "Dropped": drops,
                        "UnknownSource": unknown_source,
                        "SendFailed": send_failed
                    }));
                }
            }
            state.reset_window();
        }

        if unassigned != 0 {
            drop_list.push(json!({
                "Group": "unassigned",
                "Dropped": unassigned,
                "Reason": "unassigned-port"
            }));
        }

        let stats = json!({
            "PoolUsed": pool_used,
            "PoolSize": self.config.pool_size,
            "BoundPorts": self.ports.len(),
            "ExhaustedCount": exhausted,
            "Unlearned": unlearned_total,
            "BindRejects": bind_rejects_total
        });

        FlushStatsResponse {
            epoch: self.epoch.clone(),
            stats,
            forward: forward_list,
            drop: drop_list,
        }
    }

    pub fn metrics_json(&self) -> Value {
        let core = self.core.lock().unwrap();
        let active_groups = core.groups.values().filter(|g| g.is_active()).count();
        let active_legs: usize = core.groups.values().map(|g| g.legs.len()).sum();
        let pool_used = core
            .ports_meta
            .iter()
            .filter(|p| !matches!(p.owner, PortOwner::Free))
            .count();
        let queued_events = core.events.len();
        drop(core);

        json!({
            "epoch": self.epoch,
            "uptimeSec": (self.clock.uptime_secs() * 1000.0).round() / 1000.0,
            "poolSize": self.config.pool_size,
            "boundPorts": self.ports.len(),
            "poolUsed": pool_used,
            "activeGroups": active_groups,
            "activeLegs": active_legs,
            "queuedEvents": queued_events,
            "rxPackets": self.metrics.rx_packets.load(Ordering::Relaxed),
            "rxBytes": self.metrics.rx_bytes.load(Ordering::Relaxed),
            "txPackets": self.metrics.tx_packets.load(Ordering::Relaxed),
            "txBytes": self.metrics.tx_bytes.load(Ordering::Relaxed),
            "hotPathHits": self.metrics.hot_path_hits.load(Ordering::Relaxed),
            "slowPathHits": self.metrics.slow_path_hits.load(Ordering::Relaxed),
            "unassignedDrops": self.metrics.unassigned_drops_total.load(Ordering::Relaxed),
            "sendFailed": self.metrics.send_failed_total.load(Ordering::Relaxed),
            "bindRejects": self.metrics.bind_rejects_total.load(Ordering::Relaxed),
            "sourceRebinds": self.metrics.source_rebinds_total.load(Ordering::Relaxed),
            "exhaustedCount": self.metrics.exhausted_total.load(Ordering::Relaxed),
            "latencyBuckets": {
                "le50us": self.metrics.lat_le_50us.load(Ordering::Relaxed),
                "le200us": self.metrics.lat_le_200us.load(Ordering::Relaxed),
                "le1ms": self.metrics.lat_le_1ms.load(Ordering::Relaxed),
                "le5ms": self.metrics.lat_le_5ms.load(Ordering::Relaxed),
                "gt5ms": self.metrics.lat_gt_5ms.load(Ordering::Relaxed)
            }
        })
    }

    // === 内部端口池分配与 LRU 回收（与 PartyRelayService.cs 逐分支对齐） ===

    fn ensure_directed_legs_locked(
        &self,
        core: &mut RelayCore,
        group: GroupKey,
        actors: &[u16],
        server_ip: &str,
        now: u64,
        events: &mut Vec<RelayEventEnvelope>,
        invalidated_ports: &mut Vec<usize>,
    ) -> bool {
        let missing = {
            let state = core.groups.get(&group).unwrap();
            let mut list = Vec::new();
            for (i, &from) in actors.iter().enumerate() {
                for (j, &to) in actors.iter().enumerate() {
                    if i == j {
                        continue;
                    }
                    if !state.legs.contains_key(&(from, to)) {
                        list.push((from, to));
                    }
                }
            }
            list
        };

        if missing.is_empty() {
            core.groups.get_mut(&group).unwrap().directed_mode = true;
            return true;
        }
        if missing.len() > core.ports_meta.len() {
            return false;
        }

        let mut acquired = Vec::with_capacity(missing.len());
        for _ in 0..missing.len() {
            let Some(port_idx) = self.try_allocate_port_locked(
                core,
                group,
                server_ip,
                now,
                &acquired,
                true,
                events,
                invalidated_ports,
            ) else {
                return false;
            };
            acquired.push(port_idx);
        }

        let peers_snapshot = core.peers.clone();
        for ((from, to), port_idx) in missing.into_iter().zip(acquired.into_iter()) {
            core.ports_meta[port_idx].owner = PortOwner::Directed {
                group,
                from_actor: from,
                to_actor: to,
            };
            let port_num = core.ports_meta[port_idx].number;
            invalidated_ports.push(port_idx);
            let leg = RelayLeg {
                from_actor: from,
                port_idx,
                peer_address: peers_snapshot.get(&from).copied(),
                source: None,
                last_seen_ns: Arc::new(AtomicU64::new(now)),
                pending: Vec::new(),
            };
            let state = core.groups.get_mut(&group).unwrap();
            state.directed_mode = true;
            state.legs.insert((from, to), leg);
            events.push(RelayEventEnvelope {
                kind: "party_relay_alloc".to_string(),
                detail: json!({
                    "State": "allocated",
                    "Group": group.display_string(),
                    "Port": port_num,
                    "PublicAddress": server_ip,
                    "ReclaimedGroup": Value::Null
                }),
            });
        }
        true
    }

    fn ensure_shared_port_locked(
        &self,
        core: &mut RelayCore,
        group: GroupKey,
        server_ip: &str,
        now: u64,
        events: &mut Vec<RelayEventEnvelope>,
        invalidated_ports: &mut Vec<usize>,
    ) -> Option<usize> {
        if let Some(current) = core.groups.get(&group).and_then(|s| s.shared_port_idx) {
            return Some(current);
        }
        let port_idx = self.try_allocate_port_locked(
            core,
            group,
            server_ip,
            now,
            &[],
            false,
            events,
            invalidated_ports,
        )?;
        core.ports_meta[port_idx].owner = PortOwner::Shared(group);
        let port_num = core.ports_meta[port_idx].number;
        invalidated_ports.push(port_idx);
        if let Some(state) = core.groups.get_mut(&group) {
            state.shared_port_idx = Some(port_idx);
        }
        events.push(RelayEventEnvelope {
            kind: "party_relay_alloc".to_string(),
            detail: json!({
                "State": "allocated",
                "Group": group.display_string(),
                "Port": port_num,
                "PublicAddress": server_ip,
                "ReclaimedGroup": Value::Null
            }),
        });
        Some(port_idx)
    }

    fn try_allocate_port_locked(
        &self,
        core: &mut RelayCore,
        requester: GroupKey,
        server_ip: &str,
        now: u64,
        exclude: &[usize],
        prefer_fresh: bool,
        events: &mut Vec<RelayEventEnvelope>,
        invalidated_ports: &mut Vec<usize>,
    ) -> Option<usize> {
        if let Some(free) = try_pick_free_port(core, exclude, prefer_fresh, now) {
            return Some(free);
        }
        loop {
            let mut victim: Option<(GroupKey, u64, u16)> = None;
            let mut active_groups: usize = 0;
            for (&g_key, candidate) in &core.groups {
                if candidate.is_active() {
                    active_groups += 1;
                } else {
                    continue;
                }
                if g_key == requester {
                    continue;
                }
                let lu = candidate.last_used();
                let sample_port = candidate
                    .shared_port_idx
                    .map(|i| core.ports_meta[i].number)
                    .or_else(|| {
                        candidate
                            .legs
                            .values()
                            .next()
                            .map(|l| core.ports_meta[l.port_idx].number)
                    })
                    .unwrap_or(0);
                if victim.map(|v| lu < v.1).unwrap_or(true) {
                    victim = Some((g_key, lu, sample_port));
                }
            }
            let (victim_key, _, sample_port) = victim?;
            core.exhausted_window += 1;
            self.metrics.exhausted_total.fetch_add(1, Ordering::Relaxed);
            events.push(RelayEventEnvelope {
                kind: "party_relay_exhausted".to_string(),
                detail: json!({
                    "Group": requester.display_string(),
                    "ReclaimedGroup": victim_key.display_string(),
                    "Port": sample_port,
                    "PoolSize": self.config.pool_size,
                    "BoundPorts": self.ports.len(),
                    "ActiveGroups": active_groups
                }),
            });
            events.push(RelayEventEnvelope {
                kind: "party_relay_alloc".to_string(),
                detail: json!({
                    "State": "reclaimed",
                    "Group": requester.display_string(),
                    "Port": sample_port,
                    "PublicAddress": server_ip,
                    "ReclaimedGroup": victim_key.display_string()
                }),
            });
            self.release_group_locked(core, victim_key, now, invalidated_ports);
            if let Some(reclaimed) = try_pick_free_port(core, exclude, prefer_fresh, now) {
                return Some(reclaimed);
            }
        }
    }

    fn release_directed_legs_locked(
        &self,
        core: &mut RelayCore,
        group: GroupKey,
        now: u64,
        invalidated_ports: &mut Vec<usize>,
    ) {
        let removed: Vec<(usize, u16, Option<SocketAddrV4>)> =
            if let Some(state) = core.groups.get_mut(&group) {
                state.directed_mode = false;
                state
                    .legs
                    .drain()
                    .map(|(_, l)| (l.port_idx, l.from_actor, l.source))
                    .collect()
            } else {
                Vec::new()
            };
        for (port_idx, from_actor, source) in removed {
            release_leg_port_meta(&mut core.ports_meta[port_idx], from_actor, source, now);
            invalidated_ports.push(port_idx);
        }
    }

    fn release_group_locked(
        &self,
        core: &mut RelayCore,
        group: GroupKey,
        now: u64,
        invalidated_ports: &mut Vec<usize>,
    ) {
        self.release_directed_legs_locked(core, group, now, invalidated_ports);
        if let Some(state) = core.groups.remove(&group) {
            if let Some(port_idx) = state.shared_port_idx {
                if matches!(core.ports_meta[port_idx].owner, PortOwner::Shared(g) if g == group) {
                    core.ports_meta[port_idx].owner = PortOwner::Free;
                    invalidated_ports.push(port_idx);
                }
            }
        }
    }
}

fn try_pick_free_port(
    core: &mut RelayCore,
    exclude: &[usize],
    prefer_fresh: bool,
    now: u64,
) -> Option<usize> {
    let count = core.ports_meta.len();
    if count == 0 {
        return None;
    }
    if !prefer_fresh {
        for (idx, meta) in core.ports_meta.iter().enumerate() {
            if !matches!(meta.owner, PortOwner::Free) {
                continue;
            }
            if exclude.contains(&idx) {
                continue;
            }
            return Some(idx);
        }
        return None;
    }

    let start = core.directed_alloc_cursor % count;
    let mut oldest_cooling: Option<(usize, u64)> = None;
    for offset in 0..count {
        let idx = (start + offset) % count;
        let meta = &core.ports_meta[idx];
        if !matches!(meta.owner, PortOwner::Free) {
            continue;
        }
        if exclude.contains(&idx) {
            continue;
        }
        if meta.released_at_ns == 0
            || now.saturating_sub(meta.released_at_ns) >= PORT_REUSE_COOLDOWN_NS
        {
            core.directed_alloc_cursor = (idx + 1) % count;
            return Some(idx);
        }
        if oldest_cooling
            .map(|(_, rel)| meta.released_at_ns < rel)
            .unwrap_or(true)
        {
            oldest_cooling = Some((idx, meta.released_at_ns));
        }
    }
    if let Some((idx, _)) = oldest_cooling {
        core.directed_alloc_cursor = (idx + 1) % count;
        return Some(idx);
    }
    None
}

fn release_leg_port_meta(
    meta: &mut PortMeta,
    from_actor: u16,
    source: Option<SocketAddrV4>,
    now: u64,
) {
    meta.owner = PortOwner::Free;
    meta.released_at_ns = now;
    meta.last_released_actor = from_actor;
    meta.last_released_endpoint = source;
}

fn ensure_member_locked(
    state: &mut RelayGroupState,
    actor: u16,
    reported_port: u16,
    observed_peer: Option<Ipv4Addr>,
    now: u64,
) {
    if let Some(member) = state.members.get_mut(&actor) {
        member.reported_port = reported_port;
        if member.peer_address.is_none() {
            member.peer_address = observed_peer;
        }
        return;
    }
    state.members.insert(
        actor,
        RelayMember {
            actor,
            peer_address: observed_peer,
            reported_port,
            source: None,
            last_seen_ns: now,
        },
    );
}

#[allow(clippy::too_many_arguments)]
fn validate_directed_incoming(
    port_released_at: u64,
    port_last_actor: u16,
    port_last_ep: Option<SocketAddrV4>,
    state: &RelayGroupState,
    from_actor: u16,
    to_actor: u16,
    incoming: SocketAddrV4,
    observed_peer: Option<Ipv4Addr>,
    peers: &HashMap<u16, Ipv4Addr>,
    now: u64,
    rebind_timeout_ns: u64,
) -> Option<&'static str> {
    if let Some(stale) = port_last_ep {
        if stale == incoming
            && port_last_actor != from_actor
            && now.saturating_sub(port_released_at) < PORT_REUSE_COOLDOWN_NS
        {
            return Some("stale-source");
        }
    }

    for other in state.legs.values() {
        if other.from_actor == from_actor {
            continue;
        }
        if other.source == Some(incoming) {
            return Some("foreign-address");
        }
    }

    let Some(obs) = observed_peer else {
        return None;
    };
    if is_same_carrier_pool(obs, *incoming.ip()) {
        return None;
    }
    if obs.is_loopback() || incoming.ip().is_loopback() {
        return Some("foreign-address");
    }

    for member in state.members.values() {
        if member.actor == from_actor {
            continue;
        }
        let other_peer = member
            .peer_address
            .or_else(|| peers.get(&member.actor).copied());
        if let Some(op) = other_peer {
            if is_same_carrier_pool(op, *incoming.ip()) {
                return Some("foreign-address");
            }
        }
    }

    let Some(leg) = state.legs.get(&(from_actor, to_actor)) else {
        return Some("foreign-address");
    };
    let Some(current) = leg.source else {
        return None;
    };
    if is_same_carrier_pool(*current.ip(), *incoming.ip()) {
        return None;
    }
    let last_seen = leg.last_seen_ns.load(Ordering::Relaxed);
    if rebind_timeout_ns > 0 && now.saturating_sub(last_seen) >= rebind_timeout_ns {
        return None;
    }
    Some("foreign-address")
}

enum SharedResolve {
    Matched { actor: u16, rebound: bool },
    Rejected { reason: Option<&'static str>, actor: u16 },
}

fn resolve_shared_sender(
    state: &mut RelayGroupState,
    source: SocketAddrV4,
    now: u64,
    rebind_timeout_ns: u64,
    group: GroupKey,
    port_number: u16,
    events: &mut Vec<(&'static str, Value)>,
) -> SharedResolve {
    // 1. 精确命中已学习来源
    if let Some(actor) = state
        .members
        .values()
        .find(|m| m.source == Some(source))
        .map(|m| m.actor)
    {
        if let Some(m) = state.members.get_mut(&actor) {
            m.last_seen_ns = now;
        }
        return SharedResolve::Matched {
            actor,
            rebound: false,
        };
    }

    // 2. 存在未学习成员时，只分配给未学习者
    let unlearned_actors: Vec<u16> = state
        .members
        .values()
        .filter(|m| m.source.is_none())
        .map(|m| m.actor)
        .collect();
    if !unlearned_actors.is_empty() {
        let mut candidates: Vec<u16> = unlearned_actors
            .iter()
            .copied()
            .filter(|&actor| source_can_belong_to(state, actor, *source.ip()))
            .collect();
        if candidates.is_empty() && !state.members.values().any(|m| m.peer_address.is_some()) {
            candidates = unlearned_actors.clone();
        }
        if candidates.is_empty() {
            return SharedResolve::Rejected {
                reason: Some("has-unlearned"),
                actor: 0,
            };
        }

        candidates.sort_by(|&a, &b| {
            let ma = &state.members[&a];
            let mb = &state.members[&b];
            let port_match_a = ma.reported_port == source.port();
            let port_match_b = mb.reported_port == source.port();
            let ip_match_a = ma.peer_address == Some(*source.ip());
            let ip_match_b = mb.peer_address == Some(*source.ip());
            port_match_b
                .cmp(&port_match_a)
                .then_with(|| ip_match_b.cmp(&ip_match_a))
                .then_with(|| a.cmp(&b))
        });

        let matched = candidates[0];
        let state_label = if unlearned_actors.len() == 1 {
            "learned"
        } else {
            "assigned-unlearned"
        };
        if let Some(m) = state.members.get_mut(&matched) {
            m.source = Some(source);
            m.last_seen_ns = now;
        }
        events.push((
            "party_relay_peer",
            json!({
                "Group": group.display_string(),
                "Port": port_number,
                "Actor": matched,
                "Address": source.ip().to_string(),
                "PeerPort": source.port(),
                "State": state_label
            }),
        ));
        return SharedResolve::Matched {
            actor: matched,
            rebound: false,
        };
    }

    // 3. 全员已学习后仅允许唯一静默成员超时重绑
    if rebind_timeout_ns == 0 {
        return SharedResolve::Rejected {
            reason: Some("disabled"),
            actor: 0,
        };
    }

    let silent: Vec<u16> = state
        .members
        .values()
        .filter(|m| m.source.is_some() && now.saturating_sub(m.last_seen_ns) >= rebind_timeout_ns)
        .map(|m| m.actor)
        .collect();
    if silent.len() > 1 {
        return SharedResolve::Rejected {
            reason: Some("multiple-timeout"),
            actor: 0,
        };
    }
    if silent.is_empty() {
        return SharedResolve::Rejected {
            reason: Some("no-timeout"),
            actor: 0,
        };
    }

    let candidate_actor = silent[0];
    if !source_can_belong_to(state, candidate_actor, *source.ip()) {
        return SharedResolve::Rejected {
            reason: Some("foreign-address"),
            actor: candidate_actor,
        };
    }
    let port_taken = state.members.values().any(|m| {
        m.actor != candidate_actor && m.source.map(|s| s.port() == source.port()).unwrap_or(false)
    });
    if port_taken {
        return SharedResolve::Rejected {
            reason: Some("port-taken"),
            actor: candidate_actor,
        };
    }

    let (previous, interval) = {
        let m = state.members.get_mut(&candidate_actor).unwrap();
        let prev = m.source.unwrap();
        let interval = elapsed_seconds(m.last_seen_ns, now);
        m.source = Some(source);
        m.last_seen_ns = now;
        (prev, interval)
    };
    state.slow_source_rebinds += 1;
    events.push((
        "party_relay_rebind",
        json!({
            "Group": group.display_string(),
            "Port": port_number,
            "Actor": candidate_actor,
            "OldAddress": previous.ip().to_string(),
            "OldPort": previous.port(),
            "NewAddress": source.ip().to_string(),
            "NewPort": source.port(),
            "IntervalSeconds": (interval * 1000.0).round() / 1000.0,
            "Reason": "timeout"
        }),
    ));
    events.push((
        "party_relay_peer",
        json!({
            "Group": group.display_string(),
            "Port": port_number,
            "Actor": candidate_actor,
            "Address": source.ip().to_string(),
            "PeerPort": source.port(),
            "State": "rebound"
        }),
    ));
    SharedResolve::Matched {
        actor: candidate_actor,
        rebound: true,
    }
}

fn source_can_belong_to(state: &RelayGroupState, actor: u16, addr: Ipv4Addr) -> bool {
    if let Some(peer) = state.members.get(&actor).and_then(|m| m.peer_address) {
        return is_same_carrier_pool(peer, addr);
    }
    state
        .members
        .values()
        .any(|other| other.peer_address.map(|p| is_same_carrier_pool(p, addr)).unwrap_or(false))
}

pub fn is_same_carrier_pool(a: Ipv4Addr, b: Ipv4Addr) -> bool {
    if a == b {
        return true;
    }
    if a.is_loopback() || b.is_loopback() {
        return false;
    }
    let left = a.octets();
    let right = b.octets();
    left[0] == right[0] && left[1] == right[1]
}

fn should_log_reject(state: &mut RelayGroupState) -> bool {
    state.reject_logs_in_window += 1;
    let count = state.reject_logs_in_window;
    count <= UNTHROTTLED_REJECT_LOGS_PER_WINDOW || (count & (count - 1)) == 0
}

fn elapsed_seconds(from_ns: u64, to_ns: u64) -> f64 {
    if to_ns > from_ns {
        Duration::from_nanos(to_ns - from_ns).as_secs_f64()
    } else {
        0.0
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    async fn create_test_engine(pool_size: u16, rebind_secs: u64) -> Arc<RelayEngine> {
        let mut sockets = Vec::new();
        let mut base = 0u16;
        for i in 0..pool_size {
            let sock = UdpSocket::bind(SocketAddrV4::new(Ipv4Addr::LOCALHOST, 0))
                .await
                .unwrap();
            let port = sock.local_addr().unwrap().port();
            if i == 0 {
                base = port;
            }
            sockets.push((port, Arc::new(sock)));
        }
        let cfg = RelayConfig {
            bind_ip: Ipv4Addr::LOCALHOST,
            public_address: Some(Ipv4Addr::new(203, 0, 113, 7)),
            base_port: base,
            pool_size,
            rebind_timeout_secs: rebind_secs,
            allow_test_clock: true,
        };
        let engine = RelayEngine::new(cfg, sockets);
        // 启动接收任务
        for slot in &engine.ports {
            let eng = Arc::clone(&engine);
            let idx = slot.index;
            let sock = Arc::clone(&slot.socket);
            tokio::spawn(async move {
                let mut buf = vec![0u8; 65535];
                loop {
                    let Ok((n, SocketAddr::V4(src))) = sock.recv_from(&mut buf).await else {
                        break;
                    };
                    eng.handle_datagram(idx, src, &buf[..n]).await;
                }
            });
        }
        engine
    }

    #[test]
    fn carrier_pool_rules() {
        assert!(is_same_carrier_pool(
            Ipv4Addr::new(198, 51, 100, 160),
            Ipv4Addr::new(198, 51, 100, 96)
        ));
        assert!(!is_same_carrier_pool(
            Ipv4Addr::new(198, 51, 100, 160),
            Ipv4Addr::new(203, 0, 113, 229)
        ));
        assert!(!is_same_carrier_pool(
            Ipv4Addr::LOCALHOST,
            Ipv4Addr::new(127, 0, 0, 2)
        ));
    }

    #[tokio::test]
    async fn directed_legs_first_packet_buffer_and_hot_path() {
        let engine = create_test_engine(6, 60).await;
        engine.observe(10, Ipv4Addr::LOCALHOST);
        engine.observe(20, Ipv4Addr::LOCALHOST);

        let a = UdpSocket::bind(SocketAddrV4::new(Ipv4Addr::LOCALHOST, 0))
            .await
            .unwrap();
        let b = UdpSocket::bind(SocketAddrV4::new(Ipv4Addr::LOCALHOST, 0))
            .await
            .unwrap();
        let members = vec![
            MemberSpec {
                actor: 10,
                reported_port: a.local_addr().unwrap().port(),
            },
            MemberSpec {
                actor: 20,
                reported_port: b.local_addr().unwrap().port(),
            },
        ];

        let view_a = engine.rewrite(RewriteRequest {
            scope: "party".into(),
            group_id: 1,
            recipient_actor: 10,
            server_ip: "127.0.0.1".into(),
            members: members.clone(),
        });
        let view_b = engine.rewrite(RewriteRequest {
            scope: "party".into(),
            group_id: 1,
            recipient_actor: 20,
            server_ip: "127.0.0.1".into(),
            members,
        });
        assert_eq!(view_a.mode.as_deref(), Some("directed"));
        let port_ab = view_a
            .assignments
            .iter()
            .find(|x| x.actor == 20)
            .unwrap()
            .relay_port;
        let port_ba = view_b
            .assignments
            .iter()
            .find(|x| x.actor == 10)
            .unwrap()
            .relay_port;
        assert_ne!(port_ab, port_ba);

        // 冷启动首包缓存：A 先发，随后 B 发，双方均应收到首包
        a.send_to(b"a-first", SocketAddrV4::new(Ipv4Addr::LOCALHOST, port_ab))
            .await
            .unwrap();
        tokio::time::sleep(Duration::from_millis(30)).await;
        b.send_to(b"b-first", SocketAddrV4::new(Ipv4Addr::LOCALHOST, port_ba))
            .await
            .unwrap();

        let mut buf = [0u8; 64];
        let (nb, src_b) = tokio::time::timeout(Duration::from_secs(1), b.recv_from(&mut buf))
            .await
            .unwrap()
            .unwrap();
        assert_eq!(&buf[..nb], b"a-first");
        assert_eq!(src_b.port(), port_ba);

        let (na, src_a) = tokio::time::timeout(Duration::from_secs(1), a.recv_from(&mut buf))
            .await
            .unwrap()
            .unwrap();
        assert_eq!(&buf[..na], b"b-first");
        assert_eq!(src_a.port(), port_ab);

        // 双方学习后，后续数据报命中零全局锁热路径
        a.send_to(b"hot-msg", SocketAddrV4::new(Ipv4Addr::LOCALHOST, port_ab))
            .await
            .unwrap();
        let (nh, _) = tokio::time::timeout(Duration::from_secs(1), b.recv_from(&mut buf))
            .await
            .unwrap()
            .unwrap();
        assert_eq!(&buf[..nh], b"hot-msg");
        assert!(engine.metrics.hot_path_hits.load(Ordering::Relaxed) >= 1);
    }

    #[tokio::test]
    async fn shared_mode_timeout_rebind_and_lru() {
        let engine = create_test_engine(2, 60).await;
        engine.observe(1, Ipv4Addr::LOCALHOST);
        engine.observe(2, Ipv4Addr::LOCALHOST);
        let a = UdpSocket::bind(SocketAddrV4::new(Ipv4Addr::LOCALHOST, 0))
            .await
            .unwrap();
        let b = UdpSocket::bind(SocketAddrV4::new(Ipv4Addr::LOCALHOST, 0))
            .await
            .unwrap();
        let resp = engine.rewrite(RewriteRequest {
            scope: "party".into(),
            group_id: 23,
            recipient_actor: 0,
            server_ip: "127.0.0.1".into(),
            members: vec![
                MemberSpec {
                    actor: 1,
                    reported_port: a.local_addr().unwrap().port(),
                },
                MemberSpec {
                    actor: 2,
                    reported_port: b.local_addr().unwrap().port(),
                },
            ],
        });
        assert_eq!(resp.mode.as_deref(), Some("shared"));
        let shared_port = resp.assignments[0].relay_port;

        a.send_to(
            b"a-learn",
            SocketAddrV4::new(Ipv4Addr::LOCALHOST, shared_port),
        )
        .await
        .unwrap();
        tokio::time::sleep(Duration::from_millis(30)).await;
        b.send_to(
            b"b-learn",
            SocketAddrV4::new(Ipv4Addr::LOCALHOST, shared_port),
        )
        .await
        .unwrap();
        let mut buf = [0u8; 64];
        let (n, _) = tokio::time::timeout(Duration::from_secs(1), a.recv_from(&mut buf))
            .await
            .unwrap()
            .unwrap();
        assert_eq!(&buf[..n], b"b-learn");

        // 推进 61s，B 发包保持活跃，A 新端口重绑
        engine.clock.advance(Duration::from_secs(61));
        b.send_to(
            b"b-active",
            SocketAddrV4::new(Ipv4Addr::LOCALHOST, shared_port),
        )
        .await
        .unwrap();
        let _ = tokio::time::timeout(Duration::from_secs(1), a.recv_from(&mut buf))
            .await
            .unwrap()
            .unwrap();

        let a2 = UdpSocket::bind(SocketAddrV4::new(Ipv4Addr::LOCALHOST, 0))
            .await
            .unwrap();
        a2.send_to(
            b"a-rebound",
            SocketAddrV4::new(Ipv4Addr::LOCALHOST, shared_port),
        )
        .await
        .unwrap();
        let (nr, _) = tokio::time::timeout(Duration::from_secs(1), b.recv_from(&mut buf))
            .await
            .unwrap()
            .unwrap();
        assert_eq!(&buf[..nr], b"a-rebound");
        let events = engine.drain_events(64).events;
        assert!(events.iter().any(|e| e.kind == "party_relay_rebind"));
    }
}
