import { get, list, save, el, fileURL } from '/ui/data.js';
const $ = id => document.getElementById(id);
const recordId = 'skill-vfx-1216';
const effects = new Map();
const isVfx = id => !id.startsWith('A');
const concept = id => effects.get(id)?.doc.versions.find(v => /^c\d+$/i.test(v.id));
const items = await (await fetch('./items.json', {cache:'no-cache'})).json();
const motion = await (await fetch('./motion.json', {cache:'no-cache'})).json();
const versionOf = id => motion[id]?.version || 'C01';
for (const row of items) {
  const rev = motion[row[0]];
  if (!rev) continue;
  row[1] = rev.title ?? row[1];
  row[2] = rev.art ?? row[2];
  row[5] = rev.look ?? row[5];
}
const extras = el('div');
extras.id = 'related';
$('limit').after(extras);
const rect = {full:'0 0 1536 1024',top:'0 0 1536 508',bottom:'0 516 1536 508',
  tl:'0 0 764 508',tr:'772 0 764 508',slam:'0 0 1536 698',wave:'0 703 1536 321'};
const groups = {H:'玩家 · 命中与消散', V:'玩家 · 术式', B:'太仪 · 特效', E:'残机 · 特效', A:'怪物 · 动画'};
const drafts = new Map(), buttons = new Map();
let active, data, busy = false;
const actions = ['comment','revise','approve'];
function notes(id) {
  if (isVfx(id)) return [...(concept(id)?.notes || [])].reverse();
  return (data?.doc.reviews || []).filter(r => r.item === id && r.conceptVersion === versionOf(id)).reverse();
}
function decision(id) {
  return notes(id).find(n => ['通过','退修'].includes(n.decision))?.decision || '待审';
}
function refresh() {
  let passed=0;
  for (const [id, button] of buttons) {
    const state = data ? decision(id) : '…';
    const badge = button.querySelector('i');
    badge.dataset.state = badge.textContent = state;
    if (state === '通过') passed++;
    button.setAttribute('aria-current',String(id===active[0]));
  }
  $('progress').textContent = data ? '已通过 '+passed+' / '+items.length : '等待同步';
  $('status').textContent = data ? decision(active[0]) : '未同步';
  $('history').replaceChildren();
  const id = active[0];
  const rows=notes(id);
  if (!isVfx(id)) {
    for (const old of [...(data?.doc.reviews || [])].reverse()) {
      if (old.item === id && old.conceptVersion !== versionOf(id))
        rows.push({...old,decision:old.conceptVersion+' 原稿 · '+old.decision});
    }
  }
  for (const ver of effects.get(id)?.doc.versions || []) {
    if (ver !== concept(id) && /^c\d+$/i.test(ver.id))
      rows.push(...(ver.notes || []).map(n => ({...n, decision:ver.id.toUpperCase()+' 原稿 · '+n.decision})));
  }
  if (!rows.length) $('history').append(el('p',data?'暂无记录':'读取中','sub'));
  for (const n of rows) {
    const row=el('article');
    row.append(el('time',new Date(n.created).toLocaleString('zh-CN')+' · '+n.decision),el('div',n.text));
    $('history').append(row);
  }
  for (const key of actions) $(key).disabled = !data || busy || (isVfx(id) && !concept(id)?.images[0]);
  $('note').disabled=busy;
}
function show() {
  if (active) drafts.set(active[0],$('note').value);
  active=items.find(row=>row[0]===location.hash.slice(1).toUpperCase()) || items[0];
  const [id,title,art,originalPart,cap,look,limit]=active;
  const ver=concept(id), sheet=ver?.images[0], version=ver?.id.toUpperCase() || versionOf(id);
  extras.replaceChildren();
  for (const [label,url] of motion[id]?.links || []) {
    const link=el('a',label+' ↗');
    link.href=url; link.target='_blank'; link.rel='noopener';
    extras.append(link);
  }
  const part=sheet?.part || ver?.part || originalPart;
  $('workshop').hidden=!isVfx(id);
  $('workshop').href='/vfx/?id=combat-'+id.toLowerCase();
  $('index').textContent = groups[id[0]]+'　/　'+id+'　·　'+version;
  $('title').textContent = title;
  $('label').textContent = id+'　'+title;
  $('cap').textContent = sheet?.caption || cap;
  $('look').textContent = ver?.look || look;
  $('limit').textContent = ver?.limit || limit;
  $('note').value=drafts.get(id) || '';
  $('msg').textContent='';
  const url=sheet ? fileURL(sheet.file) : '/assets/combat-1216/concept-'+art+'.png';
  $('zoom').href=$('full').href=url;
  const ns='http://www.w3.org/2000/svg';
  const fig=document.createElementNS(ns,'svg'), image=document.createElementNS(ns,'image');
  fig.setAttribute('viewBox',rect[part]);
  fig.setAttribute('role','img');
  fig.setAttribute('aria-label',title+'渲染概念图');
  image.setAttribute('width',1536);
  image.setAttribute('height',1024);
  image.setAttribute('href',url);
  image.addEventListener('error',()=>{if (active[0]===id) $('msg').textContent='图像载入失败，请刷新后再审。'});
  fig.append(image);
  $('frame').replaceChildren(fig);
  refresh();
  buttons.get(id).scrollIntoView({block:'nearest',inline:'nearest'});
}
async function submit(value) {
  const [item,title,art,part]=active, text=$('note').value.trim();
  if (busy || !data) return;
  if (!text && value!=='通过') { $('msg').textContent='请写下具体意见。'; $('note').focus(); return; }
  const ver=concept(item);
  const row={id:crypto.randomUUID(),created:Date.now(),item,conceptVersion:ver?.id.toUpperCase()||versionOf(item),
    art:ver?.images[0]?.file || art,part:ver?.part || part,title,decision:value,text:text||'同意按此图制作本项。'};
  busy=true; refresh();
  $('msg').textContent='保存中…';
  try {
    if (isVfx(item)) {
      const entry=effects.get(item);
      const next=structuredClone(entry.doc);
      const version=next.versions.find(v=>v.id===ver.id);
      version.notes.push(row);
      if (value!=='批注' && !version.conceptOnly) version.finalized=value==='通过';
      await save('vfx',next,entry.revision);
      effects.set(item,await get('vfx',next.id));
    } else {
      const next=structuredClone(data.doc);
      (next.reviews ??= []).push(row);
      await save('plans', next, data.revision);
      data=await get('plans',recordId);
    }
    if (!notes(item).some(n=>n.id===row.id)) throw Error('未找到回读记录');
    drafts.delete(item);
    if (active[0]===item) { $('note').value=''; $('msg').textContent='已记录 '+item+' · '+value; }
  } catch (err) {
    if(err.status===412 || err.status===409) {
      await sync();
      $('msg').textContent='记录刚有更新，请复核后再保存。';
    } else $('msg').textContent='保存未确认，请刷新核对。'+err.message;
  } finally {busy=false;refresh();}
}
let last='';
for (const [id,title] of items) {
  if (last!==id[0]) { last=id[0]; $('nav').append(el('b',groups[last])); }
  const b=el('button');
  b.append(el('span',id),document.createTextNode(title),el('i'));
  b.onclick=()=>{location.hash=id;};
  buttons.set(id,b);$('nav').append(b);
}
$('next').onclick=()=>{location.hash=items[(items.indexOf(active)+1)%items.length][0];};
actions.forEach((key,i)=>$(key).onclick=()=>submit(['批注','退修','通过'][i]));
addEventListener('hashchange',show);
async function sync() {
  try {
    const [plans,library] = await Promise.all([get('plans',recordId),list('vfx')]);
    effects.clear();
    for (const entry of library.entries)
      if (entry.doc.collection==='combat-1216') effects.set(entry.doc.item,entry);
    data=plans;
    show();
  } catch {
    data=null;
    show();
    $('msg').textContent='工作台记录不可用，当前仅能看图。';
  }
}
await sync();
addEventListener('focus',()=>{if(!busy)sync();});
