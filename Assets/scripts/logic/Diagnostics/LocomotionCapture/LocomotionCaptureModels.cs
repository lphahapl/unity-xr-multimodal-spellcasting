using System;
using System.Collections.Generic;

namespace NarutoVR.SealCombat.Diagnostics
{
    public enum LocomotionCapturePhase
    {
        Idle,
        Prep,
        Record,
        Completed
    }

    [Serializable]
    public sealed class LocomotionTrialDefinition
    {
        public int index;
        public string label;
        public string title;
        public string instruction;
        public float prepSeconds;
        public float recordSeconds;
    }

    public static class LocomotionCaptureTrials
    {
        public static LocomotionTrialDefinition[] CreateDefault() => new[]
        {
            new LocomotionTrialDefinition
            {
                index = 1,
                label = "idle_chest",
                title = "自然放松 · 胸前/垂放",
                instruction = "双手自然垂放或轻放胸前，完全放松。\n不要伸食指，也不要握拳。",
                prepSeconds = 4f,
                recordSeconds = 8f
            },
            new LocomotionTrialDefinition
            {
                index = 2,
                label = "idle_waist",
                title = "自然晃动 · 腰侧垂手",
                instruction = "双手自然垂在腰侧，做轻微自然摆臂晃动。\n不要刻意指向或握拳。",
                prepSeconds = 4f,
                recordSeconds = 8f
            },
            new LocomotionTrialDefinition
            {
                index = 3,
                label = "idle_semi_curled",
                title = "负样本 · 自然半握放松",
                instruction = "双手保持自然半握放松手型（微曲未完全张开也未握紧）。\n用于区分静止半握与行走/握拳。",
                prepSeconds = 4f,
                recordSeconds = 8f
            },
            new LocomotionTrialDefinition
            {
                index = 4,
                label = "walk_palm_up",
                title = "行走 · 掌心朝上食指前指",
                instruction = "左手掌心朝上，伸直左食指指向前方，其余手指弯曲。\n模拟正常行走（可轻微前后摆手）。",
                prepSeconds = 4f,
                recordSeconds = 8f
            },
            new LocomotionTrialDefinition
            {
                index = 5,
                label = "walk_palm_down",
                title = "行走 · 掌心朝下食指前指",
                instruction = "左手掌心朝下（手背朝上），伸直左食指指向前方，其余手指弯曲。\n模拟手背朝上时的行走前指。",
                prepSeconds = 4f,
                recordSeconds = 8f
            },
            new LocomotionTrialDefinition
            {
                index = 6,
                label = "sprint_point_to_fist_up",
                title = "冲刺 · 掌心朝上前指转握拳",
                instruction = "左手掌心朝上先食指前指 1~2 秒，\n然后快速握紧左拳保持 2~3 秒（可重复 2 次）。",
                prepSeconds = 4f,
                recordSeconds = 10f
            },
            new LocomotionTrialDefinition
            {
                index = 7,
                label = "sprint_point_to_fist_down",
                title = "冲刺 · 掌心朝下前指转握拳",
                instruction = "左手掌心朝下先食指前指 1~2 秒，\n然后快速握紧左拳保持 2~3 秒（可重复 2 次）。",
                prepSeconds = 4f,
                recordSeconds = 10f
            },
            new LocomotionTrialDefinition
            {
                index = 8,
                label = "stop_open_hand",
                title = "急停 · 五指完全张开",
                instruction = "从半握或前指状态快速五指完全张开急停，\n保持手掌张开清晰可见。",
                prepSeconds = 4f,
                recordSeconds = 8f
            }
        };
    }

    [Serializable]
    public sealed class HandCaptureData
    {
        public bool tracked;
        public bool aimValid;
        public float[] wristPos = new float[3];
        public float wristBelowHead;
        public float[] palmNormalWorld = new float[3];
        public bool palmValid;
        public float palmDotHeadForward;
        public float palmDotUp;
        public float[] curl = new float[4];
        public bool[] curlValid = new bool[4];
        public float[] flexion = new float[4];
        public bool[] flexionValid = new bool[4];
        public float pinchStrength;
        public bool detectorValid;
        public bool detectorPointing;
        public bool detectorNavPointing;
        public bool detectorOpen;
        public bool detectorReleaseOpen;
        public bool detectorClosed;
        public string detectorDetail = "";
    }

    [Serializable]
    public sealed class LocomotionCaptureRecord
    {
        public int schema = 1;
        public double timestamp;
        public string utc = "";
        public int trialIndex;
        public int attempt = 1;
        public string label = "";
        public string trialPhase = "prep";
        public double phaseRemainingSeconds;
        public HandCaptureData left = new();
        public HandCaptureData right = new();
        public bool navigationReady;
        public bool navigationActive;
        public bool fistPose;
        public bool openStop;
        public string locomotionState = "untracked";
    }
}
