using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

namespace NarutoVR.SealCombat.Rpg
{
    [CreateAssetMenu(menuName = "考工律度/画符/符形模板")]
    public sealed class GlyphTemplate : ScriptableObject
    {
        [Serializable] public sealed class Stroke { public Vector2[] points = Array.Empty<Vector2>(); }
        [Serializable] public sealed class Example { public Stroke[] strokes = Array.Empty<Stroke>(); }

        [InspectorName("稳定符号 ID")] public string symbolId;
        [InspectorName("符名")] public string displayName;
        [InspectorName("匹配后效果")] public GlyphEffectDefinition effect;
        [Range(.01f, 1f), InspectorName("最低相似度")] public float threshold = .83f;
        [InspectorName("按范本顺序逐笔核对")] public bool orderedStrokes;
        [Tooltip("每个样本是一幅完整图案，第一份有效样本同时用于教学图样。")]
        public Example[] examples = Array.Empty<Example>();

        [Serializable] public struct StrokeHint
        {
            [InspectorName("笔画")] public string name;
            [InspectorName("运笔方向")] public string direction;
        }

        [Tooltip("按范本首例的笔画顺序填写。填全后在剧情板上显示逐笔提示。")]
        public StrokeHint[] storyStrokeHints = Array.Empty<StrokeHint>();

        [Header("准望匣画符教学说明")]
        [InspectorName("习得来源简述")] public string teachingSource;
        [InspectorName("施放操作与时机说明"), TextArea(2, 5)] public string teachingUsageHint;

        [Header("画符完成反馈")]
        [InspectorName("完成特效"), Tooltip("在画板中心播放的一次性粒子预制体。")] public ParticleSystem completionVfx;
        [InspectorName("完成音效")] public AudioClip completionSfx;
        [InspectorName("完成音量"), Range(0, 1)] public float completionVolume = .6f;
        [InspectorName("画符完成（本次画板）")] public UnityEvent<GlyphBoard> onCompleted = new();

        public string Title => string.IsNullOrWhiteSpace(displayName) ? name : displayName;
        public string SymbolKey => string.IsNullOrWhiteSpace(symbolId) ? name : symbolId;

        internal void RaiseCompleted(GlyphBoard board)
        {
            var at = board.transform;
            var scene = board.gameObject.scene;
            if (completionVfx)
            {
                var particles = Instantiate(completionVfx, at.position, at.rotation, new InstantiateParameters { scene = scene });
                var main = particles.main;
                main.loop = false;
                main.stopAction = ParticleSystemStopAction.Destroy;
                particles.Play(true);
            }
            if (completionSfx && completionVolume > 0f)
            {
                var voice = new GameObject(Title + "·成符音");
                SceneManager.MoveGameObjectToScene(voice, scene);
                voice.transform.position = at.position;
                var audio = voice.AddComponent<AudioSource>();
                audio.spatialBlend = 1f;
                audio.dopplerLevel = 0f;
                audio.clip = completionSfx;
                audio.volume = completionVolume * NarutoVR.SealCombat.UI.GameSettingsService.SfxGain;
                audio.Play();
                Destroy(voice, completionSfx.length * Mathf.Max(Time.timeScale, .01f) + .1f);
            }
            onCompleted?.Invoke(board);
        }

        public void SetShape(params Vector2[][] strokes)
        {
            if (strokes == null) { examples = Array.Empty<Example>(); return; }
            var shape = new Example { strokes = new Stroke[strokes.Length] };
            for (int i = 0; i < strokes.Length; i++)
                shape.strokes[i] = new Stroke { points = strokes[i] == null ? Array.Empty<Vector2>() : (Vector2[])strokes[i].Clone() };
            examples = new[] { shape };
        }

        public Vector2[][] Preview()
        {
            if (examples != null)
                foreach (var example in examples)
                {
                    var lines = Points(example);
                    if (lines != null) return lines;
                }
            return Array.Empty<Vector2[]>();
        }

        public float Score(IReadOnlyList<Vector2[]> ink)
        {
            float best = 0;
            if (examples != null)
                foreach (var example in examples)
                {
                    var lines = Points(example);
                    if (lines != null && (!orderedStrokes || InOrder(ink, lines))) best = Mathf.Max(best, GlyphRecognizer.Similarity(ink, lines));
                }
            return best;
        }

        // Compare each stroke in the common drawing bounds, preserving relative placement.
        static bool InOrder(IReadOnlyList<Vector2[]> ink, Vector2[][] reference)
        {
            if (ink == null || ink.Count != reference.Length) return false;
            static bool BoundsOf(IReadOnlyList<Vector2[]> lines, out Rect bounds)
            {
                var min = Vector2.positiveInfinity;
                var max = Vector2.negativeInfinity;
                bounds = default;
                foreach (var line in lines)
                {
                    if (line == null || line.Length < 2) return false;
                    foreach (var p in line)
                    {
                        min = Vector2.Min(min, p);
                        max = Vector2.Max(max, p);
                    }
                }
                bounds = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
                return bounds.width > 0f && bounds.height > 0f;
            }
            if (!BoundsOf(ink, out var actual) || !BoundsOf(reference, out var target)) return false;
            static Rect StrokeBounds(Vector2[] line, Rect box)
            {
                var min = Vector2.one;
                var max = Vector2.zero;
                foreach (var p in line)
                {
                    var q = Rect.PointToNormalized(box, p);
                    min = Vector2.Min(min, q);
                    max = Vector2.Max(max, q);
                }
                return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            }
            for (int i = 0; i < ink.Count; i++)
            {
                var a = StrokeBounds(ink[i], actual);
                var b = StrokeBounds(reference[i], target);
                if (Vector2.Distance(a.center, b.center) > .18f ||
                    Mathf.Abs(a.width - b.width) > .32f || Mathf.Abs(a.height - b.height) > .32f) return false;
                if (reference[i][0] == reference[i][reference[i].Length - 1] &&
                    Vector2.Distance(ink[i][0], ink[i][ink[i].Length - 1]) > .2f * Mathf.Max(actual.width, actual.height))
                    return false;
            }
            return true;
        }

        static Vector2[][] Points(Example sample)
        {
            if (sample?.strokes == null || sample.strokes.Length == 0) return null;
            var lines = new Vector2[sample.strokes.Length][];
            for (int i = 0; i < lines.Length; i++)
            {
                var points = sample.strokes[i]?.points;
                if (points == null || points.Length == 0) return null;
                foreach (var point in points)
                    if (!float.IsFinite(point.x) || !float.IsFinite(point.y)) return null;
                lines[i] = points;
            }
            return lines;
        }
    }
}
