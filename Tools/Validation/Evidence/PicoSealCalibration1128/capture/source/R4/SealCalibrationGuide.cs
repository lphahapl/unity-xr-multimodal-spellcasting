using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// World-space cues share the existing head-locked canvas and its Chinese font.
public sealed class SealCalibrationGuide
{
    readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();
    readonly Text heading, instructions, progressLabel, timer, caption, cameraStatus;
    readonly RawImage picture;
    readonly RectTransform panel;
    string displayedTarget, displayedPrefix;
    public string GuideKey { get; private set; } = "";
    public bool GuideVisible => picture.isActiveAndEnabled && picture.texture != null;

    public SealCalibrationGuide(Text existingHudText)
    {
        foreach (string id in new[] {"gui", "ju", "zhun", "sheng", "heng", "lv"})
        {
            var texture = Resources.Load<Texture2D>("SealCaptureGuide/" + id);
            if (!texture) throw new InvalidOperationException("缺少手形图 " + id);
            textures.Add(id, texture);
        }
        var go = new GameObject("Seal Capture Guide", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.layer = existingHudText.gameObject.layer;
        panel = (RectTransform)go.transform;
        panel.SetParent(existingHudText.rectTransform.parent, false);
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(.5f, .5f);
        panel.anchoredPosition = new Vector2(0, 20);
        panel.sizeDelta = new Vector2(1160, 552);
        var background = go.GetComponent<Image>();
        background.color = new Color(.045f, .088f, .082f, .94f);
        background.raycastTarget = false;

        heading = existingHudText;
        heading.rectTransform.SetParent(panel, false);
        Format(heading, 48, Color.white);
        Box(heading.rectTransform, 36, 90, 535, 75);
        progressLabel = Label("Progress", 27, new Color(.64f,.82f,.76f), 36, 25, 470, 45);
        cameraStatus = Label("RGB camera recording", 24, new Color(.98f,.77f,.43f), 535, 25, 590, 45);
        cameraStatus.alignment = TextAnchor.UpperRight;
        instructions = Label("Instructions", 36, Color.white, 36, 180, 540, 238);
        timer = Label("Timing", 28, new Color(.88f,.84f,.68f), 36, 473, 540, 52);
        caption = Label("Reference caption", 25, new Color(.74f,.84f,.79f), 612, 470, 512, 56);
        caption.alignment = TextAnchor.UpperCenter;
        var imageObject = new GameObject("Hand shape reference", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
        imageObject.layer = go.layer;
        picture = imageObject.GetComponent<RawImage>();
        picture.rectTransform.SetParent(panel, false);
        picture.uvRect = new Rect(0, 0, 1, 1);
        picture.color = Color.white;
        picture.raycastTarget = false;
        ShowMessage("正在准备", "双手放到视野内，自然放松。");
    }

    Text Label(string name, int size, Color color, float x, float y, float w, float h)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.layer = panel.gameObject.layer;
        var text = go.GetComponent<Text>();
        text.rectTransform.SetParent(panel, false);
        text.font = heading.font;
        Format(text, size, color);
        Box(text.rectTransform, x, y, w, h);
        return text;
    }
    static void Format(Text text, int size, Color color)
    {
        text.fontSize = size;
        text.fontStyle = FontStyle.Normal;
        text.color = color;
        text.alignment = TextAnchor.UpperLeft;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        text.resizeTextForBestFit = false;
        text.supportRichText = false;
        text.raycastTarget = false;
    }
    static void Box(RectTransform rect, float x, float y, float w, float h)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0,1);
        rect.anchoredPosition = new Vector2(x,-y);
        rect.sizeDelta = new Vector2(w,h);
    }
    static string Id(string target) => target switch
    {
        "规印" => "gui", "矩印" => "ju", "准印" => "zhun", "绳印" => "sheng",
        "衡印" => "heng", "律印" => "lv", _ => ""
    };
    static string Name(string target) => target switch
    {
        "natural-open" => "自然张手", "fist" => "自然握拳", _ => target
    };
    static string Form(string target) => target switch
    {
        "规印" => "双手各自四指并拢，\n两手食指尖靠近。",
        "矩印" => "双手扣紧，十指交扣，\n各指弯曲。",
        "准印" => "左手在前，右手在后。\n前，指离自己胸口更远。",
        "衡印" => "只用左手，\n按图摆好手指。",
        "律印" => "双手相合，按图竖起手指，\n其余手指相扣。",
        "绳印" => "让两手食指尖相接，\n其余手指按图摆放。",
        "natural-open" => "两手分开，自然张开手指。",
        "fist" => "两手各自握拳，\n两个拳头分开。",
        _ => ""
    };
    static string Kind(string target) => target switch
    {
        "矩印" => "现场实拍", "准印" => "现场实拍",
        "规印" => "双手正视 · 实录骨骼示意", "衡印" => "左手手背 · 实录骨骼示意",
        _ => "手形参考图"
    };
    void Reference(string target, string prefix)
    {
        if (target == displayedTarget && prefix == displayedPrefix) return;
        displayedTarget = target;
        displayedPrefix = prefix;
        string id = Id(target);
        bool show = id.Length != 0;
        if (show)
        {
            var texture = textures[id];
            if (picture.texture != texture)
            {
                picture.texture = texture;
                float scale = Mathf.Min(512f / texture.width, 377f / texture.height);
                float w = texture.width * scale, h = texture.height * scale;
                Box(picture.rectTransform, 612 + (512-w)*.5f, 76 + (377-h)*.5f, w, h);
            }
            GuideKey = "SealCaptureGuide/" + id;
            caption.text = prefix + Kind(target);
        }
        else
        {
            picture.texture = null;
            GuideKey = "";
            caption.text = "";
        }
        picture.enabled = show;
    }

    public void SetCameraStatus(string status)
    {
        if (cameraStatus.text != status) cameraStatus.text = status;
    }

    public void ShowMessage(string primary, string detail)
    {
        Reference("", "");
        heading.text = primary;
        instructions.text = detail;
        progressLabel.text = timer.text = "";
    }

    public void Show(string target, string phase, bool coveredEntry, string progress, string footer)
    {
        string title, body, refTarget = "", prefix = "";
        string targetName = Name(target);
        switch (phase)
        {
            case "Ready":
            case "Neutral":
                title = "先放松双手";
                body = coveredEntry ? "下一动作　先遮再摆衡印\n左手放松，右手放在旁边。\n等提示再挡。" :
                    "下一动作　" + targetName + "\n双手自然放松。\n听到提示音后再开始。";
                if (!coveredEntry) { refTarget = target; prefix = "下一动作 · "; }
                break;
            case "Enter":
            case "Hold":
                title = (phase == "Enter" ? "现在摆出　" : "保持　") + targetName;
                body = Form(target);
                refTarget = target;
                break;
            case "PreCover":
                title = "先轻挡，左手放松";
                body = "左手保持松开。\n右手轻挡左手食指根附近。\n等双音后再摆衡印。";
                break;
            case "CoveredEnter":
            case "CoveredHold":
                title = phase == "CoveredEnter" ? "遮挡下摆出衡印" : "保持遮挡与衡印";
                body = "右手继续轻挡食指根。\n" + (phase == "CoveredEnter" ? "现在左手按图摆衡印。" : "左手保持原来的衡印。");
                refTarget = "衡印";
                prefix = "仅示左手 · ";
                break;
            case "Cover":
                title = "保持衡印，再遮挡";
                body = "左手保持刚才的衡印。\n右手轻挡左手指尖。";
                break;
            case "Reveal":
                title = "移开右手";
                body = "右手移到一旁，露出左手。\n左手继续保持衡印。";
                refTarget = "衡印";
                break;
            case "NearMiss":
                title = "松开，食指指地";
                body = "左手松开衡印，\n用左手食指指向地面。\n右手自然放在旁边。";
                break;
            case "Exit":
                title = "现在松开";
                body = "放松双手，回到自然手位。";
                break;
            default: throw new ArgumentOutOfRangeException(nameof(phase), phase, "未知采集提示阶段");
        }
        Reference(refTarget, prefix);
        heading.text = title;
        instructions.text = body;
        progressLabel.text = progress;
        timer.text = footer;
    }
}
