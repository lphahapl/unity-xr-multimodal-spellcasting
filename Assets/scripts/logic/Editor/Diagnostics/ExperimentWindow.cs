using System.IO;
using NarutoVR.SealCombat.Diagnostics;
using UnityEditor;
using UnityEngine;

namespace NarutoVR.SealCombat.Editor
{
    /// <summary>PC实验入口。写入的计划只属于本机，不会自动影响设备端或启动骨骼录制。</summary>
    public sealed class ExperimentWindow : EditorWindow
    {
        string batch = "", note = "", prompt = "摆出衡印", kind = "seal-confirmed", id = "衡印";
        bool confirmedFailure;
        int dataRole;
        [MenuItem("NarutoVR/诊断/PICO 实验日志")]
        public static void ShowWindow() => GetWindow<ExperimentWindow>("PICO 实验日志");
        void OnGUI()
        {
            EditorGUILayout.HelpBox("仅开启实验时写入。试次结果是观察证据；未观察到事件不自动视为失败。设备 APK 使用自己的计划与目录。", MessageType.Info);
            EditorGUILayout.SelectableLabel(ExperimentObserver.PlanPath, GUILayout.Height(38));
            batch = EditorGUILayout.TextField("同批次编号", batch);
            dataRole = EditorGUILayout.Popup("数据用途", dataRole, new[] { "未指定", "录制模板/参与拟合", "独立评估候选（仍需核对不重用）" });
            if (GUILayout.Button("保存自由观察计划（启用，下次 Play 自动开始）"))
            {
                Directory.CreateDirectory(Application.persistentDataPath);
                File.WriteAllText(ExperimentObserver.PlanPath, JsonUtility.ToJson(new ExperimentPlan { enabled = true, batchId = batch,
                    dataRole = dataRole == 1 ? "template-fitting" : dataRole == 2 ? "evaluation-candidate" : "unknown" }, true));
            }
            if (GUILayout.Button("关闭下次自动记录"))
            {
                Directory.CreateDirectory(Application.persistentDataPath);
                File.WriteAllText(ExperimentObserver.PlanPath, JsonUtility.ToJson(new ExperimentPlan { enabled = false }, true));
            }
            if (GUILayout.Button("打开本机实验目录"))
            {
                string path = ExperimentJournal.Root(Application.persistentDataPath); Directory.CreateDirectory(path); EditorUtility.RevealInFinder(path);
            }
            using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying))
            {
                if (GUILayout.Button("读取计划并开始新实验")) ExperimentObserver.StartFromPlan();
                var current = ExperimentObserver.Active;
                if (!current) return;
                EditorGUILayout.LabelField("状态", current.Status);
                EditorGUILayout.SelectableLabel(current.ExperimentId);
                EditorGUILayout.LabelField(current.Prompt, EditorStyles.wordWrappedLabel);
                prompt = EditorGUILayout.TextField("预期操作", prompt);
                kind = EditorGUILayout.TextField("预期事件类型", kind);
                id = EditorGUILayout.TextField("预期对象ID（空=任意）", id);
                if (GUILayout.Button("开始人工试次（仅自由观察计划）")) current.BeginManualTrial(prompt, kind, id);
                note = EditorGUILayout.TextField("手动批注", note);
                if (GUILayout.Button("写入批注")) current.Annotate(note);
                confirmedFailure = EditorGUILayout.Toggle("操作者确认动作做过但未触发", confirmedFailure);
                if (GUILayout.Button("结束当前试次")) current.EndManualTrial(confirmedFailure, note);
                if (GUILayout.Button("结束实验并写摘要")) current.StopExperiment();
            }
        }
        void OnInspectorUpdate() => Repaint();
    }
}
