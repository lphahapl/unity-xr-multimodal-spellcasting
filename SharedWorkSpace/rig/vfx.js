import * as T from 'three';
import { get, save } from '../ui/data.js';
import { modelFile, parseModel, readFiles, saveFiles } from '../ui/models.js';

const $ = (id) => document.getElementById(id);

export function vfxPanel(scene, lightRig, animationApi) {
  let bones = [],
    holder,
    version,
    selectedBone;
  let activeInstance = null;
  let activeCustomFiles = null;
  let duration = 2.0;
  let time = 0;
  let playing = false;
  let last = 0;
  let darkBackdrop = false;
  let requestSeq = 0;

  const attachMenu = $('vfxAttachMode');
  const boneMenu = $('vfxBone');
  const timeSlider = $('vfxTime');
  const savedList = $('vfxSavedList');

  function setStatus(text) {
    if ($('vfxStatus')) $('vfxStatus').textContent = text;
  }

  function populateBones() {
    if (!boneMenu) return;
    boneMenu.replaceChildren(new Option('跟随当前选中骨骼', ''));
    bones.forEach((b) => boneMenu.add(new Option(b.name.replace(/^mixamorig[:_]?/i, ''), b.name)));
  }

  function readControls() {
    return {
      preset: 'custom-mesh',
      attachMode: attachMenu?.value || 'selected',
      boneName: boneMenu?.value || '',
      offset: [
        Number($('vfxOffX')?.value) || 0,
        Number($('vfxOffY')?.value) || 0,
        Number($('vfxOffZ')?.value) || 0,
      ],
      scale: Math.max(0.05, Math.min(20, Number($('vfxScale')?.value) || 1)),
      intensity: Math.max(0, Math.min(10, Number($('vfxIntensity')?.value) || 1)),
      speed: Math.max(0.05, Math.min(10, Number($('vfxSpeed')?.value) || 1)),
      loop: Boolean($('vfxLoop')?.checked ?? true),
      syncAnim: Boolean($('vfxSyncAnim')?.checked ?? false),
      triggerAt: Math.max(0, Number($('vfxTriggerAt')?.value) || 0),
    };
  }

  function writeControls(cfg) {
    if (!cfg) return;
    if (attachMenu && cfg.attachMode) attachMenu.value = cfg.attachMode;
    if (boneMenu && cfg.boneName !== undefined) boneMenu.value = cfg.boneName;
    const off = cfg.offset || [0, 0, 0];
    if ($('vfxOffX')) $('vfxOffX').value = off[0];
    if ($('vfxOffY')) $('vfxOffY').value = off[1];
    if ($('vfxOffZ')) $('vfxOffZ').value = off[2];
    if ($('vfxScale')) $('vfxScale').value = cfg.scale ?? 1;
    if ($('vfxIntensity')) $('vfxIntensity').value = cfg.intensity ?? 1;
    if ($('vfxSpeed')) $('vfxSpeed').value = cfg.speed ?? 1;
    if ($('vfxLoop') && cfg.loop !== undefined) $('vfxLoop').checked = cfg.loop;
    if ($('vfxSyncAnim') && cfg.syncAnim !== undefined) $('vfxSyncAnim').checked = cfg.syncAnim;
    if ($('vfxTriggerAt') && cfg.triggerAt !== undefined) $('vfxTriggerAt').value = cfg.triggerAt;
    syncBoneRow();
  }

  function syncBoneRow() {
    if (!$('vfxBoneRow')) return;
    $('vfxBoneRow').hidden = (attachMenu?.value || 'selected') !== 'bone';
  }

  function controlState() {
    const hasFx = Boolean(activeInstance);
    if ($('vfxPlay')) {
      $('vfxPlay').disabled = !hasFx;
      $('vfxPlay').textContent = playing ? '暂停特效' : '播放特效';
    }
    if ($('vfxStop')) $('vfxStop').disabled = !hasFx;
    if ($('vfxSave')) $('vfxSave').disabled = !hasFx || !version;
    if (timeSlider) {
      timeSlider.disabled = !hasFx;
      timeSlider.max = duration;
      timeSlider.value = Math.min(duration, time);
    }
    if ($('vfxTimecode')) {
      $('vfxTimecode').textContent = time.toFixed(2) + ' / ' + duration.toFixed(2) + ' 秒';
    }
  }

  function disposeActive() {
    if (activeInstance) {
      activeInstance.root.removeFromParent();
      activeInstance.dispose();
      activeInstance = null;
    }
  }

  function resolveAttachTarget(cfg) {
    if (cfg.attachMode === 'standalone') return scene;
    if (cfg.attachMode === 'root') return holder || scene;
    if (cfg.attachMode === 'bone' && cfg.boneName) {
      const exact = bones.find((b) => b.name === cfg.boneName);
      if (exact) return exact;
    }
    if (cfg.attachMode === 'selected') {
      const idx = selectedBone?.() ?? -1;
      if (bones[idx]) return bones[idx];
    }
    return holder || scene;
  }

  function applyAttachmentAndTransform() {
    if (!activeInstance) return;
    const cfg = readControls();
    const target = resolveAttachTarget(cfg);
    if (activeInstance.root.parent !== target) target.add(activeInstance.root);
    if (cfg.attachMode === 'standalone' || target === scene) {
      activeInstance.root.position.set(cfg.offset[0], 1.0 + cfg.offset[1], cfg.offset[2]);
      activeInstance.root.scale.setScalar(cfg.scale);
      return;
    }
    const s = holder?.scale?.x || 1;
    const inv = cfg.attachMode === 'root' || target === holder ? 1 : 1 / Math.max(0.0001, s);
    activeInstance.root.position.set(cfg.offset[0] * inv, cfg.offset[1] * inv, cfg.offset[2] * inv);
    activeInstance.root.scale.setScalar(cfg.scale * inv);
  }

  function sample(t) {
    if (!activeInstance) return;
    const cfg = readControls();
    time = Math.max(0, Math.min(duration, t));
    activeInstance.root.visible = !cfg.syncAnim || !animationApi?.active() || time >= 0;
    activeInstance.update(time, duration, cfg.intensity);
    controlState();
  }

  async function mountCustomMesh(source) {
    const token = ++requestSeq;
    disposeActive();
    playing = false;
    time = 0;
    if (!source) {
      controlState();
      setStatus('尚未挂接外部 3D 特效网格');
      return;
    }
    setStatus('正在载入 3D 特效网格…');
    let parsed;
    try {
      const files = source.filesData || (await readFiles(source.files));
      const filename = source.filename;
      parsed = await parseModel(files, filename);
      if (token !== requestSeq) {
        parsed.dispose();
        return;
      }
      const wrapper = new T.Group();
      wrapper.add(parsed.root);
      let mixer = null;
      let clipDuration = 2.0;
      if (parsed.clips.length) {
        mixer = new T.AnimationMixer(parsed.root);
        mixer.clipAction(parsed.clips[0]).play();
        clipDuration = Math.max(0.4, parsed.clips[0].duration);
      }
      duration = clipDuration;
      activeInstance = {
        root: wrapper,
        update(t, _dur, intensity) {
          if (mixer) mixer.setTime(t);
          else wrapper.rotation.y = t * 1.2;
          wrapper.traverse((n) => {
            if (n.isMesh && n.material && 'emissiveIntensity' in n.material) {
              n.material.emissiveIntensity = intensity;
            }
          });
        },
        dispose() {
          if (mixer) mixer.stopAllAction();
          parsed.dispose();
        },
      };
      applyAttachmentAndTransform();
      sample(0);
      playing = true;
      last = performance.now();
      controlState();
      setStatus('已挂接 3D 特效 · ' + filename);
    } catch (err) {
      parsed?.dispose();
      if (token === requestSeq) {
        controlState();
        setStatus('3D 特效加载失败 · ' + err.message);
      }
    }
  }

  function renderSavedEffects() {
    if (!savedList) return;
    savedList.replaceChildren();
    const list = version?.effects || [];
    if (!list.length) {
      const hint = document.createElement('p');
      hint.className = 'hint';
      hint.textContent = '当前角色版本暂无已保存的 3D 特效挂件。';
      savedList.append(hint);
      return;
    }
    for (const ef of list) {
      const row = document.createElement('div');
      row.className = 'vfxitem';
      const btn = document.createElement('button');
      btn.type = 'button';
      btn.className = 'vfxitem-load';
      btn.textContent = ef.label + ' · ' + (ef.filename || '3D特效');
      btn.onclick = async () => {
        writeControls(ef);
        activeCustomFiles = ef;
        await mountCustomMesh(ef);
      };
      const del = document.createElement('button');
      del.type = 'button';
      del.className = 'vfxitem-del';
      del.textContent = '×';
      del.title = '移除此特效轨';
      del.onclick = async () => {
        try {
          const rec = await get('rig', version.collectionId);
          const cur = rec.doc.versions.find((v) => v.id === version.id);
          if (!cur) return;
          cur.effects = (cur.effects || []).filter((x) => x.id !== ef.id);
          await save('rig', rec.doc, rec.revision);
          version.effects = cur.effects;
          renderSavedEffects();
          setStatus('已移除特效轨 · ' + ef.label);
        } catch (err) {
          setStatus('移除失败 · ' + err.message);
        }
      };
      row.append(btn, del);
      savedList.append(row);
    }
  }

  function applyBackdrop(dark) {
    darkBackdrop = dark;
    if ($('backdropToggle')) {
      $('backdropToggle').classList.toggle('on', dark);
      $('backdropToggle').setAttribute('aria-pressed', String(dark));
    }
    lightRig?.setDarkBackdrop?.(dark);
  }

  syncBoneRow();
  controlState();

  if (attachMenu) {
    attachMenu.onchange = () => {
      syncBoneRow();
      applyAttachmentAndTransform();
    };
  }
  if (boneMenu) boneMenu.onchange = () => applyAttachmentAndTransform();
  for (const id of ['vfxOffX', 'vfxOffY', 'vfxOffZ', 'vfxScale']) {
    if ($(id)) $(id).oninput = () => applyAttachmentAndTransform();
  }
  if ($('vfxIntensity')) $('vfxIntensity').oninput = () => sample(time);
  if ($('vfxSolo')) {
    $('vfxSolo').onchange = () => {
      if (holder) holder.visible = !$('vfxSolo').checked;
    };
  }
  if ($('vfxPlay')) {
    $('vfxPlay').onclick = () => {
      if (!activeInstance) return;
      if (time >= duration) sample(0);
      playing = !playing;
      last = performance.now();
      controlState();
    };
  }
  if ($('vfxStop')) {
    $('vfxStop').onclick = () => {
      activeCustomFiles = null;
      mountCustomMesh(null);
    };
  }
  if (timeSlider) {
    timeSlider.oninput = () => {
      playing = false;
      sample(Number(timeSlider.value));
    };
  }
  if ($('backdropToggle')) $('backdropToggle').onclick = () => applyBackdrop(!darkBackdrop);
  if ($('addVfxMesh')) $('addVfxMesh').onclick = () => $('vfxMeshFiles')?.click();
  if ($('vfxMeshFiles')) {
    $('vfxMeshFiles').onchange = async (e) => {
      const files = Array.from(e.target.files);
      e.target.value = '';
      if (!files.length) return;
      try {
        const f = modelFile(files);
        activeCustomFiles = { filename: f.name, filesData: files };
        await mountCustomMesh(activeCustomFiles);
      } catch (err) {
        setStatus('导入 3D 特效失败 · ' + err.message);
      }
    };
  }
  if ($('vfxSave')) {
    $('vfxSave').onclick = async () => {
      if (!activeInstance || !version || !activeCustomFiles) return;
      const cfg = readControls();
      const label = ($('vfxLabel')?.value || '').trim() || activeCustomFiles.filename;
      try {
        $('vfxSave').disabled = true;
        const paths = activeCustomFiles.filesData
          ? await saveFiles(activeCustomFiles.filesData)
          : activeCustomFiles.files;
        const extra = { filename: activeCustomFiles.filename, files: paths };
        activeCustomFiles = { ...extra };
        const entry = { id: crypto.randomUUID(), label, ...cfg, ...extra, enabled: true };
        const rec = await get('rig', version.collectionId);
        const cur = rec.doc.versions.find((v) => v.id === version.id);
        if (!cur) throw Error('模型版本已移除');
        (cur.effects ??= []).push(entry);
        await save('rig', rec.doc, rec.revision);
        version.effects = cur.effects;
        if ($('vfxLabel')) $('vfxLabel').value = '';
        renderSavedEffects();
        setStatus('已保存 3D 特效轨 · ' + label);
      } catch (err) {
        setStatus('保存失败 · ' + err.message);
      } finally {
        controlState();
      }
    };
  }

  return {
    bind(model, mountHolder, joints, v, selectionFn) {
      ++requestSeq;
      disposeActive();
      activeCustomFiles = null;
      playing = false;
      time = 0;
      holder = mountHolder;
      if (holder && $('vfxSolo')) holder.visible = !$('vfxSolo').checked;
      bones = joints || [];
      version = v;
      selectedBone = selectionFn;
      populateBones();
      renderSavedEffects();
      if (v?.effects?.length) {
        const first = v.effects.find((x) => x.enabled !== false) || v.effects[0];
        writeControls(first);
        activeCustomFiles = first;
        mountCustomMesh(first);
      } else {
        controlState();
        setStatus(model ? '导入真实 3D 特效网格以挂接预览，或前往顶部「特效工坊」' : '等待模型载入');
      }
    },
    onBoneSelected() {
      const cfg = readControls();
      if (cfg.attachMode === 'selected') applyAttachmentAndTransform();
    },
    tick(now) {
      if (!activeInstance) return;
      const cfg = readControls();
      if (cfg.syncAnim && animationApi?.active()) {
        const animTime = animationApi.currentTime?.() ?? 0;
        const rel = animTime - cfg.triggerAt;
        if (rel < 0) {
          activeInstance.root.visible = false;
          return;
        }
        activeInstance.root.visible = true;
        const t = cfg.loop ? (rel * cfg.speed) % duration : Math.min(duration, rel * cfg.speed);
        time = t;
        activeInstance.update(time, duration, cfg.intensity);
        controlState();
        return;
      }
      if (!playing) return;
      const dt = Math.min(0.1, Math.max(0, (now - last) / 1000)) * cfg.speed;
      last = now;
      const next = time + dt;
      if (next >= duration && !cfg.loop) {
        playing = false;
        sample(duration);
      } else {
        sample(next >= duration ? next % duration : next);
      }
    },
  };
}
