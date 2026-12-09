(function() {
  if (window.location.search && window.history.replaceState) window.history.replaceState(null, '', '/woodpecker');
  var REPORT_FEE = 1000000;
  var PAGE_SIZE = 8;

  var state = {
    characterId: "",
    characterName: "",
    gold: 0,
    quota: { limit: 5, used: 0, remaining: 5, resetInSec: 0 },
    sort: "speed",
    range: "today",
    tab: "clears",
    records: [],
    hasQueried: false,
    page: 1,
    myReports: [],
    selectedRecord: null,
    busy: false
  };

  function $(id) { return document.getElementById(id); }


  function esc(str) {
    if (str === null || str === undefined) return "";
    return String(str)
      .replace(/&/g, "&amp;")
      .replace(/</g, "&lt;")
      .replace(/>/g, "&gt;")
      .replace(/"/g, "&quot;");
  }

  function formatNum(n) {
    if (n == null) return "—";
    var s = String(Math.floor(Number(n) || 0));
    return s.replace(/\B(?=(\d{3})+(?!\d))/g, ",");
  }

  function formatDuration(ms) {
    ms = Number(ms) || 0;
    if (ms <= 0) return "--";
    var totalSec = ms / 1000;
    if (totalSec < 60) {
      return totalSec.toFixed(2) + " 秒";
    }
    var mins = Math.floor(totalSec / 60);
    var rem = totalSec - mins * 60;
    return mins + "分" + (rem < 10 ? "0" : "") + rem.toFixed(1) + "秒";
  }

  function formatTime(iso) {
    if (!iso) return "--";
    var d = new Date(iso);
    if (isNaN(d.getTime())) return iso;
    function pad(v) { return v < 10 ? "0" + v : String(v); }
    return pad(d.getMonth() + 1) + "-" + pad(d.getDate()) + " " +
      pad(d.getHours()) + ":" + pad(d.getMinutes()) + ":" + pad(d.getSeconds());
  }

  function statusBadge(st) {
    if (st === "confirmed") return '<span class="status-pill st-confirmed">核实作弊·待发奖</span>';
    if (st === "rewarded") return '<span class="status-pill st-rewarded">核实作弊·已发奖</span>';
    if (st === "dismissed") return '<span class="status-pill st-dismissed">已驳回</span>';
    return '<span class="status-pill st-pending">待GM复审</span>';
  }

  var toastTimer = null;
  function showToast(msg, isErr) {
    var el = $("toast");
    el.className = "toast show" + (isErr ? " err" : "");
    el.innerHTML = esc(msg);
    if (toastTimer) clearTimeout(toastTimer);
    toastTimer = setTimeout(function() {
      el.className = "toast";
    }, 3500);
  }

  function ajaxJSON(method, url, body, cb) {
    var xhr = new XMLHttpRequest();
    xhr.open(method, url, true);
    xhr.setRequestHeader("X-Woodpecker-Request", "1");
    if (method === "POST") {
      xhr.setRequestHeader("Content-Type", "application/json; charset=utf-8");
    }
    xhr.onreadystatechange = function() {
      if (xhr.readyState !== 4) return;
      var data = null;
      try {
        data = JSON.parse(xhr.responseText || "{}");
      } catch (e) {
        cb("服务端响应解析失败", null, xhr.status);
        return;
      }
      if (xhr.status >= 200 && xhr.status < 300 && data && data.ok) {
        cb(null, data, xhr.status);
      } else {
        cb((data && data.message) || ("请求失败 (" + xhr.status + ")"), data, xhr.status);
      }
    };
    xhr.onerror = function() {
      cb("网络连接失败，请稍后重试", null, 0);
    };
    xhr.send(body ? JSON.stringify(body) : null);
  }

  function renderHeader() {
    var nameText = state.characterName ? state.characterName : "未知角色";
    $("char-meta").innerHTML =
      "当前角色：<strong>" + esc(nameText) + "</strong>（ID: <strong>" + esc(state.characterId || "--") + "</strong>）";
    $("gold-val").innerHTML = formatNum(state.gold) + " 金币";

    var q = state.quota || { limit: 5, remaining: 0, resetInSec: 0 };
    var qEl = $("quota-val");
    qEl.innerHTML = q.remaining + " / " + q.limit + " 次";
    qEl.className = q.remaining > 0 ? "val-quota" : "val-quota-zero";

    var hintEl = $("quota-reset-hint");
    if (q.remaining <= 0 && q.resetInSec > 0) {
      var mins = Math.ceil(q.resetInSec / 60);
      hintEl.innerHTML = "本小时额度已用尽，约 " + mins + " 分钟后恢复 1 次";
    } else if (q.used > 0 && q.resetInSec > 0) {
      var rmins = Math.ceil(q.resetInSec / 60);
      hintEl.innerHTML = "本小时已查 " + q.used + " 次，最早记录约 " + rmins + " 分钟后释放";
    } else {
      hintEl.innerHTML = "每角色每小时限查 5 次";
    }

    $("btn-query").disabled = state.busy || q.remaining <= 0;
    $("my-count").innerHTML = String((state.myReports || []).length);
  }

  function renderClears() {
    var tbody = $("clears-tbody");
    var empty = $("clears-empty");
    var table = $("clears-table");

    if (!state.hasQueried) {
      table.className = "data-table hidden";
      empty.className = "empty-box";
      empty.innerHTML =
        '请设置副本名称与排序方式后，点击右上角 <strong>「查询通关记录」</strong><br>' +
        '每个角色每小时最多查询 <strong>5 次</strong>，打开本界面不会消耗查询次数。';
      $("btn-prev").disabled = true;
      $("btn-next").disabled = true;
      $("page-info").innerHTML = "1 / 1";
      return;
    }

    var list = state.records || [];
    if (list.length === 0) {
      table.className = "data-table hidden";
      empty.className = "empty-box";
      empty.innerHTML = "当前筛选条件下暂无通关记录。<br>可清空副本名称或切换「近7日」后再次查询。";
      $("clears-summary").innerHTML = "共找到 0 条通关记录";
      $("btn-prev").disabled = true;
      $("btn-next").disabled = true;
      $("page-info").innerHTML = "1 / 1";
      return;
    }

    table.className = "data-table";
    empty.className = "empty-box hidden";

    var totalPages = Math.ceil(list.length / PAGE_SIZE);
    if (state.page > totalPages) state.page = totalPages;
    if (state.page < 1) state.page = 1;
    var start = (state.page - 1) * PAGE_SIZE;
    var end = Math.min(start + PAGE_SIZE, list.length);

    var html = [];
    for (var i = start; i < end; i++) {
      var r = list[i];
      var speedCls = (r.durationMs > 0 && r.durationMs < 20000) ? "speed-fast" : "speed-val";
      var btnHtml;
      if (r.isSelf) {
        btnHtml = '<button type="button" class="report-btn" disabled>本人记录</button>';
      } else if (r.alreadyReportedByMe) {
        btnHtml = '<button type="button" class="report-btn" disabled>已举报</button>';
      } else {
        btnHtml = '<button type="button" class="report-btn" data-idx="' + i + '">举报</button>';
      }
      html.push(
        '<tr>' +
          '<td>' + esc(r.characterName || "未命名") + '<span class="sub-line">ID: ' + esc(r.characterId) + (r.profession ? (' · ' + esc(r.profession)) : '') + '</span></td>' +
          '<td><span class="fame-val">' + formatNum(r.fame) + '</span></td>' +
          '<td>' + esc(r.dungeonName || ("副本#" + r.dungeonId)) + '<span class="diff-tag">' + esc(r.difficultyLabel || "") + '</span></td>' +
          '<td><span class="' + speedCls + '">' + esc(formatDuration(r.durationMs)) + '</span></td>' +
          '<td><span class="count-val">' + (r.dailyClearCount || 1) + ' 次</span></td>' +
          '<td>' + esc(formatTime(r.finishedAt)) + '</td>' +
          '<td style="text-align:center;">' + btnHtml + '</td>' +
        '</tr>'
      );
    }
    tbody.innerHTML = html.join("");

    var btns = tbody.getElementsByTagName("button");
    for (var j = 0; j < btns.length; j++) {
      var idxAttr = btns[j].getAttribute("data-idx");
      if (idxAttr !== null) {
        (function(recordIndex) {
          btns[j].onclick = function() { openReportModal(state.records[recordIndex]); };
        })(parseInt(idxAttr, 10));
      }
    }

    var sortText = state.sort === "daily_count" ? "按当日通关次数" : "按通关速度";
    var rangeText = state.range === "7d" ? "近7日" : "今日";
    $("clears-summary").innerHTML = "共 " + list.length + " 条记录（" + rangeText + " · " + sortText + " · 翻页不消耗次数）";
    $("page-info").innerHTML = state.page + " / " + totalPages;
    $("btn-prev").disabled = state.page <= 1;
    $("btn-next").disabled = state.page >= totalPages;
  }

  function renderMine() {
    var list = state.myReports || [];
    var table = $("mine-table");
    var empty = $("mine-empty");
    var tbody = $("mine-tbody");

    if (list.length === 0) {
      table.className = "data-table hidden";
      empty.className = "empty-box";
      return;
    }
    table.className = "data-table";
    empty.className = "empty-box hidden";

    var html = [];
    var maxShow = Math.min(list.length, 9);
    for (var i = 0; i < maxShow; i++) {
      var r = list[i];
      var noteText = r.reviewNote ? ("GM备注：" + r.reviewNote) : (r.reason ? ("举报说明：" + r.reason) : "—");
      html.push(
        '<tr>' +
          '<td>' + esc(r.suspectCharacterName || "未知") + '<span class="sub-line">ID: ' + esc(r.suspectCharacterId) + '</span></td>' +
          '<td><span class="fame-val">' + formatNum(r.suspectFame) + '</span></td>' +
          '<td>' + esc(r.dungeonName) + '<span class="sub-line">' + esc(formatDuration(r.durationMs)) + ' · 当日 ' + (r.dailyClearCount || 1) + ' 次</span></td>' +
          '<td>' + esc(formatTime(r.createdAt)) + '</td>' +
          '<td>' + statusBadge(r.status) + '</td>' +
          '<td title="' + esc(noteText) + '">' + esc(noteText) + '</td>' +
        '</tr>'
      );
    }
    tbody.innerHTML = html.join("");
  }

  function openReportModal(rec) {
    if (!rec) return;
    state.selectedRecord = rec;
    var shortHash = (rec.completionHash || "").substring(0, 12);
    $("modal-detail").innerHTML =
      '<div><span class="lbl">被举报角色：</span>' + esc(rec.characterName) + '（ID: ' + esc(rec.characterId) + '）&nbsp;&nbsp;&nbsp;&nbsp;' +
      '<span class="lbl">名望值：</span><span class="gold">' + formatNum(rec.fame) + '</span></div>' +
      '<div><span class="lbl">通关副本：</span>' + esc(rec.dungeonName) + ' [' + esc(rec.difficultyLabel) + ']&nbsp;&nbsp;&nbsp;&nbsp;' +
      '<span class="lbl">通关速度：</span>' + esc(formatDuration(rec.durationMs)) + '（当日 ' + (rec.dailyClearCount || 1) + ' 次）</div>' +
      '<div><span class="lbl">通关时间：</span>' + esc(formatTime(rec.finishedAt)) + '&nbsp;&nbsp;&nbsp;&nbsp;' +
      '<span class="lbl">记录指纹：</span>#' + esc(shortHash) + '</div>';

    var enough = state.gold >= REPORT_FEE;
    $("modal-cost-line").innerHTML =
      "确认举报将扣除 1,000,000 金币（100万金币）｜ 当前持有：" + formatNum(state.gold) + " 金币" +
      (enough ? "" : "（金币不足 100万，无法提交）");
    $("report-reason").value = "";
    $("modal-error").innerHTML = enough ? "" : "当前角色携带金币不足 100万，无法提交举报。";
    $("btn-modal-confirm").disabled = !enough || state.busy;
    $("report-modal").className = "modal-mask open";
  }

  function closeReportModal() {
    state.selectedRecord = null;
    $("report-modal").className = "modal-mask";
  }

  function loadMeta(silent) {
    ajaxJSON("GET", "/api/woodpecker/meta", null, function(err, resp) {
      if (err) {
        if (!silent) showToast(err, true);
        $("char-meta").innerHTML = esc(err);
        return;
      }
      var d = resp.data || {};
      state.characterId = d.characterId || "";
      state.characterName = d.characterName || "";
      state.gold = Number(d.gold) || 0;
      if (d.quota) state.quota = d.quota;
      state.myReports = d.myReports || [];
      renderHeader();
      renderMine();
    });
  }

  function runQuery() {
    if (state.busy) return;
    if (state.quota && state.quota.remaining <= 0) {
      showToast("本角色每小时仅限查询 5 次，请稍后再试", true);
      return;
    }
    state.busy = true;
    renderHeader();
    $("clears-summary").innerHTML = "正在查询通关记录…";

    var dungeon = ($("dungeon-input").value || "").replace(/^\s+|\s+$/g, "");
    var url = "/api/woodpecker/clears?dungeon=" + encodeURIComponent(dungeon) +
      "&sort=" + encodeURIComponent(state.sort) +
      "&range=" + encodeURIComponent(state.range);

    ajaxJSON("GET", url, null, function(err, resp) {
      state.busy = false;
      if (resp && resp.data && resp.data.quota) {
        state.quota = resp.data.quota;
      }
      if (err) {
        showToast(err, true);
        renderHeader();
        return;
      }
      var d = resp.data || {};
      state.records = d.records || [];
      state.hasQueried = true;
      state.page = 1;
      if (typeof d.gold === "number") state.gold = d.gold;
      renderHeader();
      renderClears();
      showToast("查询完成，共 " + state.records.length + " 条记录（剩余 " + state.quota.remaining + "/5 次）", false);
    });
  }

  function submitReport() {
    if (state.busy || !state.selectedRecord) return;
    if (state.gold < REPORT_FEE) {
      $("modal-error").innerHTML = "金币不足 100万，无法提交举报";
      return;
    }
    state.busy = true;
    $("btn-modal-confirm").disabled = true;
    $("modal-error").innerHTML = "正在扣款并报送 GM 复审…";

    var rec = state.selectedRecord;
    var payload = {
      suspectCharacterId: rec.characterId,
      completionHash: rec.completionHash,
      reason: ($("report-reason").value || "").replace(/^\s+|\s+$/g, "")
    };
    ajaxJSON("POST", "/api/woodpecker/report", payload, function(err, resp) {
      state.busy = false;
      if (err) {
        $("modal-error").innerHTML = esc(err);
        $("btn-modal-confirm").disabled = state.gold < REPORT_FEE;
        return;
      }
      var d = resp.data || {};
      if (typeof d.gold === "number") {
        state.gold = d.gold;
      }
      rec.alreadyReportedByMe = true;
      if (d.report) {
        state.myReports.unshift(d.report);
      }
      closeReportModal();
      renderHeader();
      renderClears();
      renderMine();
      showToast("举报成功！已扣除 100万金币并报送 GM 复审，核实作弊将发放奖励！", false);
    });
  }

  function switchTab(t) {
    state.tab = t;
    $("tab-clears").className = "tab-btn" + (t === "clears" ? " active" : "");
    $("tab-mine").className = "tab-btn" + (t === "mine" ? " active" : "");
    $("panel-clears").className = t === "clears" ? "" : "hidden";
    $("panel-mine").className = t === "mine" ? "" : "hidden";
    if (t === "mine") {
      renderMine();
    }
  }

  function setSort(s) {
    state.sort = s;
    $("sort-speed").className = "opt-btn" + (s === "speed" ? " active" : "");
    $("sort-daily").className = "opt-btn" + (s === "daily_count" ? " active" : "");
  }

  function setRange(r) {
    state.range = r;
    $("range-today").className = "opt-btn" + (r === "today" ? " active" : "");
    $("range-7d").className = "opt-btn" + (r === "7d" ? " active" : "");
  }

  $("tab-clears").onclick = function() { switchTab("clears"); };
  $("tab-mine").onclick = function() { switchTab("mine"); };
  $("sort-speed").onclick = function() { setSort("speed"); };
  $("sort-daily").onclick = function() { setSort("daily_count"); };
  $("range-today").onclick = function() { setRange("today"); };
  $("range-7d").onclick = function() { setRange("7d"); };
  $("btn-query").onclick = runQuery;
  $("dungeon-input").onkeydown = function(e) {
    e = e || window.event;
    if ((e.keyCode || e.which) === 13) runQuery();
  };
  $("btn-prev").onclick = function() {
    if (state.page > 1) { state.page--; renderClears(); }
  };
  $("btn-next").onclick = function() {
    var totalPages = Math.ceil((state.records || []).length / PAGE_SIZE);
    if (state.page < totalPages) { state.page++; renderClears(); }
  };
  $("btn-refresh-mine").onclick = function() { loadMeta(false); };
  $("btn-modal-cancel").onclick = closeReportModal;
  $("btn-modal-confirm").onclick = submitReport;

  renderClears();
  loadMeta(false);
})();
