using UnityEngine;

namespace NarutoVR.LoreBook
{
    public enum LoreBookSide
    {
        Left = 0,
        Right = 1
    }

    /// <summary>
    /// 典籍半区抓页与首张吸附控制脚本。
    /// 分别挂载在左半部分与右半部分，提供：
    /// 1) 远距离射线命中检测与近手直接捏取检测；
    /// 2) 围绕书脊轴线的物理圆心角映射（0°..180°）；
    /// 3) 本侧第一张目标吸附锚点（仅当对侧翻页圆心角 > 90° 时激活亮起）。
    /// </summary>
    public sealed class LoreBookPageGrabber : MonoBehaviour
    {
        [InspectorName("所属侧（左/右）")]
        public LoreBookSide side = LoreBookSide.Right;

        [InspectorName("所属典籍控制器")]
        public LoreBookController book;

        [InspectorName("抓取碰撞盒")]
        public BoxCollider grabCollider;

        [Header("首张吸附组件")]
        [InspectorName("第一张目标吸附点")]
        public Transform firstSheetSnapAnchor;

        [InspectorName("第一张吸附边缘指示条")]
        public Renderer snapEdgeVisual;

        private Material snapMaterialInstance;
        private Color baseAccentColor = new Color(0.722f, 0.573f, 0.298f, 1f);
        private bool isHovered;
        private bool isSnapArmed;
        private float snapIntensity;

        public bool CanGrabNow => book != null && book.CanStartTurnFrom(side);

        public void Configure(
            LoreBookController owner,
            LoreBookSide grabSide,
            BoxCollider box,
            Transform snapAnchor,
            Renderer snapRenderer,
            Color accentColor)
        {
            book = owner;
            side = grabSide;
            grabCollider = box;
            firstSheetSnapAnchor = snapAnchor;
            snapEdgeVisual = snapRenderer;
            baseAccentColor = accentColor;
            ApplyVisualState();
        }

        public bool TryRaycastHit(Ray worldRay, float maxDistance, out Vector3 hitPointWorld, out float localV)
        {
            hitPointWorld = default;
            localV = 0.5f;
            if (!grabCollider || !grabCollider.enabled || !gameObject.activeInHierarchy)
            {
                return false;
            }

            if (grabCollider.Raycast(worldRay, out RaycastHit hit, maxDistance))
            {
                hitPointWorld = hit.point;
                localV = ComputeLocalV(hit.point);
                return true;
            }

            return false;
        }

        public bool TryNearTouch(Vector3 tipWorld, float radius, out Vector3 closestWorld, out float localV)
        {
            closestWorld = default;
            localV = 0.5f;
            if (!grabCollider || !grabCollider.enabled || !gameObject.activeInHierarchy)
            {
                return false;
            }

            Vector3 closest = grabCollider.ClosestPoint(tipWorld);
            float dist = Vector3.Distance(closest, tipWorld);
            if (dist <= radius)
            {
                closestWorld = closest;
                localV = ComputeLocalV(closest);
                return true;
            }

            return false;
        }

        /// <summary>
        /// 计算自来源侧起算的物理圆心角（0° = 来源侧平铺，90° = 竖立于书脊，180° = 落至对侧）。
        /// 结合“书页弧面平面交点横移 arccos(x/R)”与近手抬起高度（atan2）以兼顾远取平顺与近捏直觉。
        /// </summary>
        public float ComputeTurnAngleFromHand(
            Ray smoothedWorldRay,
            Vector3 nearTipWorld,
            bool isNearGrab,
            float grabStartLocalX)
        {
            if (!book)
            {
                return 0f;
            }

            Transform bt = book.transform;
            float effectiveRadius = Mathf.Clamp(
                Mathf.Abs(grabStartLocalX),
                book.PageWidth * 0.32f,
                book.PageWidth + book.SpineHalfGap);

            float stackTopY = side == LoreBookSide.Right ? book.RightStackTopY : book.LeftStackTopY;
            Vector3 cursorLocal;

            if (isNearGrab)
            {
                cursorLocal = bt.InverseTransformPoint(nearTipWorld);
            }
            else
            {
                Vector3 localOrigin = bt.InverseTransformPoint(smoothedWorldRay.origin);
                Vector3 localDir = bt.InverseTransformDirection(smoothedWorldRay.direction);
                if (localDir.sqrMagnitude < 1e-6f)
                {
                    return book.CurrentTurnAngleDeg;
                }
                localDir.Normalize();

                float planeY = stackTopY + 0.01f;
                if (Mathf.Abs(localDir.y) > 0.06f)
                {
                    float t = (planeY - localOrigin.y) / localDir.y;
                    if (t > 0.02f && t < 8.0f)
                    {
                        cursorLocal = localOrigin + localDir * t;
                    }
                    else
                    {
                        cursorLocal = localOrigin + localDir * 0.6f;
                    }
                }
                else
                {
                    // 射线近似平行书页时沿射线前推到书中心深度
                    float t = Mathf.Clamp(-localOrigin.z / Mathf.Max(0.05f, Mathf.Abs(localDir.z)), 0.1f, 2.5f);
                    cursorLocal = localOrigin + localDir * t;
                }
            }

            // 对 Right 侧：+X 为 0°，-X 为 180°；对 Left 侧：-X 为 0°，+X 为 180°
            float signedX = side == LoreBookSide.Right ? cursorLocal.x : -cursorLocal.x;
            float normalizedCos = Mathf.Clamp(signedX / Mathf.Max(0.05f, effectiveRadius), -1f, 1f);
            float sweepAngle = Mathf.Acos(normalizedCos) * Mathf.Rad2Deg;

            if (isNearGrab)
            {
                float dy = cursorLocal.y - stackTopY;
                if (dy > 0.02f)
                {
                    float polarAngle = Mathf.Atan2(dy, signedX) * Mathf.Rad2Deg;
                    if (polarAngle < 0f) polarAngle += 360f;
                    polarAngle = Mathf.Clamp(polarAngle, 0f, 180f);
                    float blend = Mathf.Clamp01((dy - 0.02f) / 0.08f);
                    sweepAngle = Mathf.Lerp(sweepAngle, polarAngle, blend * 0.65f);
                }
            }

            return Mathf.Clamp(sweepAngle, 0f, 180f);
        }

        public float ComputeLocalV(Vector3 worldPoint)
        {
            if (!book)
            {
                return 0.5f;
            }
            Vector3 local = book.transform.InverseTransformPoint(worldPoint);
            float h = Mathf.Max(0.05f, book.PageHeight);
            return Mathf.Clamp01((local.z / h) + 0.5f);
        }

        public void SetHoverVisual(bool hovered)
        {
            if (isHovered == hovered)
            {
                return;
            }
            isHovered = hovered;
            ApplyVisualState();
        }

        /// <summary>
        /// 控制首张吸附边的视觉高亮：只有当对侧翻页圆心角 > 90° 时 armed 为 true。
        /// </summary>
        public void SetSnapVisual(bool armed, float progress01)
        {
            float clamped = Mathf.Clamp01(progress01);
            if (isSnapArmed == armed && Mathf.Abs(snapIntensity - clamped) < 0.02f)
            {
                return;
            }
            isSnapArmed = armed;
            snapIntensity = clamped;
            ApplyVisualState();
        }

        private void ApplyVisualState()
        {
            if (!snapEdgeVisual)
            {
                return;
            }

            if (!snapMaterialInstance)
            {
                snapMaterialInstance = snapEdgeVisual.material;
            }

            if (isSnapArmed)
            {
                Color snapGlow = Color.Lerp(
                    new Color(0.898f, 0.737f, 0.388f, 0.92f),
                    new Color(0.271f, 0.850f, 0.660f, 1.0f),
                    snapIntensity);
                snapEdgeVisual.enabled = true;
                SetMatColor(snapMaterialInstance, snapGlow);
            }
            else if (isHovered && CanGrabNow)
            {
                snapEdgeVisual.enabled = true;
                SetMatColor(snapMaterialInstance, new Color(baseAccentColor.r, baseAccentColor.g, baseAccentColor.b, 0.85f));
            }
            else
            {
                // 待机状态保持细微金属首张嵌边，提示可抓位置
                snapEdgeVisual.enabled = true;
                SetMatColor(snapMaterialInstance, new Color(baseAccentColor.r, baseAccentColor.g, baseAccentColor.b, 0.28f));
            }
        }

        private static void SetMatColor(Material mat, Color c)
        {
            if (!mat) return;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);
        }

        private void OnDestroy()
        {
            if (snapMaterialInstance)
            {
                Destroy(snapMaterialInstance);
                snapMaterialInstance = null;
            }
        }
    }
}
