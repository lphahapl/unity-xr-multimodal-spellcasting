import * as T from 'three';
import { OrbitControls } from 'three/addons/controls/OrbitControls.js';
import { fileURL, get, list, save, storeFile } from '../ui/data.js';
import { modelFile, parseModel, readFiles, saveFiles } from '../ui/models.js';

const CAT_LABELS = {
  fire: '火系术式',
  thunder: '雷系术式',
  ward: '护盾符阵',
  boss: '太仪首领',
  other: '其他',
};

const PART_RECTS = {
  full: '0 0 1536 1024',
  top: '0 0 1536 508',
  bottom: '0 516 1536 508',
  tl: '0 0 764 508',
  tr: '772 0 764 508',
  slam: '0 0 1536 698',
  wave: '0 703 1536 321',
};

const $ = (id) => document.getElementById(id);
const stage = $('stage');
const canvas = $('view');
const video = $('videoPlayer');

const renderer = new T.WebGLRenderer({ canvas, antialias: true, alpha: false });
renderer.setPixelRatio(Math.min(devicePixelRatio, 2));
renderer.outputColorSpace = T.SRGBColorSpace;
renderer.setClearColor(0x0b1014);

const scene = new T.Scene();
const camera = new T.PerspectiveCamera(40, 1, 0.01, 100);
const hemi = new T.HemisphereLight(0xfff2df, 0x5d7078, 0.9);
const dir = new T.DirectionalLight(0xffe2b6, 1.4);
dir.position.set(3, 5, 4);
scene.add(hemi, dir);

const grid = new T.GridHelper(10, 40, 0x45565e, 0x243036);
scene.add(grid);

const controls = new OrbitControls(camera, canvas);
controls.enableDamping = true;
controls.minDistance = 0.3;
controls.maxDistance = 14;

function resetCamera() {
  controls.target.set(0, 0.9, 0);
  camera.position.set(1.8, 1.8, 2.8);
  controls.update();
}
resetCamera();

function resize() {
  if ($('stage').hidden || canvas.hidden) return;
  const w = Math.max(1, stage.clientWidth);
  const h = Math.max(1, stage.clientHeight);
  renderer.setSize(w, h, false);
  camera.aspect = w / h;
  camera.updateProjectionMatrix();
}
new ResizeObserver(resize).observe(stage);

let entries = []; // [{ doc, revision }]
let activeCat = 'all';
let activeEntry = null;
let activeVer = null;
let stageMode = 'live'; // 'live' | 'final'
let activeImageIndex = 0;

let mediaKind = 'none'; // 'none' | 'video' | 'model'
let activeModel = null; // { root, mixer, duration, dispose }
let refHolder = null;
let refDispose = null;
let time = 0;
let duration = 0;
let playing = false;
let last = performance.now();
let loadSeq = 0;

function setStatus(t) {
  $('viewstatus').textContent = t;
}

function disposeModel() {
  if (activeModel) {
    activeModel.root.removeFromParent();
    activeModel.dispose();
    activeModel = null;
  }
}

function clearMediaView() {
  disposeModel();
  video.pause();
  video.removeAttribute('src');
  video.load();
  mediaKind = 'none';
  duration = 0;
  time = 0;
  playing = false;
  canvas.hidden = true;
  $('stage3dBar').hidden = true;
  $('videoWrap').hidden = true;
  $('liveEmpty').hidden = false;
  syncPlaybackUI();
}

function decisionOfVersion(ver) {
  if (ver?.timingTest) return '时序测试';
  const notes = (ver?.notes || []).slice().reverse();
  const choice = notes.find((n) => n.decision === '通过' || n.decision === '退修')?.decision;
  if (choice || ver?.conceptOnly) return choice || '待审';
  return ver?.finalized ? '通过' : '待审';
}

function decisionOfDoc(doc) {
  return decisionOfVersion(doc?.versions?.[0]);
}

function syncPlaybackUI() {
  const hasMedia = mediaKind !== 'none';
  $('vfxPlay').disabled = !hasMedia;
  $('vfxReset').disabled = !hasMedia;
  $('vfxTime').disabled = !hasMedia;
  $('vfxPlay').textContent = playing ? '暂停' : '播放';
  $('vfxTime').max = Math.max(0.01, duration);
  $('vfxTime').value = Math.min(duration || 0, time);
  $('vfxTimecode').textContent = time.toFixed(2) + ' / ' + duration.toFixed(2) + ' 秒';
}

function apply3dTransform() {
  if (!activeModel) return;
  const s = Math.max(0.05, Math.min(20, Number($('vfxScale').value) || 1));
  const ox = Number($('vfxOffX').value) || 0;
  const oy = Number($('vfxOffY').value) || 0;
  const oz = Number($('vfxOffZ').value) || 0;
  activeModel.root.position.set(ox, oy, oz);
  activeModel.root.scale.setScalar(s);
}

const reviewCard = $('vfxNoteText').closest('.notes-card');
const drafts = new Map();
let draftKey = '';
function setStageMode(mode) {
  stageMode = mode;
  const isFinal = mode === 'final';
  $('modeLive').classList.toggle('on', !isFinal);
  $('modeFinal').classList.toggle('on', isFinal);
  $('stage').hidden = isFinal;
  $('liveInspector').hidden = isFinal;
  $('galleryStage').hidden = !isFinal;
  $('finalInspector').hidden = !isFinal;
  const liveReview = !isFinal && activeVer?.unityReview;
  (liveReview ? $('liveInspector') : $('finalInspector')).append(reviewCard);
  $('liveInspector').classList.toggle('review-film', Boolean(liveReview));
  reviewCard.querySelector('h2').textContent = activeVer?.unityReview ? '本版实录审批' : '审批与记录';
  if (isFinal) {
    video.pause();
    renderFinalGallery();
  } else {
    if (liveReview) renderFinalGallery();
    resize();
  }
}

function renderCatalog() {
  const term = $('search').value.trim().toLowerCase();
  const filtered = entries.filter(({ doc }) => {
    const cat = doc.category || 'other';
    return (activeCat === 'all' || cat === activeCat) && (!term || doc.name.toLowerCase().includes(term));
  });
  $('vfxCount').textContent = filtered.length;
  const listEl = $('vfxList');
  listEl.replaceChildren();
  if (!filtered.length) {
    const empty = document.createElement('p');
    empty.className = 'hint';
    empty.style.padding = '8px 4px';
    empty.textContent = entries.length ? '当前分类下没有匹配的特效。' : '特效库为空，点击右上角「＋ 新建特效」开始入库。';
    listEl.append(empty);
    return;
  }
  for (const entry of filtered) {
    const { doc } = entry;
    const btn = document.createElement('button');
    btn.type = 'button';
    btn.className = 'vfxitem' + (activeEntry?.doc.id === doc.id ? ' chosen' : '');
    const nameSpan = document.createElement('span');
    nameSpan.textContent = doc.name;
    const tags = document.createElement('span');
    tags.className = 'vfxitem-tags';
    const dec = decisionOfDoc(doc);
    if (dec === '通过' || dec === '退修') {
      const f = document.createElement('span');
      f.className = 'final-dot' + (dec === '退修' ? ' revise' : '');
      f.textContent = doc.versions[0].conceptOnly ? '概念' + dec : dec;
      tags.append(f);
    }
    const verSpan = document.createElement('small');
    verSpan.textContent = (doc.versions?.length || 0) + ' 版';
    tags.append(verSpan);
    btn.append(nameSpan, tags);
    btn.onclick = () => selectEntry(doc.id);
    listEl.append(btn);
  }
}

function updateButtonsEnabled() {
  const hasVer = Boolean(activeEntry && activeVer);
  const test = Boolean(activeVer?.timingTest);
  $('liveInspector').classList.toggle('timing-only',test);
  const hasTiming = activeVer?.conceptOnly && !activeVer.media && activeEntry.doc.versions.some(v => v.timingTest);
  $('modeLive').textContent = activeVer?.unityReview ? 'Unity 实录' : test || hasTiming ? '白盒时序' : '实时预览';
  $('modeFinal').disabled = test && !activeEntry.doc.versions.some(v => v.conceptOnly);
  $('modeFinal').textContent = activeVer?.unityReview ? '逐帧对照' : test ? '返回概念图' : activeVer?.conceptOnly ? '概念审批' : '定稿审批';
  $('vfxVariant').disabled = !hasVer;
  $('newVersionBtn').disabled = !activeEntry;
  $('uploadMediaBtn').disabled = !hasVer || test;
  $('uploadMediaCenter').disabled = !hasVer || test;
  $('nextVfxItem').disabled = entries.length < 2;
  $('toggleFinalized').disabled = !hasVer || test || Boolean(activeVer?.conceptOnly || activeVer?.unityReview);
  $('uploadFinalImages').disabled = !hasVer;
  $('vfxNoteText').disabled = !hasVer;
  $('vfxCommentBtn').disabled = !hasVer;
  $('vfxReviseBtn').disabled = !hasVer;
  $('vfxApproveBtn').disabled = !hasVer || test;
}

async function loadVersionMedia(ver) {
  const seq = ++loadSeq;
  clearMediaView();
  if (!ver?.media) {
    $('liveEmptyTitle').textContent = activeEntry
      ? `${activeEntry.doc.name} · ${ver.label} 尚未导入预览素材`
      : '尚未创建正式特效记录';
    setStatus(activeEntry ? '等待导入 MP4 / WebM 视频或 3D 网格' : '特效库为空');
    return;
  }
  if (ver.media.kind === 'video') {
    mediaKind = 'video';
    $('liveEmpty').hidden = true;
    $('videoWrap').hidden = false;
    video.src = fileURL(ver.media.file);
    video.loop = $('vfxLoop').checked;
    video.playbackRate = Number($('vfxSpeed').value) || 1;
    video.onloadedmetadata = () => {
      if (seq !== loadSeq) return;
      duration = Number.isFinite(video.duration) ? video.duration : 0;
      time = 0;
      playing = true;
      video.play().catch(() => {
        playing = false;
        syncPlaybackUI();
      });
      syncPlaybackUI();
      setStatus('视频预览 · ' + ver.media.file.split('/').pop());
    };
    return;
  }
  // 3D model
  setStatus('正在载入 3D 特效模型…');
  try {
    const files = await readFiles(ver.media.files);
    const parsed = await parseModel(files, ver.media.filename);
    if (seq !== loadSeq) {
      parsed.dispose();
      return;
    }
    const wrapper = new T.Group();
    wrapper.add(parsed.root);
    let mixer = null;
    let clipDur = 2.0;
    if (parsed.clips.length) {
      mixer = new T.AnimationMixer(parsed.root);
      mixer.clipAction(parsed.clips[0]).play();
      clipDur = Math.max(0.2, parsed.clips[0].duration);
    }
    activeModel = {
      root: wrapper,
      mixer,
      duration: clipDur,
      dispose() {
        if (mixer) mixer.stopAllAction();
        parsed.dispose();
      },
    };
    mediaKind = 'model';
    duration = clipDur;
    time = 0;
    playing = true;
    last = performance.now();
    scene.add(wrapper);
    apply3dTransform();
    $('liveEmpty').hidden = true;
    canvas.hidden = false;
    $('stage3dBar').hidden = false;
    resize();
    syncPlaybackUI();
    setStatus('3D 特效 · ' + ver.media.filename);
  } catch (err) {
    if (seq === loadSeq) setStatus('3D 特效载入失败 · ' + err.message);
  }
}

function renderFinalGallery() {
  if (!activeEntry || !activeVer) {
    $('finalChosenName').textContent = '未选择特效';
    $('finalCatBadge').textContent = '—';
    $('finalVfxDesc').textContent = '请先点击顶部「＋ 新建特效」建立正式条目。';
    $('finalBadge').textContent = '待审';
    $('finalDecisionBadge').textContent = '待审';
    $('finalProgress').textContent = `已通过 0 / ${entries.length}`;
    $('gallerySummary').textContent = '共 0 张定稿参考图';
    $('galleryEmpty').hidden = false;
    $('galleryHeroLink').hidden = true;
    $('galleryHeroImg').hidden = false;
    $('galleryHeroCrop').hidden = true;
    $('galleryBrief').hidden = true;
    $('galleryFullLink').hidden = true;
    $('deleteFinalImage').hidden = true;
    $('galleryThumbs').replaceChildren();
    $('vfxNoteHistory').replaceChildren();
    return;
  }

  const doc = activeEntry.doc;
  const ver = activeVer;
  const images = ver.images || [];
  const isFinal = Boolean(ver.finalized);
  const dec = decisionOfVersion(ver);

  $('finalChosenName').textContent = doc.name + ' · ' + ver.label;
  $('finalCatBadge').textContent = CAT_LABELS[doc.category] || '特效';
  $('finalVfxDesc').textContent = ver.desc || ver.look || '无附加说明';

  const lookText = ver.look || ver.desc || '';
  const limitText = ver.limit || '';
  $('galleryLook').textContent = lookText;
  $('galleryLimit').textContent = limitText;
  $('galleryLimit').hidden = !limitText;
  $('galleryBrief').hidden = !lookText && !limitText;

  $('finalBadge').textContent = ver.unityReview ? '实录' + dec : ver.conceptOnly ? '概念' + dec : isFinal ? '已定稿期' : dec;
  reviewCard.querySelector('h2').textContent = ver.unityReview ? '本版实录审批 · ' + dec : '审批与记录';
  $('finalBadge').classList.toggle('final', isFinal || dec === '通过');
  $('finalBadge').classList.toggle('revise', dec === '退修');

  $('finalDecisionBadge').textContent = dec;
  $('finalDecisionBadge').classList.toggle('final', dec === '通过');
  $('finalDecisionBadge').classList.toggle('revise', dec === '退修');

  const passed = entries.filter((e) => decisionOfDoc(e.doc) === '通过').length;
  $('finalProgress').textContent = `已通过 ${passed} / ${entries.length}`;
  $('toggleFinalized').textContent = ver.conceptOnly ? '仅审概念' : isFinal ? '退回预览中' : '设为定稿期';
  $('gallerySummary').textContent = ver.conceptOnly ? `共 ${images.length} 张概念图 · 通过后再制作` : `共 ${images.length} 张定稿参考图`;
  $('uploadFinalImages').textContent = ver.conceptOnly ? '＋ 上传概念图' : '＋ 上传定稿图（可多张）';
  if (ver.unityReview) {
    $('gallerySummary').textContent = 'Unity 实拍关键帧与概念参考 · 仅审批当前实录';
    $('toggleFinalized').textContent = '实录' + dec;
  }

  const hasImgs = images.length > 0;
  $('galleryEmpty').hidden = hasImgs;
  $('galleryHeroLink').hidden = !hasImgs;
  $('galleryFullLink').hidden = !hasImgs;
  $('deleteFinalImage').hidden = !hasImgs;

  if (hasImgs) {
    activeImageIndex = Math.max(0, Math.min(images.length - 1, activeImageIndex));
    const currentImg = images[activeImageIndex];
    const url = fileURL(currentImg.file);
    $('galleryHeroLink').href = url;
    $('galleryFullLink').href = url;
    const part = currentImg.part || (activeImageIndex === 0 ? ver.part : '');
    if (part && part !== 'full' && PART_RECTS[part]) {
      const [vx, vy, vw, vh] = PART_RECTS[part].split(' ');
      const ns = 'http://www.w3.org/2000/svg';
      const svg = document.createElementNS(ns, 'svg');
      svg.setAttribute('viewBox', PART_RECTS[part]);
      svg.setAttribute('role', 'img');
      svg.setAttribute('aria-label', doc.name + ' 审稿图');
      const defs = document.createElementNS(ns, 'defs');
      const cp = document.createElementNS(ns, 'clipPath');
      cp.setAttribute('id', 'vfxPartClip');
      const rect = document.createElementNS(ns, 'rect');
      rect.setAttribute('x', vx);
      rect.setAttribute('y', vy);
      rect.setAttribute('width', vw);
      rect.setAttribute('height', vh);
      cp.append(rect);
      defs.append(cp);
      const image = document.createElementNS(ns, 'image');
      image.setAttribute('width', '1536');
      image.setAttribute('height', '1024');
      image.setAttribute('clip-path', 'url(#vfxPartClip)');
      image.setAttribute('href', url);
      svg.append(defs, image);
      $('galleryHeroCrop').replaceChildren(svg);
      $('galleryHeroCrop').hidden = false;
      $('galleryHeroImg').hidden = true;
    } else {
      $('galleryHeroImg').src = url;
      $('galleryHeroImg').hidden = false;
      $('galleryHeroCrop').hidden = true;
      $('galleryHeroCrop').replaceChildren();
    }
    const metaText =
      (currentImg.caption || currentImg.file.split('/').pop()) +
      ' · ' +
      new Date(currentImg.created).toLocaleString('zh-CN', { hour12: false });
    $('activeImageMeta').textContent = metaText;
    $('activeImageCaption').textContent = metaText;
  } else {
    $('activeImageMeta').textContent = '尚未上传定稿图';
    $('activeImageCaption').textContent = '未选择图片';
  }

  const thumbs = $('galleryThumbs');
  thumbs.replaceChildren();
  images.forEach((img, idx) => {
    const btn = document.createElement('button');
    btn.type = 'button';
    btn.className = 'thumb-btn' + (idx === activeImageIndex ? ' on' : '');
    const im = document.createElement('img');
    im.src = fileURL(img.file);
    im.alt = img.caption || `定稿图 ${idx + 1}`;
    btn.append(im);
    btn.onclick = () => {
      activeImageIndex = idx;
      renderFinalGallery();
    };
    thumbs.append(btn);
  });

  const history = $('vfxNoteHistory');
  history.replaceChildren();
  const notes = (ver.notes || []).slice().reverse();
  if (!notes.length) {
    const empty = document.createElement('p');
    empty.className = 'hint';
    empty.textContent = '暂无记录，可点击上方按钮进行批注、退修或通过。';
    history.append(empty);
  } else {
    for (const note of notes) {
      const box = document.createElement('div');
      box.className = 'note-entry';
      const tm = document.createElement('time');
      tm.textContent =
        new Date(note.created).toLocaleString('zh-CN', { hour12: false }) +
        (note.decision ? ' · ' + note.decision : '') +
        (Number.isFinite(note.videoTime) ? ' · ' + note.videoTime.toFixed(2) + ' 秒 / 帧 ' + note.frame : '');
      const body = document.createElement('div');
      body.textContent = note.text;
      box.append(tm, body);
      history.append(box);
    }
  }
}

function selectVersion(verId) {
  if (!activeEntry) {
    activeVer = null;
    updateButtonsEnabled();
    clearMediaView();
    renderFinalGallery();
    return;
  }
  const versions = activeEntry.doc.versions || [];
  activeVer = versions.find((v) => v.id === verId) || versions[0] || null;
  if (draftKey) drafts.set(draftKey, $('vfxNoteText').value);
  draftKey = activeEntry.doc.id + '/' + (activeVer?.id || '');
  $('vfxNoteText').value = drafts.get(draftKey) || '';
  $('vfxNoteStatus').textContent = '';
  const url = new URL(location.href);
  if (activeVer && activeVer !== versions[0]) url.searchParams.set('version',activeVer.id);
  else url.searchParams.delete('version');
  history.replaceState(null,'',url);
  activeImageIndex = 0;
  $('vfxVariant').replaceChildren(...versions.map((v) => new Option(v.label, v.id)));
  if (activeVer) $('vfxVariant').value = activeVer.id;
  $('chosenName').textContent = activeEntry.doc.name + (activeVer ? ' · ' + activeVer.label : '');
  $('vfxDesc').textContent = activeVer?.desc || activeVer?.look || '暂无版本说明。';
  updateButtonsEnabled();
  if (activeVer?.unityReview && activeVer.media?.kind === 'video') {
    setStageMode('live');
  } else if (activeVer && !activeVer.media && ((activeVer.images?.length || 0) > 0 || activeVer.finalized)) {
    setStageMode('final');
  } else if (activeVer?.media && !(activeVer.images?.length > 0) && !activeVer.finalized) {
    setStageMode('live');
  }
  loadVersionMedia(activeVer);
  if (stageMode === 'final') renderFinalGallery();
}

function selectEntry(id, preferredVerId = '') {
  activeEntry = entries.find((e) => e.doc.id === id) || entries[0] || null;
  if (!activeEntry) {
    $('vfxTitle').textContent = '暂无特效';
    $('catBadge').textContent = '—';
    $('chosenName').textContent = '未选择特效';
    $('vfxDesc').textContent = '点击顶部「＋ 新建特效」建立正式条目。';
    $('vfxVariant').replaceChildren();
    renderCatalog();
    selectVersion('');
    return;
  }
  const doc = activeEntry.doc;
  $('vfxTitle').textContent = doc.name;
  $('catBadge').textContent = CAT_LABELS[doc.category] || '特效';
  const url = new URL(location.href);
  url.searchParams.set('id', doc.id);
  history.replaceState(null, '', url);
  renderCatalog();
  selectVersion(preferredVerId || doc.versions?.[0]?.id || '');
}

async function persistActive(mutateFn) {
  if (!activeEntry || !activeVer) return null;
  if (activeVer.timingTest) throw Error('白盒短片仅供核对时序，请切换至概念图版本。');
  const entry = activeEntry, version = activeVer;
  const latest = await get('vfx', entry.doc.id);
  if (entry !== activeEntry || version !== activeVer) throw Error('已切换审稿版本，请核对后再提交。');
  const doc = structuredClone(latest.doc);
  const ver = doc.versions.find((v) => v.id === activeVer.id);
  if (!ver) throw Error('版本已移除');
  mutateFn(doc, ver);
  const saved = await save('vfx', doc, latest.revision);
  const idx = entries.findIndex((e) => e.doc.id === saved.doc.id);
  if (idx >= 0) entries[idx] = saved;
  else entries.push(saved);
  if (entry !== activeEntry || version !== activeVer) throw Error('原版本已保存，请重新读取查看。');
  activeEntry = saved;
  activeVer = saved.doc.versions.find((v) => v.id === activeVer.id) || saved.doc.versions[0];
  return saved;
}

async function handleMediaUpload(fileList) {
  if (!activeEntry || !activeVer) return;
  const files = Array.from(fileList);
  if (!files.length) return;
  setStatus('正在上传预览素材…');
  try {
    const vid = files.find((f) => /\.(mp4|webm)$/i.test(f.name));
    if (vid) {
      const rel = await storeFile(vid);
      await persistActive((_doc, ver) => {
        ver.media = { kind: 'video', file: rel };
      });
    } else {
      const mFile = modelFile(files);
      const paths = await saveFiles(files);
      await persistActive((_doc, ver) => {
        ver.media = { kind: 'model', filename: mFile.name, files: paths };
      });
    }
    await loadVersionMedia(activeVer);
  } catch (err) {
    setStatus('导入素材失败 · ' + err.message);
  }
}

async function handleImageUpload(fileList) {
  if (!activeEntry || !activeVer) return;
  const imgs = Array.from(fileList).filter((f) => /\.(png|jpe?g|webp)$/i.test(f.name));
  if (!imgs.length) return;
  $('vfxNoteStatus').textContent = `正在上传 ${imgs.length} 张定稿图…`;
  try {
    const uploaded = [];
    for (const file of imgs) {
      const rel = await storeFile(file);
      uploaded.push({
        id: crypto.randomUUID(),
        file: rel,
        caption: file.name.replace(/\.[^.]+$/, ''),
        created: Date.now(),
      });
    }
    await persistActive((_doc, ver) => {
      (ver.images ??= []).push(...uploaded);
    });
    activeImageIndex = Math.max(0, (activeVer.images?.length || 1) - 1);
    renderCatalog();
    renderFinalGallery();
    $('vfxNoteStatus').textContent = `已上传 ${uploaded.length} 张定稿图`;
  } catch (err) {
    $('vfxNoteStatus').textContent = '上传失败 · ' + err.message;
  }
}

async function submitDecision(decision) {
  if (!activeEntry || !activeVer) return;
  const rawText = $('vfxNoteText').value.trim();
  if (!rawText && decision !== '通过') {
    $('vfxNoteStatus').textContent = '请写下具体意见。';
    $('vfxNoteText').focus();
    return;
  }
  const text = rawText || (activeVer.unityReview ? '通过本版 Unity 实录。' : '同意按此图制作本项。');
  const cue = activeVer.unityReview && stageMode === 'live' && video.readyState >= 2
    ? { videoTime: video.currentTime, frame: Math.max(0, Math.min(activeVer.frameCount - 1, Math.floor(video.currentTime * activeVer.fps))) }
    : {};
  $('vfxCommentBtn').disabled = $('vfxReviseBtn').disabled = $('vfxApproveBtn').disabled = true;
  $('vfxNoteStatus').textContent = '保存中…';
  try {
    await persistActive((_doc, ver) => {
      (ver.notes ??= []).push({ id: crypto.randomUUID(), text, decision, created: Date.now(), ...cue });
      if (decision === '通过' && !ver.conceptOnly) ver.finalized = true;
      else if (decision === '退修') ver.finalized = false;
    });
    $('vfxNoteText').value = '';
    drafts.delete(draftKey);
    $('vfxNoteStatus').textContent = `已记录 ${activeEntry.doc.name} · ${decision}`;
    renderCatalog();
    renderFinalGallery();
  } catch (err) {
    $('vfxNoteStatus').textContent = '保存失败 · ' + err.message;
  } finally {
    updateButtonsEnabled();
  }
}

async function refreshLibrary(preferredId = '', preferredVer = '') {
  const data = await list('vfx');
  entries = data.entries || [];
  selectEntry(preferredId || activeEntry?.doc.id || '', preferredVer);
}

async function initRefModels() {
  try {
    const { entries: rigs } = await list('rig');
    const sel = $('refModel');
    for (const { doc } of rigs) {
      const v = doc.versions.find((x) => x.id === doc.defaultVersion) || doc.versions[0];
      if (!v) continue;
      sel.add(new Option(doc.name + ' (' + v.label + ')', JSON.stringify({ files: v.files, filename: v.filename })));
    }
  } catch {}
}

// Event wiring
$('reloadVfx').onclick = () => refreshLibrary().catch((e) => setStatus(e.message));
$('vfxNoteText').addEventListener('focus', () => {
  if (activeVer?.unityReview && stageMode === 'live') { video.pause(); playing=false; syncPlaybackUI(); }
});
$('modeLive').onclick = () => {
  const timing = activeVer?.conceptOnly && !activeVer.media && activeEntry.doc.versions.find(v => v.timingTest);
  if (timing) selectVersion(timing.id);
  else setStageMode('live');
};
$('modeFinal').onclick = () => {
  if (activeVer?.timingTest) {
    const concept = activeEntry.doc.versions.find(v => v.conceptOnly);
    if (concept) selectVersion(concept.id);
  } else setStageMode('final');
};
$('vfxVariant').onchange = () => selectVersion($('vfxVariant').value);
$('uploadMediaBtn').onclick = $('uploadMediaCenter').onclick = () => $('vfxMediaFiles').click();
$('vfxMediaFiles').onchange = (e) => {
  handleMediaUpload(e.target.files);
  e.target.value = '';
};
$('uploadFinalImages').onclick = () => $('vfxImageFiles').click();
$('vfxImageFiles').onchange = (e) => {
  handleImageUpload(e.target.files);
  e.target.value = '';
};

const liveEmpty = $('liveEmpty');
liveEmpty.addEventListener('dragover', (e) => {
  e.preventDefault();
  liveEmpty.classList.add('dragover');
});
liveEmpty.addEventListener('dragleave', () => liveEmpty.classList.remove('dragover'));
liveEmpty.addEventListener('drop', (e) => {
  e.preventDefault();
  liveEmpty.classList.remove('dragover');
  handleMediaUpload(e.dataTransfer.files);
});

const galleryMain = $('galleryMain');
galleryMain.addEventListener('dragover', (e) => {
  e.preventDefault();
  galleryMain.classList.add('dragover');
});
galleryMain.addEventListener('dragleave', () => galleryMain.classList.remove('dragover'));
galleryMain.addEventListener('drop', (e) => {
  e.preventDefault();
  galleryMain.classList.remove('dragover');
  handleImageUpload(e.dataTransfer.files);
});

$('toggleFinalized').onclick = async () => {
  try {
    await persistActive((_doc, ver) => {
      ver.finalized = !ver.finalized;
    });
    renderCatalog();
    renderFinalGallery();
  } catch (err) {
    $('vfxNoteStatus').textContent = '切换失败 · ' + err.message;
  }
};

$('deleteFinalImage').onclick = async () => {
  const target = activeVer?.images?.[activeImageIndex];
  if (!target) return;
  try {
    await persistActive((_doc, ver) => {
      ver.images = (ver.images || []).filter((x) => x.id !== target.id);
    });
    activeImageIndex = Math.max(0, activeImageIndex - 1);
    renderFinalGallery();
  } catch (err) {
    $('vfxNoteStatus').textContent = '删除失败 · ' + err.message;
  }
};

$('vfxCommentBtn').onclick = () => submitDecision('批注');
$('vfxReviseBtn').onclick = () => submitDecision('退修');
$('vfxApproveBtn').onclick = () => submitDecision('通过');
$('nextVfxItem').onclick = () => {
  if (entries.length < 2 || !activeEntry) return;
  const idx = entries.findIndex((e) => e.doc.id === activeEntry.doc.id);
  selectEntry(entries[(idx + 1) % entries.length].doc.id);
};

// New VFX item dialog
$('newVfxBtn').onclick = () => {
  $('newVfxName').value = '';
  $('newVfxId').value = '';
  $('newVfxVerLabel').value = 'V1';
  $('newVfxDesc').value = '';
  $('newVfxError').textContent = '';
  $('newVfxDialog').showModal();
  $('newVfxName').focus();
};
$('cancelNewVfx').onclick = () => $('newVfxDialog').close();
$('newVfxForm').onsubmit = async (e) => {
  e.preventDefault();
  const id = $('newVfxId').value.trim();
  const name = $('newVfxName').value.trim();
  const category = $('newVfxCat').value;
  const verLabel = $('newVfxVerLabel').value.trim();
  const desc = $('newVfxDesc').value.trim();
  try {
    const doc = {
      id,
      name,
      category,
      versions: [
        { id: 'v1', label: verLabel, desc, created: Date.now(), finalized: false, images: [], notes: [] },
      ],
    };
    await save('vfx', doc, null);
    $('newVfxDialog').close();
    await refreshLibrary(id, 'v1');
  } catch (err) {
    $('newVfxError').textContent = err.message;
  }
};

// New version dialog
$('newVersionBtn').onclick = () => {
  if (!activeEntry) return;
  const n = (activeEntry.doc.versions?.length || 0) + 1;
  $('newVerLabel').value = 'V' + n;
  $('newVerDesc').value = '';
  $('newVerError').textContent = '';
  $('newVerDialog').showModal();
  $('newVerLabel').focus();
};
$('cancelNewVer').onclick = () => $('newVerDialog').close();
$('newVerForm').onsubmit = async (e) => {
  e.preventDefault();
  if (!activeEntry) return;
  const label = $('newVerLabel').value.trim();
  const desc = $('newVerDesc').value.trim();
  const verId = 'v-' + crypto.randomUUID().slice(0, 8);
  try {
    const latest = await get('vfx', activeEntry.doc.id);
    const doc = structuredClone(latest.doc);
    doc.versions.unshift({ id: verId, label, desc, created: Date.now(), finalized: false, images: [], notes: [] });
    await save('vfx', doc, latest.revision);
    $('newVerDialog').close();
    await refreshLibrary(doc.id, verId);
  } catch (err) {
    $('newVerError').textContent = err.message;
  }
};

// Playback & 3D controls
$('vfxPlay').onclick = () => {
  if (mediaKind === 'video') {
    if (video.paused) {
      video.play();
      playing = true;
    } else {
      video.pause();
      playing = false;
    }
    syncPlaybackUI();
  } else if (mediaKind === 'model') {
    if (time >= duration) time = 0;
    playing = !playing;
    last = performance.now();
    syncPlaybackUI();
  }
};
$('vfxReset').onclick = () => {
  if (mediaKind === 'video') {
    video.currentTime = 0;
    video.play();
    playing = true;
  } else if (mediaKind === 'model') {
    time = 0;
    playing = true;
    last = performance.now();
  }
  syncPlaybackUI();
};
$('vfxLoop').onchange = () => {
  video.loop = $('vfxLoop').checked;
};
$('vfxSpeed').oninput = () => {
  const spd = Math.max(0.1, Math.min(4, Number($('vfxSpeed').value) || 1));
  video.playbackRate = spd;
};
$('vfxTime').oninput = () => {
  const t = Number($('vfxTime').value) || 0;
  time = t;
  if (mediaKind === 'video') {
    video.pause();
    video.currentTime = t;
    playing = false;
  } else if (mediaKind === 'model' && activeModel) {
    playing = false;
    if (activeModel.mixer) activeModel.mixer.setTime(t);
    else activeModel.root.rotation.y = t * 1.2;
  }
  syncPlaybackUI();
};
for (const id of ['vfxScale', 'vfxOffX', 'vfxOffY', 'vfxOffZ']) $(id).oninput = apply3dTransform;
$('backdropToggle').onclick = () => {
  const dark = !$('backdropToggle').classList.contains('on');
  $('backdropToggle').classList.toggle('on', dark);
  renderer.setClearColor(dark ? 0x0b1014 : 0x263035);
  hemi.intensity = dark ? 0.9 : 1.7;
};
$('gridToggle').onclick = () => {
  const on = !$('gridToggle').classList.contains('on');
  $('gridToggle').classList.toggle('on', on);
  grid.visible = on;
};
$('resetView').onclick = resetCamera;

$('refModel').onchange = async () => {
  if (refHolder) {
    refHolder.removeFromParent();
    refHolder = null;
  }
  if (refDispose) {
    refDispose();
    refDispose = null;
  }
  const raw = $('refModel').value;
  if (!raw) {
    $('refStatus').textContent = '已切回独立舞台模式。';
    return;
  }
  $('refStatus').textContent = '正在加载参考模型…';
  try {
    const { files, filename } = JSON.parse(raw);
    const loaded = await readFiles(files);
    const parsed = await parseModel(loaded, filename);
    const box = new T.Box3().setFromObject(parsed.root, true);
    const size = box.getSize(new T.Vector3());
    const center = box.getCenter(new T.Vector3());
    const s = 1.85 / Math.max(0.0001, size.y, size.x * 0.6, size.z * 0.6);
    refHolder = new T.Group();
    refHolder.add(parsed.root);
    refDispose = () => parsed.dispose();
    refHolder.scale.setScalar(s);
    refHolder.position.set(-center.x * s, -box.min.y * s, -center.z * s);
    scene.add(refHolder);
    $('refStatus').textContent = '已载入参考模型 · ' + filename;
  } catch (err) {
    $('refStatus').textContent = '参考模型加载失败 · ' + err.message;
  }
};

document.querySelectorAll('#vfxCats .chip').forEach((chip) => {
  chip.onclick = () => {
    activeCat = chip.dataset.cat;
    document.querySelectorAll('#vfxCats .chip').forEach((c) => c.classList.toggle('on', c === chip));
    renderCatalog();
  };
});
$('search').oninput = renderCatalog;

function loop() {
  requestAnimationFrame(loop);
  if (stageMode !== 'live') {
    last = performance.now();
    return;
  }
  if (mediaKind === 'video') {
    if (!video.paused) {
      time = video.currentTime || 0;
      syncPlaybackUI();
    }
    return;
  }
  if (mediaKind === 'model' && activeModel) {
    const now = performance.now();
    if (playing) {
      const spd = Math.max(0.1, Math.min(4, Number($('vfxSpeed').value) || 1));
      const dt = Math.min(0.1, Math.max(0, (now - last) / 1000)) * spd;
      const next = time + dt;
      if (next >= duration && !$('vfxLoop').checked) {
        playing = false;
        time = duration;
      } else {
        time = next >= duration ? next % duration : next;
      }
      if (activeModel.mixer) activeModel.mixer.setTime(time);
      else activeModel.root.rotation.y = time * 1.2;
      syncPlaybackUI();
    }
    last = now;
    controls.update();
    renderer.render(scene, camera);
  }
}

const requestedId = new URL(location.href).searchParams.get('id') || '';
refreshLibrary(requestedId, new URL(location.href).searchParams.get('version') || '').catch((e) => setStatus(e.message));
initRefModels();
loop();
