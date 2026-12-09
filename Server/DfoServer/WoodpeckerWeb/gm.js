"use strict";
const el = id => document.getElementById(id);
const api = "/api/v1/anti-cheat/woodpecker-reports";
const states = { pending:"待复审", confirmed:"已核实 · 待发奖", rewarded:"已发奖", dismissed:"已驳回" };
let offset = 0, seq = 0;
function message(s) { el("feedback").textContent = s; }
function signedIn(ok) { el("login").hidden = ok; el("queue").hidden = !ok; el("logout").hidden = !ok; }
async function request(url, body) {
  const options = { credentials:"same-origin", headers:{ "X-Woodpecker-Request":"1" } };
  if (body) Object.assign(options,{method:"POST",body:JSON.stringify(body),headers:{...options.headers,"Content-Type":"application/json"}});
  const res = await fetch(url,options);
  if (res.status === 401) signedIn(false);
  const json = await res.json();
  if (!res.ok) throw new Error(json.message || "请求失败");
  return json.data;
}
function node(tag, text) {
  const n = document.createElement(tag);
  if (text != null) n.textContent = text;
  return n;
}
function row(r) {
  const article = node("article"), dl = node("dl");
  article.append(node("h2","#"+r.idExact+" · "+r.reporterCharacterName+" 举报 "+r.suspectCharacterName),dl);
  const fields = {
    "举报时间":r.createdAt, "举报人":r.reporterAccountName+" / "+r.reporterCharacterId,
    "被举报人":r.suspectAccountId+" / "+r.suspectCharacterId,
    "角色资料":r.suspectProfession+" · Lv."+r.suspectLevel+" · 名望 "+(r.suspectFame ?? "—"),
    "通关":r.dungeonName+" #"+r.dungeonId+" · 难度 "+r.difficulty+" · "+r.durationMs+" ms · 当日 "+r.dailyClearCount+" 次",
    "时间 / 疲劳":r.startedAt+" 至 "+r.finishedAt+" · "+(r.fatigueSpent ?? "—"),
    "通关指纹":r.completionHash, "举报说明":r.reason || "—", "已扣金币":r.goldFee.toLocaleString(),
    "复审":states[r.status]+" · "+(r.reviewedBy || "—")+" · "+(r.reviewedAt || "—"), "备注":r.reviewNote || "—"
  };
  for (const [label,value] of Object.entries(fields)) dl.append(node("dt",label),node("dd",value));
  const form=node("form"), select=node("select"), note=node("textarea"), submit=node("button","保存复审");
  for(const [value,label] of Object.entries(states)) select.add(new Option(label,value,false,r.status===value));
  select.setAttribute("aria-label","复审状态");
  note.setAttribute("aria-label","复审备注"); note.placeholder="复审备注"; note.value=r.reviewNote || "";
  form.append(select,note,submit); article.append(form);
  form.onsubmit=async e=>{
    e.preventDefault();
    if(select.value==="rewarded" && !window.confirm("确认已经向举报人发放奖励？")) return;
    submit.disabled=true;
    try { await request(api+"/"+encodeURIComponent(r.idExact)+"/review",{status:select.value,reviewNote:note.value}); await load(); }
    catch(error) { message(error.message); } finally { submit.disabled=false; }
  };
  return article;
}
async function load() {
  const current=++seq, status=el("status").value, search=el("search").value.trim();
  try {
    const page=await request(api+"?"+new URLSearchParams({status,search,offset,limit:25}));
    if (current!==seq) return;
    if(offset>0 && offset>=page.total) { offset=Math.max(0,Math.floor((page.total-1)/25)*25); return load(); }
    signedIn(true); message(""); el("rows").replaceChildren(...page.reports.map(row));
    el("totals").textContent=Object.entries(states).map(([key,label])=>label+" "+page.counts[key]).join("　");
    el("page").textContent=page.total ? (offset+1)+"–"+(offset+page.reports.length)+" / "+page.total : "没有符合条件的举报";
    el("next").disabled=!page.hasMore; el("prev").disabled=!offset;
  } catch (e) { if(current===seq) message(e.message); }
}
el("login").onsubmit=async e=>{ e.preventDefault(); const key=el("key").value; el("key").value="";
  try { await request("/api/woodpecker/gm/session",{key}); await load(); } catch (e) { message(e.message); } };
el("filter").onsubmit=e=>{ e.preventDefault(); offset=0; load(); };
el("prev").onclick=()=>{offset=Math.max(0,offset-25);load();};
el("next").onclick=()=>{offset+=25;load();};
el("logout").onclick=async()=>{try {await request("/api/woodpecker/gm/logout",{});seq++;signedIn(false);el("rows").replaceChildren();message("");}
catch(e){message(e.message);}};
load();
