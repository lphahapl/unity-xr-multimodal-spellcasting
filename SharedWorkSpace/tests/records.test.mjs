import test from 'node:test';
import assert from 'node:assert/strict';
import { mkdtemp, mkdir, writeFile, rm } from 'node:fs/promises';
import os from 'node:os';
import path from 'node:path';
import { recordStore, validate } from '../records.mjs';

test('separate hand and cuff slots reference images from the same version', () => {
  const version = {
    id: 'left', label: 'Left', filename: 'hand.fbx', created: 0, notes: [],
    files: ['hands/hand.fbx', 'hands/body.png', 'hands/cuff.png'],
  };
  const check = (slots) => validate('rig', 'hands', {
    id: 'hands', name: 'Hands', versions: [{ ...version, slotAlbedos: slots }],
  });
  check(undefined);
  check({ HandBody: 'body.png', ForearmEnd: 'cuff.png' });
  for (const slots of [{}, { HandBody: 'missing.png' }, { ForearmEnd: 'hand.fbx' }])
    assert.throws(() => check(slots), { status: 422 });
});

test('rig version effects metadata validation', () => {
  const baseVersion = {
    id: 'v1',
    label: 'V1',
    filename: 'boss.fbx',
    created: 0,
    notes: [],
    files: ['boss/boss.fbx', 'boss/orb.fbx'],
  };
  const checkEffects = (effects) =>
    validate('rig', 'boss', {
      id: 'boss',
      name: 'Boss',
      versions: [{ ...baseVersion, effects }],
    });
  checkEffects([
    {
      id: 'fx-1',
      label: '自定义弹笼',
      preset: 'custom-mesh',
      attachMode: 'bone',
      boneName: 'mixamorigSpine2',
      offset: [0, 0.1, 0.2],
      scale: 1.2,
      intensity: 1.5,
      speed: 1.0,
      color: '#ff5226',
      loop: true,
      syncAnim: true,
      triggerAt: 0.4,
      enabled: true,
      filename: 'orb.fbx',
      files: ['boss/orb.fbx'],
    },
  ]);
  assert.throws(
    () => checkEffects([{ id: 'bad-1', label: 'bad', preset: 'chest-charge' }]),
    { status: 422 },
  );
  assert.throws(
    () =>
      checkEffects([
        {
          id: 'bad-2',
          label: 'bad',
          preset: 'custom-mesh',
          color: 'red',
          filename: 'orb.fbx',
          files: ['boss/orb.fbx'],
        },
      ]),
    { status: 422 },
  );
  assert.throws(
    () => checkEffects([{ id: 'bad-3', label: 'missing-mesh', preset: 'custom-mesh' }]),
    { status: 422 },
  );
});

test('vfx media, finalized multi-image gallery and notes validation', () => {
  const valid = {
    id: 'flying-flame',
    name: '飞炎术',
    category: 'fire',
    versions: [
      {
        id: 'v1',
        label: 'V1 · 录屏预览',
        desc: 'Unity 实机录屏',
        created: 1000,
        finalized: false,
        media: { kind: 'video', file: 'vid123/flame.mp4' },
        images: [],
        notes: [{ id: 'n0', text: '拖尾可以再亮一点', decision: '退修', created: 1500 }],
      },
      {
        id: 'v2',
        label: 'V2 · 3D网格与多图定稿',
        desc: '含 3D 网格与定稿帧',
        created: 2000,
        finalized: true,
        media: { kind: 'model', filename: 'flame.glb', files: ['mesh456/flame.glb'] },
        images: [
          { id: 'img-1', file: 'abc123/front.png', caption: '正面定稿', created: 2100 },
          { id: 'img-2', file: 'def456/impact.jpg', caption: '爆散帧', created: 2200 },
        ],
        notes: [{ id: 'note-1', text: '火球拖尾亮度已定稿', decision: '通过', created: 3000 }],
      },
    ],
  };
  validate('vfx', 'flying-flame', valid);
  assert.throws(
    () =>
      validate('vfx', 'flying-flame', {
        ...valid,
        versions: [
          {
            ...valid.versions[0],
            media: { kind: 'video', file: 'vid123/not-video.png' },
          },
        ],
      }),
    { status: 422 },
  );
  assert.throws(
    () =>
      validate('vfx', 'flying-flame', {
        ...valid,
        versions: [
          {
            ...valid.versions[1],
            images: [{ id: 'img-bad', file: 'abc123/model.fbx', created: 1000 }],
          },
        ],
      }),
    { status: 422 },
  );
  assert.throws(
    () =>
      validate('vfx', 'flying-flame', {
        ...valid,
        versions: [
          { ...valid.versions[1], notes: [{ id: 'n-bad', text: '   ', created: 1000 }] },
        ],
      }),
    { status: 422 },
  );
  assert.throws(
    () =>
      validate('vfx', 'flying-flame', {
        ...valid,
        versions: [
          {
            ...valid.versions[1],
            notes: [{ id: 'n-bad-dec', text: '状态错误', decision: '未知', created: 1000 }],
          },
        ],
      }),
    { status: 422 },
  );
});

test('hand edits, conflicting writes, invalid sync copies and conditional deletion', async (t) => {
  const root = await mkdtemp(path.join(os.tmpdir(), 'shared-workbench-test-'));
  t.after(() => rm(root, { recursive: true, force: true }));
  await mkdir(path.join(root, 'config/plans'), { recursive: true });
  const store = recordStore(root),
    doc = { id: 'brief', name: 'Draft', status: 'open', summary: '', body: 'v1' };
  const initial = await store.change('plans', doc.id, doc, null, true);
  await assert.rejects(store.change('plans', doc.id, doc, null, true), { status: 409 });
  const edit = async (body) =>
    store.change('plans', doc.id, { ...doc, body }, '"' + initial.revision + '"', false);
  const concurrent = await Promise.allSettled([edit('one'), edit('two')]);
  assert.equal(concurrent.filter((r) => r.status === 'fulfilled').length, 1);
  assert.equal(concurrent.find((r) => r.status === 'rejected').reason.status, 412);
  const old = await store.get('plans', doc.id);
  await writeFile(
    path.join(root, 'config/plans/brief.json'),
    '\uFEFF' + JSON.stringify({ ...doc, body: 'manual' }),
  );
  await assert.rejects(store.change('plans', doc.id, null, '"' + old.revision + '"', false), {
    status: 412,
  });
  await writeFile(path.join(root, 'config/plans/broken.json'), '{');
  const result = await store.list('plans');
  assert.equal(result.entries[0].doc.body, 'manual');
  assert.equal(result.errors[0].file, 'broken.json');
  await store.change('plans', doc.id, null, '"' + result.entries[0].revision + '"', false);
  assert.equal((await store.list('plans')).entries.length, 0);
});
