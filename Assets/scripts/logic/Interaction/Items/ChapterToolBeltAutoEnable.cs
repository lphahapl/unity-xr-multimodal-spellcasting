using NarutoVR.SealCombat.Rpg;
using UnityEngine;

namespace NarutoVR.SealCombat.Items
{
    /// <summary>在玩家控制器就绪后自动绑定并启用章节工具带与墨规笔。</summary>
    [DisallowMultipleComponent, DefaultExecutionOrder(360)]
    public sealed class ChapterToolBeltAutoEnable : MonoBehaviour
    {
        public LinearRpgController player;
        public ChapterToolBelt belt;
        public GlyphPenController glyph;
        public bool unlockStorageOnStart = true;
        public bool unlockWritingOnStart = true;

        bool bound;

        void Start() => TryBind();

        void LateUpdate() => TryBind();

        void TryBind()
        {
            if (bound || !Application.isPlaying) return;
            if (!player || !player.IsReady || !belt || !glyph) return;
            bound = true;
            belt.Bind(player, glyph);
            belt.SetStorageAvailable(unlockStorageOnStart);
            belt.SetWritingAvailable(unlockWritingOnStart);
        }
    }
}
