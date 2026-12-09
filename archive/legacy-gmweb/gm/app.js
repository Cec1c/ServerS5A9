"use strict";
// S5A9 GM 工作台 · 第二批：在只读概览上接通发物品、等级/经验、金币/货币、全服公告、踢下线，
// 并补齐背包与邮箱只读视图。所有写操作先弹具体确认框，再经 gm-api-adapter.js 带 X-GM-Request: 1 + confirm:true 发送。
const $ = selector => document.querySelector(selector);
const esc = value => String(value ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
const rarityNames = ["普通", "高级", "稀有", "神器", "史诗", "勇者", "传说", "神话"];

const PAGES = { overview: "角色概览", catalog: "物品资源库", inventory: "背包与装备", mailbox: "角色邮箱", quests: "任务管理", career: "职业与技能", audit: "操作记录" };
let page = "overview";
let status = null;
let accountRows = [];
let characterRows = [];
let detail = null;
let audit = null;
let autoSync = true;
let heartbeatTimer = null;
let busy = false;
let catalog = { q: "", offset: 0, size: 50, total: 0, items: [], next: -1, searched: false, loading: false };
let inventoryView = { key: "", data: null, loading: false, error: "" };
let mailboxView = { key: "", data: null, loading: false, error: "" };
let inventoryDirty = true;
let mailboxDirty = true;
// 任务页与职业页的读取视图：切角色时整体清空，写操作成功后置 dirty 再拉一次服务端。
let questView = { key: "", data: null, loading: false, error: "", q: "", category: "*", status: "*", job: "mine", page: 1, size: 50 };
let careerView = { key: "", data: null, loading: false, error: "" };
let questDirty = true;
let careerDirty = true;
let careerForm = { job: null, branch: null, awakening: null };

// 表单状态在局部渲染之间保留；切换角色时按新角色重置。
const formState = {
  characterId: 0, itemId: "", itemName: "", count: "1", upgrade: "0", refine: "0", mode: "direct",
  level: "", exp: "", gold: "", currencyKey: "", currencyOp: "set", currencyAmount: "0", notice: "",
  ampAttribute: "无增幅", ampLevel: "0"
};

const number = value => Number(value || 0).toLocaleString("zh-CN");
const shortPath = value => String(value || "").split(/[\\/]/).filter(Boolean).slice(-2).join("/");
const clock = () => new Date().toLocaleTimeString("zh-CN", { hour12: false });

function toast(message, error = false) {
  const host = $("#toasts");
  if (!host) return;
  const element = document.createElement("div");
  element.className = "toast" + (error ? " error" : "");
  element.textContent = message;
  host.append(element);
  setTimeout(() => element.remove(), 6000);
}

function feedback(message, error = false) {
  const element = $("#feedback");
  if (!element) return;
  element.hidden = !message;
  element.className = "feedback " + (error ? "feedback-error" : "feedback-success");
  $("#feedbackText").textContent = message || "";
}

function reportSuccess(message, result) {
  const reply = result && typeof result === "object" && typeof result.text === "string" ? result.text : "";
  const text = reply ? message + " · 服务端：" + reply : message;
  feedback(text);
  toast(text);
}

function confirmAction(lines) {
  return window.confirm(lines.join("\n") + "\n\n确认执行？");
}

function setConnection(ok, text) {
  const badge = $("#connectionStatus");
  if (!badge) return;
  badge.classList.toggle("disconnected", !ok);
  badge.innerHTML = ok ? "<i></i> 本地服务" : "<i></i> 连接断开";
  if (text) badge.title = text;
}

function setSync(text) {
  const element = $("#syncText");
  if (element) element.textContent = text;
}

async function run(work) {
  if (busy) return;
  busy = true;
  document.body.setAttribute("aria-busy", "true");
  try {
    await work();
  } catch (error) {
    if (error.status === 403) setConnection(false, error.message);
    feedback(error.message, true);
    toast(error.message, true);
  } finally {
    busy = false;
    document.body.removeAttribute("aria-busy");
  }
}

async function loadStatus() {
  const value = await GmApi.status();
  status = value;
  setConnection(true, "PID " + value.pid + " · " + value.serverDirectory);
  $("#status").textContent = `本机 ${shortPath(value.serverDirectory) || "未知存档目录"} · 在线 ${value.online ?? 0} · GM 网页端口 ${value.gmWebPort}`;
  setSync(`心跳正常 · PID ${value.pid} · 频道 ${value.channelPort} / 游戏 ${value.gamePort} · ${clock()}`);
  return value;
}

function accountLabel(row) {
  const count = row.characters ? `${row.characters} 个角色` : "尚未创建角色";
  return `${row.loginName} · ${row.disabled ? "已禁用" : count}`;
}

async function loadAccounts() {
  const data = await GmApi.accounts($("#accountQuery") ? $("#accountQuery").value : "");
  accountRows = data.items;
  const select = $("#accounts");
  const previous = select.value;
  select.innerHTML = accountRows.map(row => `<option value="${esc(row.id)}">${esc(accountLabel(row))}</option>`).join("")
    || '<option value="">没有匹配账号</option>';
  if (accountRows.some(row => row.id === previous)) select.value = previous;
  else if (accountRows.length) select.value = accountRows[0].id;
  await loadCharacters();
}

async function loadCharacters() {
  const account = $("#accounts").value;
  const data = account ? await GmApi.characters(account) : { items: [], emptyMessage: "请先选择账号。" };
  characterRows = data.items;
  const select = $("#characters");
  const previous = select.value;
  select.innerHTML = characterRows.map(row => `<option value="${esc(row.id)}">${esc(row.name)} · Lv.${row.level}</option>`).join("")
    || '<option value="">尚未创建角色</option>';
  if (characterRows.some(row => String(row.id) === previous)) select.value = previous;
  else if (characterRows.length) select.value = String(characterRows[0].id);
  await loadDetail(data.emptyMessage);
}

function resetForms(value) {
  const currencies = Array.isArray(value.allCurrencies) ? value.allCurrencies : [];
  const preferred = currencies.find(row => row.key === "cera") || currencies[0];
  formState.characterId = value.id;
  formState.itemId = "";
  formState.itemName = "";
  formState.count = "1";
  formState.upgrade = "0";
  formState.refine = "0";
  formState.mode = "direct";
  formState.ampAttribute = "无增幅";
  formState.ampLevel = "0";
  formState.level = String(value.level ?? "");
  formState.exp = "";
  formState.gold = String(value.gold ?? "");
  formState.currencyKey = preferred ? preferred.key : "";
  formState.currencyOp = "set";
  formState.currencyAmount = "0";
  formState.notice = "";
}

function characterKey(value) {
  return value ? value.account + "/" + value.name : "";
}

async function loadDetail(emptyMessage) {
  const id = Number($("#characters").value);
  if (!id) {
    detail = null;
    inventoryView = { key: "", data: null, loading: false, error: "" };
    mailboxView = { key: "", data: null, loading: false, error: "" };
    $("#recipientDetails").textContent = emptyMessage || "此账号尚未创建角色。";
    return;
  }
  detail = await GmApi.characterById(id);
  const value = detail.detail;
  if (formState.characterId !== value.id) resetForms(value);
  if (inventoryView.key !== characterKey(value)) {
    inventoryView = { key: "", data: null, loading: false, error: "" };
    mailboxView = { key: "", data: null, loading: false, error: "" };
    questView = { key: "", data: null, loading: false, error: "", q: "", category: "*", status: "*", job: "mine", page: 1, size: 50 };
    careerView = { key: "", data: null, loading: false, error: "" };
    careerForm = { job: null, branch: null, awakening: null };
    inventoryDirty = true;
    mailboxDirty = true;
    questDirty = true;
    careerDirty = true;
  }
  $("#recipientDetails").textContent = `当前角色 #${value.id} · ${value.account} / ${value.name} · Lv.${value.level} · 版本 ${value.revision} · 可执行 GM 写操作`;
}

async function reloadCharacter() {
  const id = Number($("#characters").value);
  if (!id) return;
  detail = await GmApi.characterById(id);
  const value = detail.detail;
  formState.level = String(value.level);
  formState.gold = String(value.gold);
  const option = [...$("#characters").options].find(row => row.value === String(value.id));
  if (option) option.textContent = `${value.name} · Lv.${value.level}`;
  $("#recipientDetails").textContent = `当前角色 #${value.id} · ${value.account} / ${value.name} · Lv.${value.level} · 版本 ${value.revision} · 可执行 GM 写操作`;
  render();
}

function panel(title, body, refreshable = true) {
  const refresh = refreshable ? '<button type="button" class="panel-refresh" data-refresh-local title="更新当前数据" aria-label="更新数据">↻</button>' : "";
  return `<section class="panel"><div class="panel-head"><h3>${esc(title)}</h3>${refresh}</div><div class="panel-body">${body}</div></section>`;
}

function emptyPanel(message) {
  return panel("请选择角色", `<p>${esc(message || "请选择账号与角色后开始管理。")}</p><p class="notice">账号、角色、物品检索、操作记录、背包与邮箱已经接通；选中角色后可执行发物品、等级/经验、金币/货币、全服公告与踢下线。职业/装备编辑、任务、试衣间仍未接通。</p>`);
}

function mapPanel() {
  const rows = [...GmApi.ROUTES, GmApi.ICON_ROUTE];
  const readBody = `<div class="table-wrap"><table><thead><tr><th>#</th><th>100 版调用</th><th>本服目标</th><th>状态</th></tr></thead><tbody>`
    + rows.map((row, index) => `<tr><td>${index + 1}</td><td><code>${esc(row.method)} ${esc(row.source)}</code></td><td>${esc(row.target)}</td><td>${row.enabled ? "已接通" : '<span class="muted">灰显</span>'}</td></tr>`).join("")
    + `</tbody></table></div>`;
  const opsBody = `<div class="table-wrap"><table><thead><tr><th>操作</th><th>方法</th><th>本服接口</th><th>说明</th></tr></thead><tbody>`
    + GmApi.OPERATIONS.map(row => `<tr><td><code>${esc(row.id)}</code></td><td>${esc(row.method)}</td><td><code>${esc(row.target)}</code></td><td>${esc(row.note)}</td></tr>`).join("")
    + `</tbody></table></div>`;
  return `<section class="panel panel-wide"><div class="panel-head"><h3>接口映射</h3></div><div class="panel-body">${readBody}${opsBody}` +
    `<p class="notice">映射与响应归一写在 <code>/gm/gm-api-adapter.js</code>；写请求固定带 <code>X-GM-Request: 1</code>、同源 Origin 与 <code>confirm: true</code>，服务端逐项写审计。</p></div></section>`;
}

function walletPanel(value) {
  const wallet = value.wallet;
  if (!wallet) return panel("账号钱包", '<p class="notice">钱包读取失败或该角色尚未初始化钱包。</p>');
  const rows = [`<tr><td>金币</td><td>${number(wallet.gold)}</td><td>角色</td></tr>`];
  for (const item of value.currencies) rows.push(`<tr><td>${esc(item.label || item.key)}</td><td>${number(item.amount)}</td><td>${item.account ? "账号共享" : "角色"}</td></tr>`);
  if (wallet.vault) rows.push(`<tr><td>账号金库</td><td>${number(wallet.vault.gold)}</td><td>容量 ${number(wallet.vault.capacity)}</td></tr>`);
  return panel("账号钱包", `<div class="table-wrap"><table><thead><tr><th>项目</th><th>数量</th><th>归属</th></tr></thead><tbody>${rows.join("")}</tbody></table></div>`);
}

function statsPanel(value) {
  const stats = value.stats && value.stats.stats;
  if (!stats) return panel("基础属性", '<p class="notice">属性计算器未装配或读取失败。</p>');
  const labels = {
    maxHp: "最大 HP", maxMp: "最大 MP", physicalAttack: "物理攻击", physicalDefense: "物理防御",
    magicalAttack: "魔法攻击", magicalDefense: "魔法防御", fireResistance: "火抗", waterResistance: "水抗",
    darkResistance: "暗抗", lightResistance: "光抗", inventoryLimit: "背包负重", mpRecovery: "MP 恢复",
    moveSpeed: "移动速度", attackSpeed: "攻击速度", castSpeed: "施放速度", hitRecovery: "硬直恢复",
    jumpPower: "跳跃力", weight: "体重"
  };
  const rows = Object.entries(stats).map(([key, value]) => `<tr><td>${esc(labels[key] || key)}</td><td>${number(value)}</td></tr>`).join("");
  return panel("基础属性", `<div class="table-wrap"><table><thead><tr><th>项目</th><th>数值</th></tr></thead><tbody>${rows}</tbody></table></div><p class="notice">${esc(value.stats.note || "服务端按等级与转职计算的基础属性。")}</p>`);
}

function currencyOptions(value) {
  const rows = Array.isArray(value.allCurrencies) ? value.allCurrencies : [];
  if (!rows.length) return '<option value="">钱包未读到货币</option>';
  return rows.map(row => `<option value="${esc(row.key)}"${row.key === formState.currencyKey ? " selected" : ""}>`
    + `${esc(row.label || row.key)} · ${number(row.amount)}${row.account ? " · 账号共享" : ""}</option>`).join("");
}

function currentCurrency(value) {
  const rows = Array.isArray(value.allCurrencies) ? value.allCurrencies : [];
  return rows.find(row => row.key === formState.currencyKey) || null;
}

function grantPanel(value) {
  return panel("发放物品", `<form id="grantForm">
    <div class="form-grid">
      <label>物品 ID<input id="grantItemId" inputmode="numeric" autocomplete="off" value="${esc(formState.itemId)}" placeholder="例如 100"></label>
      <label>物品名称<input id="grantItemName" readonly value="${esc(formState.itemName)}" placeholder="输入 ID 后点「校验物品」"></label>
      <label>数量<input id="grantCount" type="number" min="1" max="99999" value="${esc(formState.count)}"></label>
      <label>发放方式<select id="grantMode">
        <option value="direct"${formState.mode === "direct" ? " selected" : ""}>直接入包（要求角色离线）</option>
        <option value="mail"${formState.mode === "mail" ? " selected" : ""}>邮件发送（在线也可）</option>
      </select></label>
      <label>强化等级（普通装备 0–31 / 勋章 0–20）<input id="grantUpgrade" type="number" min="0" max="31" value="${esc(formState.upgrade)}"></label>
      <label>锻造等级（0–99）<input id="grantRefine" type="number" min="0" max="99" value="${esc(formState.refine)}"></label>
      <label>增幅属性<select id="grantAmpAttribute">
        <option value="无增幅"${formState.ampAttribute === "无增幅" ? " selected" : ""}>无增幅</option>
        <option value="力量"${formState.ampAttribute === "力量" ? " selected" : ""}>力量</option>
        <option value="智力"${formState.ampAttribute === "智力" ? " selected" : ""}>智力</option>
        <option value="体力"${formState.ampAttribute === "体力" ? " selected" : ""}>体力</option>
        <option value="精神"${formState.ampAttribute === "精神" ? " selected" : ""}>精神</option>
      </select></label>
      <label>增幅等级（0–31）<input id="grantAmpLevel" type="number" min="0" max="31" value="${esc(formState.ampLevel)}"></label>
    </div>
    <p id="grantHint" class="notice" hidden></p>
    <div class="form-actions">
      <small>普通装备强化 0–31、增幅等级 0–31（选属性后 1–31）；工会勋章强化 0–20 且不能增幅。物品名称与图标来自物品检索/详情接口；直接入包由服务端拒绝在线角色，邮件发送不要求小退。</small>
      <div><button type="button" id="grantLookup" class="quiet">校验物品</button> <button class="primary" type="submit">发放物品</button></div>
    </div>
  </form>`);
}

function levelPanel(value) {
  return panel("等级与经验", `<form id="levelForm">
    <div class="form-grid">
      <label>当前等级<input readonly value="${esc(value.level)}"></label>
      <label>目标等级（服务端范围 1–95）<input id="levelValue" type="number" min="1" max="95" value="${esc(formState.level)}"></label>
    </div>
    <div class="form-actions"><small>level 命令保留已学技能；角色在线时服务端拒绝。</small><button class="primary" type="submit">修改等级</button></div>
  </form>
  <form id="expForm" class="form-divider">
    <div class="form-grid">
      <label>累计经验（服务端范围 0–6000000000）<input id="expValue" type="number" min="0" max="6000000000" value="${esc(formState.exp)}" placeholder="例如 3320457250"></label>
      <label>换算说明<span class="muted">按 exp-table 反推等级后执行 level</span></label>
    </div>
    <div class="form-actions"><small>设置的是累计经验，不是本级增量；越界由服务端返回既有错误文本。</small><button class="primary" type="submit">设置经验</button></div>
  </form>`);
}

function moneyPanel(value) {
  const row = currentCurrency(value);
  const scope = row ? `${row.account ? "账号共享" : "角色"} · 当前 ${number(row.amount)}` : "钱包未读到货币";
  return panel("金币与货币", `<form id="goldForm">
    <div class="form-grid">
      <label>当前金币<input readonly value="${number(value.gold)}"></label>
      <label>目标金币（服务端范围 0–2147483647）<input id="goldValue" type="number" min="0" max="2147483647" value="${esc(formState.gold)}"></label>
    </div>
    <div class="form-actions"><small>金币是角色钱包字段，不是账号金库；金库与黑钻暂未接入本页。</small><button class="primary" type="submit">保存金币</button></div>
  </form>
  <form id="currencyForm" class="form-divider">
    <div class="form-grid">
      <label>货币<select id="currencyKey">${currencyOptions(value)}</select></label>
      <label>操作<select id="currencyOp">
        <option value="set"${formState.currencyOp === "set" ? " selected" : ""}>设为 set</option>
        <option value="add"${formState.currencyOp === "add" ? " selected" : ""}>增加 add</option>
        <option value="sub"${formState.currencyOp === "sub" ? " selected" : ""}>减少 sub</option>
      </select></label>
      <label>数量（服务端范围 0–2147483647）<input id="currencyAmount" type="number" min="0" max="2147483647" value="${esc(formState.currencyAmount)}"></label>
      <label>归属<input id="currencyScope" readonly value="${esc(scope)}"></label>
    </div>
    <div class="form-actions"><small>账号共享货币走 /api/account-currency，其余走 /api/currency；set/add/sub 由服务端复核。</small><button class="primary" type="submit">修改货币</button></div>
  </form>`);
}

function noticePanel(value) {
  return panel("全服公告", `<form id="noticeForm">
    <label>公告正文（服务端上限 600 字节，UTF-8）
      <textarea id="noticeText" maxlength="200" placeholder="例如：今晚 22:00 例行维护，请提前下线。">${esc(formState.notice)}</textarea>
    </label>
    <div class="form-actions">
      <small>固定标题「系统公告」，广播给所有已进入世界的在线连接；不写库、不改喇叭扣减。当前 <span id="noticeBytes">0</span> 字节。</small>
      <button class="primary" type="submit">发布全服公告</button>
    </div>
  </form>`);
}

function kickPanel(value) {
  return panel("踢下线", `<form id="kickForm">
    <div class="form-grid">
      <label>当前目标<input readonly value="${esc(value.account)} / ${esc(value.name)} · Lv.${esc(value.level)}"></label>
      <label>在线状态<input readonly value="以服务端在线连接目录为准"></label>
    </div>
    <div class="form-actions">
      <small>角色踢回选角走 /api/kick；断开账号连接走 /api/disconnect（与重复登录顶号同一回调）。离线时服务端返回错误文本并写审计。</small>
      <div><button type="submit" class="danger-button" data-kick="character">角色踢回选角</button>
        <button type="submit" class="danger-button" data-kick="account">断开账号连接</button></div>
    </div>
  </form>`);
}

function renderOverview() {
  const content = $("#content");
  if (!detail) {
    content.innerHTML = emptyPanel($("#recipientDetails").textContent);
    return;
  }
  const value = detail.detail;
  const parsed = value.parsed || {};
  const role = value.job ?? "-";
  content.innerHTML = `
    <section class="character-summary">
      <div class="character-emblem">${esc(String(value.name || "?").slice(0, 1))}</div>
      <div class="character-summary-copy">
        <span class="section-kicker">ADVENTURER PROFILE / GM</span>
        <h2>${esc(value.name)} <small>Lv.${esc(value.level)}</small></h2>
        <p>${esc(value.account)} <span>·</span> 角色 #${value.id} <span>·</span> 职业 ${esc(role)} / 转职 ${esc(value.growType)} <span>·</span> 版本 ${esc(value.revision)}</p>
      </div>
      <span class="presence"><i></i>可写</span>
    </section>
    <div class="overview-metrics">
      <div class="overview-metric"><span>金币</span><strong>${number(value.gold)}</strong><small>角色钱包</small></div>
      <div class="overview-metric"><span>点券</span><strong>${number(value.cera)}</strong><small>账号共享</small></div>
      <div class="overview-metric"><span>SP / TP</span><strong>${number(parsed.sp)} / ${number(parsed.tp)}</strong><small>已学习技能 ${number(parsed.skills)}</small></div>
      <div class="overview-metric"><span>已完成任务</span><strong>${number(parsed.quests)}</strong><small>存档版本 ${esc(value.revision)}</small></div>
    </div>
    ${grantPanel(value)}
    ${levelPanel(value)}
    ${moneyPanel(value)}
    ${noticePanel(value)}
    ${kickPanel(value)}
    ${walletPanel(value)}
    ${statsPanel(value)}
    ${panel("角色摘要", `<p class="notice">${esc(value.summary || "没有读到 account show 摘要。")}</p><p class="muted">位置 ${esc(parsed.position || "-")} · 剧情进度 ${number(parsed.story)}</p>`)}
    ${panel("仍未接通", `<ul class="gm-off-list"><li>职业/觉醒编辑、装备槽与装备属性工作台</li><li>物品改造/词条编辑、删除物品、清空容器</li><li>任务与称号批处理、试衣间</li><li>活动开关、运行配置、团本时段</li></ul><p class="notice">本批只接通发物品、等级/经验、金币/货币、全服公告、踢下线与背包/邮箱只读视图；以上入口保持灰显。</p>`, false)}
    ${mapPanel()}`;
  bindOverviewForms(value);
}

function bindText(selector, key, event = "input") {
  const element = $(selector);
  if (!element) return null;
  element.value = formState[key];
  element.addEventListener(event, () => { formState[key] = element.value; });
  return element;
}

function setGrantHint(text, error = false) {
  const element = $("#grantHint");
  if (!element) return;
  element.hidden = !text;
  element.textContent = text || "";
  element.className = "notice" + (error ? " danger" : "");
}

async function lookupGrantItem() {
  const raw = String(formState.itemId || "").trim();
  const id = Number(raw);
  if (!raw || !Number.isSafeInteger(id) || id <= 0) {
    formState.itemName = "";
    if ($("#grantItemName")) $("#grantItemName").value = "";
    setGrantHint("请输入正整数物品 ID。", true);
    return null;
  }
  setGrantHint("正在校验物品 #" + id + "…");
  try {
    const item = await GmApi.item(id);
    formState.itemName = item.name || "";
    if ($("#grantItemName")) $("#grantItemName").value = formState.itemName;
    setGrantHint(`#${item.id} ${item.name || "未命名"} · ${item.kind || "未知类型"} · 最低等级 ${item.minLevel ?? "-"} · 叠加 ${item.stackLimit ?? "-"} · 强化上限 ${item.maxUpgrade ?? "-"}`);
    return item;
  } catch (error) {
    formState.itemName = "";
    if ($("#grantItemName")) $("#grantItemName").value = "";
    setGrantHint(error.message, true);
    return null;
  }
}

function updateCurrencyScope(value) {
  const row = currentCurrency(value);
  const element = $("#currencyScope");
  if (element) element.value = row ? `${row.account ? "账号共享" : "角色"} · 当前 ${number(row.amount)}` : "钱包未读到货币";
}

function updateNoticeCounter() {
  const input = $("#noticeText");
  const output = $("#noticeBytes");
  if (!output) return;
  const bytes = input ? new TextEncoder().encode(input.value).length : 0;
  output.textContent = String(bytes);
  output.classList.toggle("danger", bytes > 600);
}

function updateAmpInputs() {
  const select = $("#grantAmpAttribute");
  const level = $("#grantAmpLevel");
  if (!select || !level) return;
  const enabled = select.value !== "无增幅";
  level.disabled = !enabled;
  if (!enabled) {
    level.value = "0";
    formState.ampLevel = "0";
  }
}

function bindOverviewForms(value) {
  bindText("#grantItemId", "itemId");
  bindText("#grantCount", "count");
  bindText("#grantUpgrade", "upgrade");
  bindText("#grantRefine", "refine");
  bindText("#grantMode", "mode", "change");
  bindText("#grantAmpAttribute", "ampAttribute", "change");
  bindText("#grantAmpLevel", "ampLevel");
  bindText("#levelValue", "level");
  bindText("#expValue", "exp");
  bindText("#goldValue", "gold");
  bindText("#currencyKey", "currencyKey", "change");
  bindText("#currencyOp", "currencyOp", "change");
  bindText("#currencyAmount", "currencyAmount");
  const noticeText = bindText("#noticeText", "notice");
  if (noticeText) noticeText.addEventListener("input", updateNoticeCounter);

  const itemInput = $("#grantItemId");
  if (itemInput) itemInput.addEventListener("change", () => { formState.itemId = itemInput.value.trim(); void lookupGrantItem(); });
  if ($("#grantLookup")) $("#grantLookup").onclick = () => run(async () => {
    const item = await lookupGrantItem();
    if (item) toast("物品校验通过：" + (item.name || "#" + item.id));
  });
  if ($("#currencyKey")) $("#currencyKey").addEventListener("change", () => updateCurrencyScope(value));
  if ($("#grantAmpAttribute")) $("#grantAmpAttribute").addEventListener("change", updateAmpInputs);
  updateAmpInputs();

  const grantForm = $("#grantForm");
  if (grantForm) grantForm.onsubmit = event => { event.preventDefault(); run(() => submitGrant(value)); };
  const levelForm = $("#levelForm");
  if (levelForm) levelForm.onsubmit = event => { event.preventDefault(); run(() => submitLevel(value)); };
  const expForm = $("#expForm");
  if (expForm) expForm.onsubmit = event => { event.preventDefault(); run(() => submitExp(value)); };
  const goldForm = $("#goldForm");
  if (goldForm) goldForm.onsubmit = event => { event.preventDefault(); run(() => submitGold(value)); };
  const currencyForm = $("#currencyForm");
  if (currencyForm) currencyForm.onsubmit = event => { event.preventDefault(); run(() => submitCurrency(value)); };
  const noticeForm = $("#noticeForm");
  if (noticeForm) noticeForm.onsubmit = event => { event.preventDefault(); run(() => submitNotice()); };
  const kickForm = $("#kickForm");
  if (kickForm) kickForm.onsubmit = event => {
    event.preventDefault();
    const mode = event.submitter && event.submitter.dataset.kick === "account" ? "account" : "character";
    run(() => submitKick(value, mode));
  };

  updateCurrencyScope(value);
  updateNoticeCounter();
  if (formState.itemId && !formState.itemName) void lookupGrantItem();
}

async function submitGrant(value) {
  const itemInput = $("#grantItemId");
  if (itemInput) formState.itemId = itemInput.value.trim();
  const item = await lookupGrantItem();
  if (!item) {
    feedback(($("#grantHint") && $("#grantHint").textContent) || "物品校验未通过。", true);
    return;
  }
  const mode = $("#grantMode") && $("#grantMode").value === "mail" ? "mail" : "direct";
  const itemId = Number(formState.itemId);
  const count = Number($("#grantCount")?.value ?? formState.count);
  const upgrade = Number($("#grantUpgrade")?.value || 0);
  const refine = Number($("#grantRefine")?.value || 0);
  const ampAttribute = $("#grantAmpAttribute") ? $("#grantAmpAttribute").value : "无增幅";
  const ampLevel = Number($("#grantAmpLevel")?.value || 0);
  if (!Number.isInteger(upgrade) || upgrade < 0 || upgrade > 31) { feedback("强化等级须为 0–31 的整数。", true); return; }
  if (ampAttribute !== "无增幅" && (!Number.isInteger(ampLevel) || ampLevel < 1 || ampLevel > 31)) {
    feedback("增幅等级须为 1–31 的整数。", true);
    return;
  }
  if (ampAttribute === "无增幅" && ampLevel !== 0) { feedback("增幅属性为「无增幅」时增幅等级须为 0。", true); return; }
  formState.mode = mode;
  formState.count = String(count);
  formState.upgrade = String(upgrade);
  formState.refine = String(refine);
  formState.ampAttribute = ampAttribute;
  formState.ampLevel = String(ampLevel);
  const label = mode === "mail" ? "邮件发送" : "直接入包";
  const ampText = ampAttribute === "无增幅" ? "无增幅" : `${ampAttribute} Lv.${ampLevel}`;
  if (!confirmAction([
    `将给账号 ${value.account} / 角色 ${value.name} ${label}物品：`,
    `「${item.name}」(#${itemId}) × ${count}`,
    `强化 ${upgrade} · 锻造 ${refine} · ${ampText}`
  ])) return;
  const result = await GmApi.grantItem(mode, { account: value.account, name: value.name, itemId, count, upgrade, refine, ampAttribute, ampLevel });
  const mail = result && typeof result === "object" && result.mail ? `（邮件 #${result.mail}）` : "";
  reportSuccess(`已${label}「${item.name}」× ${count}${mail}`, result);
  if (mode === "mail") {
    mailboxDirty = true;
    if (page === "mailbox") await loadMailbox(true);
  } else {
    inventoryDirty = true;
    if (page === "inventory") await loadInventory(true);
  }
}

async function submitLevel(value) {
  const next = Number($("#levelValue")?.value ?? formState.level);
  if (!confirmAction([`将把账号 ${value.account} / 角色 ${value.name} 的等级从 Lv.${value.level} 改为 Lv.${next}。`, "服务端会保留已学技能。"])) return;
  const result = await GmApi.setLevel(value.account, value.name, next);
  reportSuccess(`已将 ${value.name} 的等级改为 Lv.${next}`, result);
  await reloadCharacter();
}

async function submitExp(value) {
  const exp = Number($("#expValue")?.value ?? formState.exp);
  formState.exp = String(exp);
  if (!confirmAction([`将把账号 ${value.account} / 角色 ${value.name} 的累计经验设为 ${number(exp)}。`, "服务端会按 exp-table 反推等级后执行 level。"])) return;
  const result = await GmApi.setExp(value.account, value.name, exp);
  reportSuccess(`已设置 ${value.name} 的累计经验为 ${number(exp)}`, result);
  await reloadCharacter();
}

async function submitGold(value) {
  const gold = Number($("#goldValue")?.value ?? formState.gold);
  if (!confirmAction([`将把账号 ${value.account} / 角色 ${value.name} 的金币从 ${number(value.gold)} 改为 ${number(gold)}。`])) return;
  const result = await GmApi.setGold(value.account, value.name, gold);
  reportSuccess(`已将 ${value.name} 的金币改为 ${number(gold)}`, result);
  await reloadCharacter();
}

async function submitCurrency(value) {
  const keySelect = $("#currencyKey");
  const opSelect = $("#currencyOp");
  const key = keySelect ? keySelect.value : formState.currencyKey;
  const op = opSelect ? opSelect.value : formState.currencyOp;
  const amount = Number($("#currencyAmount")?.value ?? formState.currencyAmount);
  formState.currencyKey = key;
  formState.currencyOp = op;
  formState.currencyAmount = String(amount);
  const row = (Array.isArray(value.allCurrencies) ? value.allCurrencies : []).find(item => item.key === key);
  if (!row) {
    feedback("钱包没有读到这个货币，请先刷新。", true);
    return;
  }
  const label = { set: "设为", add: "增加", sub: "减少" }[op] || op;
  const scope = row.account ? "账号共享" : "角色";
  if (!confirmAction([`将把账号 ${value.account} 的${row.label || row.key}（${scope}，当前 ${number(row.amount)}）${label} ${number(amount)}。`])) return;
  const result = row.account
    ? await GmApi.setAccountCurrency(value.account, row.key, op, amount)
    : await GmApi.setCurrency(value.account, value.name, row.key, op, amount);
  reportSuccess(`已修改${row.label || row.key}：${label} ${number(amount)}`, result);
  await reloadCharacter();
}

async function submitNotice() {
  const text = String(($("#noticeText")?.value ?? formState.notice) || "").trim();
  if (!text) {
    feedback("请先输入公告正文。", true);
    return;
  }
  if (!confirmAction([`将向全服在线玩家广播公告：`, text])) return;
  const result = await GmApi.notice(text);
  reportSuccess("全服公告已发送", result);
}

async function submitKick(value, mode) {
  if (mode === "account") {
    if (!confirmAction([`将断开账号 ${value.account} 的在线连接（与重复登录顶号同一断线回调）。`])) return;
    const result = await GmApi.disconnect(value.account);
    reportSuccess(`已请求断开账号 ${value.account}`, result);
    return;
  }
  if (!confirmAction([`将把角色 ${value.name}（账号 ${value.account}）踢回选角界面。`])) return;
  const result = await GmApi.kick(value.account, value.name);
  reportSuccess(`已请求让 ${value.name} 回到选角`, result);
}

function catalogProgress() {
  if (catalog.loading) return "搜索中…";
  if (!catalog.searched) return "输入物品 ID 或名称后搜索；留空可浏览全部物品。";
  const start = catalog.items.length ? catalog.offset + 1 : 0;
  return `找到 ${number(catalog.total)} 项 · 当前 ${start}–${number(catalog.offset + catalog.items.length)} 项`;
}

function itemCards() {
  if (catalog.loading) return '<p class="empty-cart">正在读取物品索引…</p>';
  if (!catalog.searched) return '<p class="empty-cart">还没有搜索。请输入关键词，例如「复活币」。</p>';
  if (!catalog.items.length) return '<p class="empty-cart">没有匹配的物品，请调整关键词。</p>';
  return catalog.items.map(item => `<article class="item-card rarity-${esc(item.rarity)}">
    <div class="item-top">
      <span class="icon-frame"><img src="${esc(GmApi.iconUrl(item.id))}" loading="lazy" width="36" height="36" alt=""><span class="icon-placeholder" hidden title="图标不可用">无图</span></span>
      <h3>${esc(item.name || "未命名物品")}</h3>
    </div>
    <p class="item-id">#${item.id}</p>
    <p>${item.kind === "equipment" ? "装备" : "道具"} · Lv.${esc(item.level)} <span class="rarity-label">${esc(rarityNames[item.rarity] || "特殊")}</span></p>
    <p class="muted">${esc(item.subcategoryName || item.categoryName || "未分类")}</p>
    <button type="button" class="quiet" data-grant="${item.id}" title="带入发放表单">选为发放物品</button>
  </article>`).join("");
}

function renderCatalog() {
  const previous = catalog.next < 0;
  $("#content").innerHTML = `
    <div class="catalog-banner">
      <div><p class="eyebrow">RESOURCE LIBRARY</p><h2>物品资源库</h2><p>接 /api/items/search、/api/items/{id} 与 /api/items/{id}/icon；「选为发放物品」会把编号带入角色概览的发放表单。</p></div>
      <span class="library-count">${number(catalog.total)}<small>命中物品</small></span>
    </div>
    ${panel("物品检索", `<form id="catalogForm" class="search"><input id="query" maxlength="40" value="${esc(catalog.q)}" placeholder="输入物品 ID 或名称，例如：复活币"><button class="primary">搜索</button><button type="button" class="quiet" id="resetSearch">清空</button></form>
      <div class="search-progress"><span id="searchProgress">${esc(catalogProgress())}</span><button type="button" id="previous" class="quiet" ${catalog.offset <= 0 || catalog.loading ? "disabled" : ""}>上一页</button><button type="button" id="next" class="quiet" ${previous || catalog.loading ? "disabled" : ""}>下一页</button></div>
      <div id="items" class="item-grid">${itemCards()}</div>`)}`;
  const form = $("#catalogForm");
  if (form) form.onsubmit = event => { event.preventDefault(); run(() => searchItems(0)); };
  if ($("#resetSearch")) $("#resetSearch").onclick = () => { catalog.q = ""; run(() => searchItems(0)); };
  if ($("#previous")) $("#previous").onclick = () => run(() => searchItems(Math.max(catalog.offset - catalog.size, 0)));
  if ($("#next")) $("#next").onclick = () => run(() => searchItems(catalog.offset + catalog.size));
  document.querySelectorAll("#items .icon-frame img").forEach(image => image.addEventListener("error", () => {
    image.hidden = true;
    const placeholder = image.nextElementSibling;
    if (placeholder) placeholder.hidden = false;
  }, { once: true }));
  document.querySelectorAll("#items [data-grant]").forEach(button => button.addEventListener("click", () => {
    const id = Number(button.dataset.grant);
    const item = catalog.items.find(row => Number(row.id) === id);
    run(async () => {
      if (!detail) {
        feedback("请先在上方选择账号与角色。", true);
        return;
      }
      formState.itemId = String(id);
      formState.itemName = item ? item.name : "";
      await switchPage("overview");
      await lookupGrantItem();
      feedback(`已把物品 ${item ? "「" + item.name + "」" : "#" + id} 带入发放表单。`);
      if ($("#grantCount")) $("#grantCount").focus();
    });
  }));
}

async function searchItems(offset) {
  const query = $("#query") ? $("#query").value.trim() : catalog.q;
  catalog.q = query;
  catalog.loading = true;
  renderCatalog();
  try {
    const data = await GmApi.items(query, offset, catalog.size);
    catalog.items = data.items;
    catalog.total = data.total;
    catalog.offset = offset;
    catalog.next = data.next;
    catalog.searched = true;
  } finally {
    catalog.loading = false;
    renderCatalog();
  }
}

function timeText(seconds) {
  if (!seconds) return "永久";
  const date = new Date(Number(seconds) * 1000);
  return Number.isNaN(date.getTime()) ? "-" : date.toLocaleString("zh-CN", { hour12: false });
}

function createdText(seconds) {
  if (!seconds) return "-";
  const date = new Date(Number(seconds) * 1000);
  return Number.isNaN(date.getTime()) ? "-" : date.toLocaleString("zh-CN", { hour12: false });
}

function itemIconCell(item) {
  return `<span class="table-icon"><img src="${esc(GmApi.iconUrl(item.id))}" loading="lazy" alt=""><span class="icon-placeholder" hidden>无图</span></span>`;
}

function renderInventory() {
  if (!detail) {
    $("#content").innerHTML = emptyPanel("请选择账号与角色后查看背包。");
    return;
  }
  const data = inventoryView.data;
  const items = data ? data.items : [];
  const rows = items.map(item => `<tr>
    <td>${esc(item.listName || item.list)}<small>槽位 ${esc(item.slot)} · UID ${esc(item.uidText || item.uid)}</small></td>
    <td>${itemIconCell(item)}<strong>${esc(item.name || "未命名")}</strong><small>#${esc(item.id)} · ${esc(item.kind || "-")}</small></td>
    <td>${number(item.count)}</td>
    <td>+${esc(item.upgrade || 0)} / 锻造 ${esc(item.refine || 0)}</td>
    <td>${item.amplifyType ? `增幅 ${esc(item.amplifyType)}:${esc(item.amplifyValue)}` : "-"}</td>
    <td>${esc(timeText(item.expire))}</td>
    <td>${item.locked ? '<span class="pill">已锁定</span>' : '<span class="muted">可操作</span>'}${item.isSealed ? ' <span class="pill">已封装</span>' : ""}</td>
  </tr>`).join("");
  const body = inventoryView.loading
    ? '<p class="empty-cart">正在读取背包…</p>'
    : inventoryView.error
      ? `<p class="empty-cart danger">${esc(inventoryView.error)}</p>`
      : !data
        ? '<p class="empty-cart">还没有读取背包。</p>'
        : !items.length
          ? '<p class="empty-cart">背包里没有物品。</p>'
          : `<div class="table-wrap"><table class="inventory-table"><thead><tr><th>位置</th><th>物品</th><th>数量</th><th>强化 / 锻造</th><th>增幅</th><th>期限</th><th>状态</th></tr></thead><tbody>${rows}</tbody></table></div>`;
  $("#content").innerHTML = `
    <div class="catalog-banner">
      <div><p class="eyebrow">INVENTORY</p><h2>背包与装备</h2><p>只读视图：GET /api/characters/{account}/{name}/inventory；发放物品后自动刷新。</p></div>
      <span class="library-count">${number(items.length)}<small>件物品</small></span>
    </div>
    ${panel("背包物品", `${data ? `<p class="notice">金币 ${number(data.gold)} · 复活币 ${number(data.reviveCoins)} · 胜利点数 ${number(data.winPoints)} · 背包扩展 ${number(data.expansion)} · 仓库容量 ${number(data.cargoCapacity)}</p>` : ""}${body}`)}`;
  document.querySelectorAll("#content .table-icon img").forEach(image => image.addEventListener("error", () => {
    image.hidden = true;
    const placeholder = image.nextElementSibling;
    if (placeholder) placeholder.hidden = false;
  }, { once: true }));
}

function renderMailbox() {
  if (!detail) {
    $("#content").innerHTML = emptyPanel("请选择账号与角色后查看邮箱。");
    return;
  }
  const data = mailboxView.data;
  const mails = data ? data.mails : [];
  const rows = mails.map(mail => {
    const attachments = Array.isArray(mail.attachments) && mail.attachments.length
      ? mail.attachments.map(row => `<span>${esc(row.name || "物品 #" + row.itemId)} ×${number(row.count)}</span>`).join("")
      : '<span class="muted">无附件</span>';
    const states = [mail.expired ? '<span class="pill danger">已过期</span>' : "", mail.system ? '<span class="pill">系统</span>' : "", mail.deletable ? "" : '<span class="pill">不可删除</span>'].filter(Boolean).join(" ");
    return `<tr>
      <td>${esc(mail.sender || "-")}<small>#${esc(mail.id)} · 状态 ${esc(mail.state)}</small></td>
      <td class="mail-subject"><strong>${esc(mail.text || "（无正文）")}</strong><small>${esc(createdText(mail.created))}</small></td>
      <td><div class="mail-attachments">${attachments}</div></td>
      <td>${number(mail.gold)}</td>
      <td>${esc(createdText(mail.created))}<small>到期 ${esc(timeText(mail.expires))}</small></td>
      <td>${states || '<span class="muted">-</span>'}</td>
    </tr>`;
  }).join("");
  const body = mailboxView.loading
    ? '<p class="empty-cart">正在读取邮箱…</p>'
    : mailboxView.error
      ? `<p class="empty-cart danger">${esc(mailboxView.error)}</p>`
      : !data
        ? '<p class="empty-cart">还没有读取邮箱。</p>'
        : !mails.length
          ? '<p class="empty-cart">邮箱是空的。</p>'
          : `<div class="table-wrap"><table class="mail-table"><thead><tr><th>发件人</th><th>内容</th><th>附件</th><th>金币</th><th>时间</th><th>状态</th></tr></thead><tbody>${rows}</tbody></table></div>`;
  $("#content").innerHTML = `
    <div class="catalog-banner">
      <div><p class="eyebrow">MAILBOX</p><h2>角色邮箱</h2><p>只读视图：GET /api/characters/{account}/{name}/mails；邮件发放后自动刷新。</p></div>
      <span class="library-count">${number(mails.length)}<small>封邮件</small></span>
    </div>
    ${panel("邮件列表", `${data && data.notLoaded ? `<p class="notice">服务端还有 ${number(data.notLoaded)} 封未加载的邮件。</p>` : ""}${body}`)}`;
}

async function loadInventory(force = false) {
  const value = detail && detail.detail;
  if (!value) { render(); return; }
  const key = characterKey(value);
  if (!force && inventoryView.key === key && inventoryView.data && !inventoryDirty) { render(); return; }
  inventoryView = { key, data: inventoryView.key === key ? inventoryView.data : null, loading: true, error: "" };
  render();
  try {
    const data = await GmApi.inventory(value.account, value.name);
    inventoryView = { key, data, loading: false, error: "" };
    inventoryDirty = false;
  } catch (error) {
    inventoryView = { key, data: null, loading: false, error: error.message };
  }
  render();
}

async function loadMailbox(force = false) {
  const value = detail && detail.detail;
  if (!value) { render(); return; }
  const key = characterKey(value);
  if (!force && mailboxView.key === key && mailboxView.data && !mailboxDirty) { render(); return; }
  mailboxView = { key, data: mailboxView.key === key ? mailboxView.data : null, loading: true, error: "" };
  render();
  try {
    const data = await GmApi.mails(value.account, value.name);
    mailboxView = { key, data, loading: false, error: "" };
    mailboxDirty = false;
  } catch (error) {
    mailboxView = { key, data: null, loading: false, error: error.message };
  }
  render();
}

function renderAudit() {
  if (!audit) {
    $("#content").innerHTML = panel("操作记录", '<p class="empty-cart">还没有读取操作记录。</p>');
    return;
  }
  if (!audit.items.length) {
    $("#content").innerHTML = panel("操作记录", '<p class="empty-cart">服务端还没有审计记录。任何写操作都会追加到这里。</p>');
    return;
  }
  const rows = audit.items.map(row => `<tr><td>${esc(row.at)}</td><td>${esc(row.operator)}</td><td>${esc(row.characterId)}</td><td>${esc(row.action)}</td><td><code>${esc(row.command)}</code></td><td>${esc(row.result)}</td><td>${row.ok ? "成功" : "失败"}</td></tr>`).join("");
  $("#content").innerHTML = panel("操作记录（最近 100 条）", `<div class="table-wrap"><table><thead><tr><th>时间</th><th>操作人</th><th>账号 / 角色</th><th>动作</th><th>命令</th><th>结果</th><th>状态</th></tr></thead><tbody>${rows}</tbody></table></div><p class="notice">来自 /api/audit 的行数组；字段已由适配层归一为 at / characterId / action / command / result。</p>`);
}

/* ───────────────────────── 任务管理 ───────────────────────── */
const questStatusText = { todo: "可接", active: "进行中", done: "已完成" };

function questCategoryLabel(key) {
  const rows = questView.data && Array.isArray(questView.data.categories) ? questView.data.categories : [];
  const row = rows.find(category => category.key === key);
  return row ? row.label : (key === "*" ? "全部" : key);
}

function questProgressText(row) {
  if (row.status === "done") return "已完成";
  if (row.status === "active") return row.progress ? `条件 ${number(row.progress.state)} · 槽 ${number(row.progress.slot)}` : "进行中";
  return "未接取";
}

function questPreCell(row) {
  const rows = Array.isArray(row.pre) ? row.pre : [];
  if (!rows.length) return '<span class="muted">-</span>';
  return rows.map(pre => `<span class="quest-pre${pre.done ? " done" : ""}">${pre.done ? "" : "前置："}${esc(pre.name || "#" + pre.id)}</span>`).join("");
}

function questRow(row) {
  const actions = [
    row.status === "done" ? "" : `<button type="button" class="quiet" data-quest="${row.id}" data-op="complete" title="写完成标记并清进行中槽">完成</button>`,
    `<button type="button" class="quiet" data-quest="${row.id}" data-op="chain" title="补齐该任务整条前置链">整链</button>`,
    row.status === "todo" ? "" : `<button type="button" class="quiet danger-button" data-quest="${row.id}" data-op="reset" title="删除完成标记与进行中槽">删记录</button>`
  ].filter(Boolean).join("");
  return `<tr>
    <td><span class="quest-state quest-state-${esc(row.status)}">${esc(questStatusText[row.status] || row.status)}</span></td>
    <td class="mail-subject"><strong>${esc(row.name || "#" + row.id)}</strong><small>#${esc(row.id)} · ${esc(row.grade || "-")}</small></td>
    <td>${esc(questCategoryLabel(row.category))}</td>
    <td>Lv.${esc(row.minLevel)}</td>
    <td>${esc(questProgressText(row))}</td>
    <td class="quest-pre-cell">${questPreCell(row)}</td>
    <td class="quest-actions">${actions || '<span class="muted">-</span>'}</td>
  </tr>`;
}

function renderQuests() {
  if (!detail) { $("#content").innerHTML = emptyPanel("请选择账号与角色后查看任务。"); return; }
  const view = questView;
  const data = view.data;
  const rows = data && Array.isArray(data.quests) ? data.quests : [];
  const categories = data && Array.isArray(data.categories) ? data.categories : [];
  const counts = data && data.statusCounts ? data.statusCounts : { todo: 0, active: 0, done: 0 };
  const total = categories.reduce((sum, row) => sum + Number(row.count || 0), 0);
  const categoryChips = [{ key: "*", label: "全部", count: total }].concat(categories.map(row => ({ key: row.key, label: row.label, count: row.count })));
  const statusChips = [{ key: "*", label: "全部状态" }, { key: "todo", label: "可接", count: counts.todo },
    { key: "active", label: "进行中", count: counts.active }, { key: "done", label: "已完成", count: counts.done }];
  const chip = (row, key) => `<button type="button" class="quest-chip${row.key === view[key] ? " active" : ""}" data-quest-${key}="${esc(row.key)}">${esc(row.label)}${row.count == null ? "" : ` <b>${number(row.count)}</b>`}</button>`;
  const progress = view.loading ? "正在读取任务目录…" : !data ? "还没有读取任务。"
    : `第 ${data.page} / ${data.pages} 页 · 本页 ${rows.length} 条 · 匹配 ${number(data.matched)} · 可写完成 ${number(data.ids ? data.ids.length : 0)} 个`;
  const body = view.loading
    ? '<p class="empty-cart">正在读取任务目录…</p>'
    : view.error ? `<p class="empty-cart danger">${esc(view.error)}</p>`
      : !data ? '<p class="empty-cart">还没有读取任务。</p>'
        : !rows.length ? '<p class="empty-cart">当前筛选没有任务。</p>'
          : `<div class="table-wrap"><table class="quest-table"><thead><tr><th>状态</th><th>任务</th><th>类别</th><th>等级</th><th>进度</th><th>前置</th><th>操作</th></tr></thead><tbody>${rows.map(questRow).join("")}</tbody></table></div>
            <div class="search-progress"><span>${esc(progress)}</span>
              <button type="button" class="quiet" id="questPrev" ${data.page <= 1 || view.loading ? "disabled" : ""}>上一页</button>
              <button type="button" class="quiet" id="questNext" ${data.page >= data.pages || view.loading ? "disabled" : ""}>下一页</button></div>`;
  $("#content").innerHTML = `
    <div class="catalog-banner">
      <div><p class="eyebrow">QUEST CONTROL</p><h2>任务管理</h2><p>列表走 GET /api/characters/{account}/{name}/quest-search；单条完成/重置写 /api/quests/action，批量写 /api/quests/batch，全部经服务端目录与状态复核并写审计。</p></div>
      <span class="library-count">${number(data ? data.total : 0)}<small>当前筛选任务</small></span>
    </div>
    ${panel("任务筛选与批量", `<div class="quest-chip-row"><span>类型</span>${categoryChips.map(row => chip(row, "category")).join("")}</div>
      <div class="quest-chip-row"><span>状态</span>${statusChips.map(row => chip(row, "status")).join("")}</div>
      <form id="questFilter" class="catalog-search-row">
        <input id="questQuery" maxlength="40" value="${esc(view.q)}" placeholder="按任务名搜索">
        <input id="questId" inputmode="numeric" maxlength="5" placeholder="任务 ID">
        <button type="button" id="questById" class="quiet">补任务</button>
        <button type="button" id="questClear" class="quiet danger-button">清空任务记录</button>
        <button type="button" id="questAll" class="quiet">完成当前筛选</button>
        <button type="submit" class="primary">搜索</button>
      </form>
      <p class="notice">完成 = 写完成标记并清进行中槽；删记录 = 删除完成标记与进行中槽，任务回到可接。每日/重复与成就/称号任务不接受完成标记，服务端逐条拒绝。职业范围：${esc(view.job === "any" ? "全部职业任务" : "仅本职业")} · <button type="button" class="text-button" id="questJobScope">切换</button></p>`)}
    ${panel("任务列表", body)}`;
  bindQuests();
}

function bindQuests() {
  if ($("#questJobScope")) $("#questJobScope").onclick = () => run(async () => {
    questView.job = questView.job === "any" ? "mine" : "any";
    questView.page = 1;
    await loadQuests(true);
  });
  document.querySelectorAll("#content [data-quest-category]").forEach(button => button.onclick = () => run(async () => {
    questView.category = button.dataset.questCategory;
    questView.page = 1;
    await loadQuests(true);
  }));
  document.querySelectorAll("#content [data-quest-status]").forEach(button => button.onclick = () => run(async () => {
    questView.status = button.dataset.questStatus;
    questView.page = 1;
    await loadQuests(true);
  }));
  const form = $("#questFilter");
  if (form) form.onsubmit = event => {
    event.preventDefault();
    run(async () => {
      questView.q = $("#questQuery") ? $("#questQuery").value.trim() : "";
      questView.page = 1;
      await loadQuests(true);
    });
  };
  if ($("#questById")) $("#questById").onclick = () => run(async () => {
    const raw = String($("#questId") ? $("#questId").value : "").trim();
    if (!/^[0-9]{1,5}$/.test(raw) || Number(raw) < 1 || Number(raw) > 29999) { feedback("任务 ID 须为 1–29999 的整数。", true); return; }
    await submitQuestAction(Number(raw), "complete");
  });
  if ($("#questClear")) $("#questClear").onclick = () => run(submitQuestClear);
  if ($("#questAll")) $("#questAll").onclick = () => run(submitQuestBatch);
  if ($("#questPrev")) $("#questPrev").onclick = () => run(async () => { questView.page = Math.max(1, questView.page - 1); await loadQuests(true); });
  if ($("#questNext")) $("#questNext").onclick = () => run(async () => { questView.page += 1; await loadQuests(true); });
  document.querySelectorAll("#content [data-quest][data-op]").forEach(button => button.onclick = () => run(() =>
    submitQuestAction(Number(button.dataset.quest), button.dataset.op)));
}

async function loadQuests(force = false) {
  const value = detail && detail.detail;
  if (!value) { render(); return; }
  const key = characterKey(value);
  if (!force && questView.key === key && questView.data && !questDirty) { render(); return; }
  questView = { ...questView, key, loading: true, error: "" };
  render();
  try {
    const data = await GmApi.questSearch(value.account, value.name, {
      q: questView.q, category: questView.category, status: questView.status, job: questView.job,
      page: questView.page, pageSize: questView.size
    });
    questView = { ...questView, data, loading: false, error: "" };
    questDirty = false;
  } catch (error) {
    questView = { ...questView, data: null, loading: false, error: error.message };
  }
  render();
}

async function submitQuestAction(quest, op) {
  const value = detail && detail.detail;
  if (!value) { feedback("请先选择账号与角色。", true); return; }
  const row = (questView.data && Array.isArray(questView.data.quests) ? questView.data.quests : []).find(item => Number(item.id) === quest);
  const label = row ? `「${row.name}」(#${quest})` : `#${quest}`;
  if (op === "complete") {
    if (row && row.status === "done") { feedback(`任务 ${label} 已经是完成状态。`, true); return; }
    if (!confirmAction([`将给 ${value.account} / ${value.name} 写任务完成标记：${label}。`, "服务端会先复核任务目录与当前状态；每日/重复任务会被拒绝。"])) return;
    const result = await GmApi.questAction(value.account, value.name, quest, "complete");
    reportSuccess(`已完成任务 ${label}`, result);
  } else if (op === "reset") {
    if (row && row.status === "todo") { feedback(`任务 ${label} 没有可删除的记录。`, true); return; }
    if (!confirmAction([`将删除 ${value.account} / ${value.name} 的任务记录：${label}。`, "完成标记与进行中槽一起删除，任务回到可接；已发奖励不回收。"])) return;
    const result = await GmApi.questAction(value.account, value.name, quest, "reset");
    reportSuccess(`已重置任务 ${label}`, result);
  } else if (op === "chain") {
    if (!confirmAction([`将补全 ${value.name} 的任务整链：${label} 及其全部前置。`, "整链由服务端展开前置闭包后一次提交。"])) return;
    const result = await GmApi.questChain(value.account, value.name, quest);
    reportSuccess(`已补全任务整链 ${label}`, result);
  } else return;
  questDirty = true;
  await loadQuests(true);
  await reloadCharacter();
}

async function submitQuestBatch() {
  const value = detail && detail.detail;
  const data = questView.data;
  if (!value || !data) { feedback("请先读取任务列表。", true); return; }
  const ids = Array.isArray(data.ids) ? data.ids : [];
  if (!ids.length) { feedback("当前筛选没有可写完成的任务（每日/重复/成就/称号不参与批量）。", true); return; }
  if (!confirmAction([`将把当前筛选的 ${ids.length} 个任务一次写成完成：`, "不含每日、重复、成就与称号任务；服务端复核目录后原子提交。"])) return;
  const result = await GmApi.questBatch(value.account, value.name, ids);
  reportSuccess(`已提交 ${ids.length} 个任务的完成标记`, result);
  questDirty = true;
  await loadQuests(true);
  await reloadCharacter();
}

async function submitQuestClear() {
  const value = detail && detail.detail;
  if (!value) return;
  if (!confirmAction([`将清空 ${value.account} / ${value.name} 的全部任务完成记录。`, "只删完成标记，不动进行中槽；已发奖励不回收，操作写审计。"])) return;
  const result = await GmApi.questClear(value.account, value.name);
  reportSuccess("已清空任务完成记录", result);
  questDirty = true;
  await loadQuests(true);
  await reloadCharacter();
}

/* ───────────────────────── 职业与技能 ───────────────────────── */
function careerJobs() {
  const data = careerView.data;
  return data && Array.isArray(data.options) ? data.options : [];
}

function careerJobRow(job) {
  return careerJobs().find(row => Number(row.job) === Number(job));
}

function careerBranchRow(job, branch) {
  const row = careerJobRow(job);
  const branches = row && Array.isArray(row.branches) ? row.branches : [];
  return branches.find(item => Number(item.branch) === Number(branch));
}

function careerAwakenings(job, branch) {
  const row = careerBranchRow(job, branch);
  return row && Array.isArray(row.awakenings) ? row.awakenings : [];
}

function careerJobOptions(job) {
  return careerJobs().map(row => `<option value="${row.job}"${Number(row.job) === Number(job) ? " selected" : ""}>${esc(row.name || "职业 " + row.job)}</option>`).join("");
}

function careerBranchOptions(job, branch) {
  const row = careerJobRow(job);
  const branches = row && Array.isArray(row.branches) ? row.branches : [];
  return branches.map(item => `<option value="${item.branch}"${Number(item.branch) === Number(branch) ? " selected" : ""}>${esc(item.name || "分支 " + item.branch)}</option>`).join("");
}

function careerAwakeningOptions(job, branch, awakening) {
  return careerAwakenings(job, branch).map(stage => `<option value="${stage.stage}"${Number(stage.stage) === Number(awakening) ? " selected" : ""}>${esc(stage.name || (stage.stage === 0 ? "未觉醒" : stage.stage + " 觉"))}</option>`).join("");
}

function careerSelection() {
  const data = careerView.data;
  if (!data) return { job: 0, branch: 0, awakening: 0 };
  const job = careerForm.job == null ? data.job : careerForm.job;
  const branch = careerForm.branch == null ? data.branch : careerForm.branch;
  const awakening = careerForm.awakening == null ? data.awakening : careerForm.awakening;
  return { job: Number(job), branch: Number(branch), awakening: Number(awakening) };
}

function renderCareer() {
  const content = $("#content");
  if (!detail) { content.innerHTML = emptyPanel("请选择账号与角色后查看职业。"); return; }
  const view = careerView;
  const data = view.data;
  if (view.error) { content.innerHTML = panel("职业与技能", `<p class="empty-cart danger">${esc(view.error)}</p>`); return; }
  if (!data) { content.innerHTML = panel("职业与技能", `<p class="empty-cart">${view.loading ? "正在读取职业与技能…" : "还没有读取职业数据。"}</p>`); return; }
  const selection = careerSelection();
  const skills = Array.isArray(data.skills) ? data.skills : [];
  const skillRows = skills.map(skill => `<tr><td><code>${esc(skill.id)}</code></td><td>${esc(skill.name || "技能 " + skill.id)}</td><td>Lv.${esc(skill.level)}</td></tr>`).join("");
  const sp = data.sp == null ? "未初始化" : number(data.sp);
  const tp = data.tp == null ? "未初始化" : number(data.tp);
  content.innerHTML = `
    <div class="catalog-banner">
      <div><p class="eyebrow">CLASS &amp; SKILLS</p><h2>职业与技能</h2>
        <p>当前：Lv.${esc(data.level)} · ${esc(data.jobName)} · ${esc(data.branchName)} · ${esc(data.awakeningName)}　分支 ${esc(data.branch)} · 觉醒 ${esc(data.awakening)} · 版本 ${esc(data.rev)}</p></div>
      <div class="career-banner-side">
        <span class="quest-state ${data.online ? "quest-state-active" : "quest-state-todo"}">${data.online ? "在线" : "离线"}</span>
        <span class="library-count">${number(skills.length)}<small>已学技能</small></span>
      </div>
    </div>
    <div class="overview-metrics">
      <div class="overview-metric"><span>SP</span><strong>${esc(sp)}</strong><small>当前技能树可用</small></div>
      <div class="overview-metric"><span>TP</span><strong>${esc(tp)}</strong><small>当前技能树可用</small></div>
      <div class="overview-metric"><span>额外 SP</span><strong>${number(data.bonusSp)}</strong><small>非等级基础点数</small></div>
      <div class="overview-metric"><span>额外 TP</span><strong>${number(data.bonusTp)}</strong><small>非等级基础点数</small></div>
    </div>
    ${panel("转职与觉醒", `<form id="careerForm">
      <div class="form-grid">
        <label>基础职业<select id="careerJob">${careerJobOptions(selection.job)}</select></label>
        <label>转职分支<select id="careerBranch">${careerBranchOptions(selection.job, selection.branch)}</select></label>
        <label>觉醒阶段<select id="careerAwakening">${careerAwakeningOptions(selection.job, selection.branch, selection.awakening)}</select></label>
      </div>
      <div class="form-actions"><small>换基础职业要求账号离线（先点「踢回选角」）；同职业改分支/觉醒可在线提交。写入成功后角色会被送回选角，重新进入才按新职业投影技能、属性与外观。</small>
        <div><button type="button" class="quiet" id="careerKick" ${data.online ? "" : "disabled"}>踢回选角</button><button class="primary" type="submit">写入转职/觉醒</button></div></div>
    </form>`)}
    ${panel("技能点", `<form id="pointsForm">
      <div class="form-grid">
        <label>额外 SP（0–50000）<input id="careerSp" type="number" min="0" max="50000" value="${esc(data.bonusSp == null ? 0 : data.bonusSp)}"></label>
        <label>额外 TP（0–50000）<input id="careerTp" type="number" min="0" max="50000" value="${esc(data.bonusTp == null ? 0 : data.bonusTp)}"></label>
      </div>
      <div class="form-actions"><small>只改额外点数来源，不改等级基础额度；写入由服务端按 0–50000 复核并审计。</small>
        <div><button class="primary" type="submit" data-points="sp">写入 SP</button><button class="primary" type="submit" data-points="tp">写入 TP</button></div></div>
    </form>
    <form id="resetForm" class="form-divider">
      <div class="form-actions"><small>重置技能点：按当前分支与觉醒重建双技能树，SP/TP 恢复为当前等级的完整额度，已登记的额外点数保留。在线角色会被送回选角。</small>
        <div><button class="danger-button" type="submit">重置技能点</button></div></div>
    </form>`)}
    ${panel("已学技能", data.initialized === false
      ? '<p class="notice">该角色技能树尚未初始化：先进入一次角色再操作。</p>'
      : !skills.length ? '<p class="empty-cart">没有已学技能。</p>'
        : `<div class="table-wrap"><table class="skill-table"><thead><tr><th>技能 ID</th><th>名称</th><th>等级</th></tr></thead><tbody>${skillRows}</tbody></table></div>`)}`;
  bindCareer(selection);
}

function bindCareer(selection) {
  const jobSelect = $("#careerJob");
  if (jobSelect) jobSelect.onchange = () => {
    const job = Number(jobSelect.value);
    const row = careerJobRow(job);
    const branches = row && Array.isArray(row.branches) ? row.branches : [];
    careerForm = { job, branch: branches.length ? Number(branches[0].branch) : 0, awakening: 0 };
    render();
  };
  const branchSelect = $("#careerBranch");
  if (branchSelect) branchSelect.onchange = () => {
    careerForm = { job: Number(jobSelect ? jobSelect.value : selection.job), branch: Number(branchSelect.value), awakening: 0 };
    render();
  };
  const awakeningSelect = $("#careerAwakening");
  if (awakeningSelect) awakeningSelect.onchange = () => {
    careerForm = { ...careerForm, awakening: Number(awakeningSelect.value) };
  };
  const form = $("#careerForm");
  if (form) form.onsubmit = event => { event.preventDefault(); run(submitCareer); };
  const points = $("#pointsForm");
  if (points) points.onsubmit = event => {
    event.preventDefault();
    run(() => submitPoints(event.submitter && event.submitter.dataset.points === "tp" ? "tp" : "sp"));
  };
  const reset = $("#resetForm");
  if (reset) reset.onsubmit = event => { event.preventDefault(); run(submitResetSkills); };
  if ($("#careerKick")) $("#careerKick").onclick = () => run(async () => {
    const value = detail && detail.detail;
    if (!value) return;
    if (!confirmAction([`将把 ${value.account} / ${value.name} 踢回选角。`])) return;
    const result = await GmApi.kick(value.account, value.name);
    reportSuccess("已请求让角色回到选角", result);
    careerDirty = true;
    await loadCareer(true);
  });
}

async function loadCareer(force = false) {
  const value = detail && detail.detail;
  if (!value) { render(); return; }
  const key = characterKey(value);
  if (!force && careerView.key === key && careerView.data && !careerDirty) { render(); return; }
  careerView = { ...careerView, key, loading: true, error: "" };
  render();
  try {
    const data = await GmApi.career(value.account, value.name);
    careerView = { ...careerView, key, data, loading: false, error: "" };
    careerForm = { job: null, branch: null, awakening: null };
    careerDirty = false;
  } catch (error) {
    careerView = { ...careerView, key, data: null, loading: false, error: error.message };
  }
  render();
}

async function submitCareer() {
  const value = detail && detail.detail;
  if (!value || !careerView.data) return;
  const job = Number($("#careerJob").value);
  const branch = Number($("#careerBranch").value);
  const awakening = Number($("#careerAwakening").value);
  const jobRow = careerJobRow(job);
  const branchRow = careerBranchRow(job, branch);
  const stageRow = careerAwakenings(job, branch).find(stage => Number(stage.stage) === awakening);
  const jobName = jobRow ? jobRow.name : "职业 " + job;
  const branchName = branchRow ? branchRow.name : "分支 " + branch;
  const stageName = stageRow ? stageRow.name : (awakening === 0 ? "未觉醒" : awakening + " 觉");
  const changing = job !== Number(careerView.data.job);
  if (!confirmAction([
    `将把 ${value.account} / ${value.name} 的转职写为：${jobName} · ${branchName} · ${stageName}。`,
    changing ? "更换基础职业要求账号离线；在线角色会被服务端拒绝。" : "同职业改分支/觉醒允许在线提交。",
    "写入成功后角色会被送回选角，重新进入才按新职业投影技能、属性与外观。"
  ])) return;
  const result = await GmApi.transfer(value.account, value.name, job, branch, awakening);
  reportSuccess(`已写入转职：${jobName} · ${branchName} · ${stageName}`, result);
  careerDirty = true;
  await loadCareer(true);
  await reloadCharacter();
}

async function submitResetSkills() {
  const value = detail && detail.detail;
  if (!value) return;
  if (!confirmAction([`将重置 ${value.account} / ${value.name} 的技能点。`, "按当前分支与觉醒重建双技能树，SP/TP 恢复为当前等级完整额度；在线角色会被送回选角。"])) return;
  const result = await GmApi.resetSkills(value.account, value.name);
  reportSuccess("已重置技能点", result);
  careerDirty = true;
  await loadCareer(true);
  await reloadCharacter();
}

async function submitPoints(kind) {
  const value = detail && detail.detail;
  if (!value) return;
  const input = kind === "tp" ? $("#careerTp") : $("#careerSp");
  const amount = Number(input ? input.value : "");
  if (!Number.isInteger(amount) || amount < 0 || amount > 50000) { feedback("额外 SP/TP 须为 0–50000 的整数。", true); return; }
  const label = kind === "tp" ? "额外 TP" : "额外 SP";
  if (!confirmAction([`将把 ${value.account} / ${value.name} 的${label}设为 ${amount}。`, "只改额外点数来源，不改等级基础额度。"])) return;
  const result = kind === "tp" ? await GmApi.setTp(value.account, value.name, amount) : await GmApi.setSp(value.account, value.name, amount);
  reportSuccess(`已写入${label} ${amount}`, result);
  careerDirty = true;
  await loadCareer(true);
  await reloadCharacter();
}

function renderShell() {
  document.body.dataset.page = page;
  document.querySelectorAll("#nav button").forEach(button => button.classList.toggle("active", button.dataset.page === page));
  const title = PAGES[page] || page;
  $("#pageTitle").textContent = title;
  $("#pageHeading").textContent = title;
}

function render() {
  renderShell();
  if (page === "catalog") renderCatalog();
  else if (page === "audit") renderAudit();
  else if (page === "inventory") renderInventory();
  else if (page === "mailbox") renderMailbox();
  else if (page === "quests") renderQuests();
  else if (page === "career") renderCareer();
  else renderOverview();
}

async function refreshActiveReadView() {
  if (page === "inventory") await loadInventory(true);
  else if (page === "mailbox") await loadMailbox(true);
}

async function switchPage(next) {
  if (!PAGES[next]) return;
  page = next;
  renderShell();
  if (page === "catalog" && !catalog.searched) await searchItems(0);
  else if (page === "audit") {
    audit = await GmApi.audit(100);
    render();
  } else if (page === "inventory") {
    render();
    await loadInventory();
  } else if (page === "mailbox") {
    render();
    await loadMailbox();
  } else if (page === "quests") {
    render();
    await loadQuests();
  } else if (page === "career") {
    render();
    await loadCareer();
  } else render();
}

async function refreshCurrent() {
  feedback("");
  await loadStatus();
  if (page === "catalog") {
    await searchItems(catalog.searched ? catalog.offset : 0);
    return;
  }
  if (page === "audit") {
    audit = await GmApi.audit(100);
    render();
    return;
  }
  if (page === "inventory") {
    await loadInventory(true);
    return;
  }
  if (page === "mailbox") {
    await loadMailbox(true);
    return;
  }
  if (page === "quests") {
    await loadQuests(true);
    return;
  }
  if (page === "career") {
    await loadCareer(true);
    return;
  }
  await loadAccounts();
  render();
}

function bindShell() {
  $("#nav").addEventListener("click", event => {
    const button = event.target.closest("[data-page]");
    if (!button || button.disabled) return;
    run(() => switchPage(button.dataset.page));
  });
  $("#accountSearchForm").onsubmit = event => {
    event.preventDefault();
    run(async () => { await loadAccounts(); await refreshActiveReadView(); render(); });
  };
  $("#accounts").onchange = () => run(async () => { await loadCharacters(); await refreshActiveReadView(); render(); });
  $("#characters").onchange = () => run(async () => { await loadDetail(); await refreshActiveReadView(); render(); });
  $("#refresh").onclick = () => run(refreshCurrent);
  $("#syncNow").onclick = () => run(refreshCurrent);
  $("#floatingRefresh").onclick = () => run(refreshCurrent);
  $("#dismissFeedback").onclick = () => feedback("");
  $("#theme").onclick = () => {
    document.documentElement.dataset.theme = document.documentElement.dataset.theme === "dark" ? "light" : "dark";
    localStorage.setItem("gm100.theme", document.documentElement.dataset.theme);
  };
  $("#autoSync").onclick = () => {
    autoSync = !autoSync;
    $("#autoSync").textContent = "心跳：" + (autoSync ? "开" : "关");
    $("#autoSync").setAttribute("aria-pressed", String(autoSync));
    setSync(autoSync ? "心跳已开启 · 等待下一次探测" : "心跳已暂停");
  };
  document.addEventListener("click", event => {
    if (event.target.closest("[data-refresh-local]")) run(refreshCurrent);
  });
  document.addEventListener("keydown", event => {
    if (event.altKey && event.key.toLowerCase() === "r") {
      event.preventDefault();
      run(refreshCurrent);
    }
  });
  document.documentElement.dataset.theme = localStorage.getItem("gm100.theme") || "light";
}

function startHeartbeat() {
  clearInterval(heartbeatTimer);
  heartbeatTimer = setInterval(async () => {
    if (!autoSync || busy) return;
    try {
      await loadStatus();
      // 页面若在服务端启动过程中打开，账号/角色可能为空；心跳顺带补一次首屏，不需要手动刷新。
      if (!accountRows.length || (!detail && characterRows.length)) {
        await loadAccounts();
        render();
      }
    } catch (error) {
      setConnection(false, error.message);
      setSync("心跳失败：" + error.message);
    }
  }, 10000);
}

async function boot() {
  bindShell();
  try {
    await loadStatus();
    await loadAccounts();
    render();
    if (status) feedback("");
  } catch (error) {
    setConnection(false, error.message);
    setSync("连接失败：" + error.message);
    feedback(error.message, true);
    toast(error.message, true);
    render();
  }
  startHeartbeat();
}

document.addEventListener("DOMContentLoaded", boot, { once: true });
