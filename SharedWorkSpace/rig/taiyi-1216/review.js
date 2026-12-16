import {get,save,fileURL,el,link,byId as $} from '/ui/data.js';
const load = async path => (await fetch(path,{cache:'no-store'})).json();
const baseline=await load('baseline.json');
const concepts=await load('concepts.json'), films=await load('films.json');
const current=await load('v61.json');
const archived=r=>!current.includes(r);
const rows=[...current,...concepts,...films], plan='skill-vfx-1216', buttons=new Map(), drafts=new Map();
const key = r=>r.id+'-'+r.version;
const actions={comment:'批注',revise:'退修',approve:'通过'};
let state,active,media,busy=false,ready=false,epoch=0;
function history(r,source=state){
  return (source?.doc.reviews||[]).filter(x=>x.item===r.id && x.conceptVersion===r.version).reverse();
}
function decision(r){
  if(archived(r))return r.version==='V8'?'已撤回':'存档';
  return history(r).find(x=>['通过','退修'].includes(x.decision))?.decision||'待审';
}
function refresh(){
  for(const r of rows){
    const b=buttons.get(key(r)),badge=b.querySelector('i');
    badge.textContent=badge.dataset.state=state?decision(r):'…';
    b.setAttribute('aria-current',String(r===active));
  }
  const count=current.filter(r=>decision(r)==='通过').length;
  $('progress').textContent=state?'V6.1 成品通过 '+count+' / '+current.length:'尚未同步';
  $('status').textContent=state?decision(active):'尚未同步';
  $('history').replaceChildren();
  for(const n of history(active)){
    const a=el('article');
    a.append(el('time',new Date(n.created).toLocaleString('zh-CN')+' · '+n.decision+
      (n.frame!=null?' · '+n.seconds.toFixed(2)+' 秒 / F'+n.frame:'')),el('div',n.text));
    $('history').append(a);
  }
  if(!$('history').childElementCount)$('history').append(el('p','暂无批注','sub'));
  for(const b of Object.keys(actions)) $(b).disabled=archived(active)||busy||!state||!ready;
  $('note').disabled=busy||archived(active);
}
function show(){
  if(active)drafts.set(key(active),$('note').value);
  const hash=location.hash.slice(1).toUpperCase();
  const r=active=rows.find(x=>key(x)===hash)||rows.find(x=>x.id===hash)||rows[0];
  media?.pause?.();ready=false;
  $('note').value=drafts.get(key(r))||'';$('msg').textContent='';
  if(archived(r))archive.open=true;
  $('next').textContent=archived(r)?'回到 V6.1 →':'切换招式 →';
  $('index').textContent=(archived(r)?'存档　':'')+r.id+'　/　'+r.key+'　·　'+r.version;
  $('title').textContent=r.title;$('label').textContent=r.id+'　'+r.title;
  $('cap').textContent=r.axis;$('look').textContent=r.lead;$('limit').textContent=r.limit;
  $('clips').replaceChildren();$('workshop').hidden=!r.rig;
  $('hint').textContent=archived(r)?'历史材料只读。当前只审从正式 V6 加大幅度的双招。':r.rig?'本条只审当前候选。输入批注时会暂停并记录原片帧号。':'本项通过后可以制作动画，成品单独审核。';
  const ref=$('reference');ref.replaceChildren();
  if(!r.rig){
    const current=baseline[r.id];
    const title=r.id==='TY06'?'正式版出射帧　·　画面右上盘沿上方的金环是机关弹，胸前朱砂核是可打断弱点。':
      r.id==='TY11'?'正式版　·　双膝维持与 20 秒超时起身的过渡帧':'正式版　·　Unity 控制器采样，点击放大';
    ref.append(el('p',title));
    for(const file of current){
      const a=link('',fileURL(file)),img=el('img');
      a.target='_blank';a.rel='noopener';img.src=a.href;img.alt=file.split('/').pop();
      a.append(img);ref.append(a);
    }
  }
  const m=media=el(r.rig?'video':'img');
  m.addEventListener(r.rig?'loadeddata':'load',()=>{if(m===media){ready=true;refresh()}});
  m.onerror=()=>{if(m===media){ready=false;$('msg').textContent='材料加载失败，暂不可审批。';refresh()}};
  const src=fileURL(r.file);$('full').href=src;$('full').textContent=r.rig?'原速原片 ↗':'看整张原图 ↗';
  $('zoom').removeAttribute('href');$('zoom').style.cursor=r.rig?'auto':'zoom-in';
  if(r.rig){
    $('workshop').href=r.rig;m.controls=true;m.playsInline=true;m.preload='auto';
    for(const [label,speed] of [['原速',1],['半速',.5],['四分之一速',.25]]){
      const b=el('button',label);b.onclick=()=>{m.playbackRate=speed;m.play()};$('clips').append(b);
    }
    for(const [text,dir] of [['前一帧',-1],['后一帧',1]]){
      const step=el('button',text);
      step.onclick=()=>{m.pause();m.currentTime=(Math.max(0,Math.min(r.frames-1,Math.floor(m.currentTime*30+.00001)+dir))+.1)/30};
      $('clips').append(step);
    }
    const event=el('button','定位出手');event.onclick=()=>{m.pause();m.currentTime=(r.frame+.1)/30};
    if(r.windup){
      const seek=(text,frame)=>{
        const btn=el('button',text);
        btn.onclick=()=>{m.pause();m.currentTime=(frame+.1)/30};
        $('clips').append(btn);
      };
      seek('看蓄势',r.peak);
      seek('看收势',r.finish);
      $('clips').append(link('蓄势对照 ↗',fileURL(r.windup)),link('收势对照 ↗',fileURL(r.follow)));
    }
    $('clips').append(event,link('半速片 ↗',fileURL(r.slow)),link('关键帧 ↗',fileURL(r.still)),link(r.source+' 已批概念 ↗','/rig/combat-1216/#'+r.source));
  }else{m.alt=r.title+'概念分镜';$('zoom').href=src}

  $('frame').replaceChildren(m);m.src=src;
  refresh();buttons.get(key(r)).scrollIntoView({block:'nearest',inline:'nearest'});
}
async function sync(){
  const id=++epoch;
  try{const latest=await get('plans',plan);if(id===epoch)state=latest}
  catch{if(id===epoch){state=null;$('msg').textContent='批注读取失败，请刷新。'}}
  refresh();
}
async function submit(decision){
  if(archived(active)||!ready||busy||!state)return;
  const r=active, value=$('note').value.trim();
  if(!value&&decision!=='通过'){$('msg').textContent='请填写具体意见。';return}
  media.pause?.();
  const note={id:crypto.randomUUID(),item:r.id,title:r.title,art:r.file,part:'full',created:Date.now(),
    conceptVersion:r.version,decision,text:value||(r.rig?'通过本版成品。':'同意按此图制作本项。')};
  if(r.rig){
    note.seconds=media.currentTime;note.frame=Math.min(r.frames-1,Math.floor(note.seconds*30+.00001));
  }
  const prior=JSON.stringify(history(r));busy=true;epoch++;refresh();
  try{
    const latest=await get('plans',plan);
    if(JSON.stringify(history(r,latest))!==prior)throw Error('本项意见已变化，请复核后重试。');
    (latest.doc.reviews??=[]).push(note);
    await save('plans',latest.doc,latest.revision);
    state=await get('plans',plan);
    if(!history(r).some(n=>n.id===note.id))throw Error('回读未找到批注。');
    drafts.delete(key(r));if(active===r){$('note').value='';$('msg').textContent='已记录 '+key(r)+' · '+decision}
  }catch(e){
    await sync();if(active===r)$('msg').textContent='保存未确认，请核对历史。'+e.message;
  }finally{busy=false;refresh()}
}
const archive=el('details');
archive.append(el('summary','历史分镜与旧版'));
$('nav').append(el('b','V6.1 · 正式 V6 加大幅度'));
for(const r of rows){
  const parent=archived(r)?archive:$('nav');
  if(r===films[0])parent.append(el('b','旧版双招'));
  const b=el('button');b.append(el('span',r.id),document.createTextNode(r.title),el('i'));
  buttons.set(key(r),b);b.onclick=()=>{location.hash=r.rig?key(r):r.id};parent.append(b);
}
$('nav').append(archive);
$('next').onclick=()=>{const r=current[(current.indexOf(active)+1)%current.length];location.hash=key(r)};
$('note').onfocus=()=>media.pause?.();
for(const [id,value] of Object.entries(actions))$(id).onclick=()=>submit(value);
addEventListener('hashchange',show);addEventListener('focus',()=>{if(!busy)sync()});
show();await sync();

