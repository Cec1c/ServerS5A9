"use strict";
const get = id => document.getElementById(id);
const groups = [["通关",[5,1]],["装备",[2,3,4]],["消耗",[0,6,7]],["史诗来源",[13,14,15,16]],["金币明细",[8,9,10,11,12]]];
const metrics = ["疲劳","深渊通关","史诗","粉装","传说","适级通关","无色","金币养成","强化","增幅","锻造","修理","附魔","史诗之路","魔界裂缝","时空裂缝","其他地下城"];
let snapshot, sequence = 0;
function node(tag, text) {
    const element = document.createElement(tag);
    element.textContent = text;
    return element;
}
["今日","本周","累计"].forEach((label,i)=>get("period").add(new Option(label,i)));
groups.forEach(([label],i)=>get("group").add(new Option(label,i)));
function draw() {
    for (const id of ["totals","rows","head","identity"]) get(id).replaceChildren();
    if (!snapshot) return;
    const p = snapshot.periods[Number(get("period").value)];
    const fields = groups[Number(get("group").value)][1];
    get("identity").textContent = snapshot.adventure + " · " + snapshot.name;
    get("status").textContent = (p.from ? p.from+" 至 "+p.through+" · " : "")+"更新于 "+snapshot.updatedAt;
    const header = node("tr","");
    header.append(node("th","角色"));
    for (const i of fields) {
        const card = node("div","");
        card.append(node("dt",metrics[i]),node("dd",p.totals[i]));
        get("totals").append(card);
        header.append(node("th",metrics[i]));
    }
    get("head").append(header);
    for (const role of p.roles) {
        if (!get("all").checked && fields.every(i=>role.values[i]==="0")) continue;
        const row = node("tr","");
        row.append(node("td",(role.id===snapshot.characterId?"[当前] ":"")+role.name));
        fields.forEach(i=>row.append(node("td",role.values[i])));
        get("rows").append(row);
    }
}
async function refresh() {
    const ticket=++sequence;
    snapshot=undefined; draw();
    get("status").textContent="正在读取……";
    try {
        const response=await fetch("/local/player-stats",{cache:"no-store",credentials:"same-origin"});
        if (!response.ok) throw new Error(({401:"请通过已认证的游戏会话打开。",403:"当前来源无权访问。",409:"角色已切换，请刷新。",429:"统计查询繁忙，请稍后刷新。"})[response.status] || "暂时无法读取统计。");
        const data=await response.json();
        if(ticket===sequence){snapshot=data;draw();}
    } catch(error) { if(ticket===sequence) get("status").textContent=error.message; }
}
for (const id of ["period","group","all"]) get(id).addEventListener("change",draw);
get("refresh").addEventListener("click",refresh);
window.addEventListener("pagehide",()=>{sequence++;snapshot=undefined;draw();});
refresh();
