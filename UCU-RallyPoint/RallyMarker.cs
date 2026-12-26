using BattleTech;
using BattleTech.UI;
using HBS;
using UnityEngine;

namespace UCU_RallyPoint
{
    /// <summary>
    /// Renders the battlefield rally point ring and center diamond on the terrain using standard LineRenderers
    /// tinted with HBS UI colors so it works cleanly across all render pipelines without external bundles.
    /// </summary>
    internal sealed class RallyMarker
    {
        private const int RingSegments = 64;
        private const float HeightOffset = 1.5f;
        private const float RingWidth = 2.2f;
        private const float CenterWidth = 1.8f;
        private const float CenterRadius = 7.5f;

        private readonly CombatGameState combat;
        private GameObject root;
        private LineRenderer outerRing;
        private LineRenderer innerDiamond;
        private Material lineMaterial;

        private bool hasRenderedState;
        private Vector3 lastCenter;
        private float lastRadius;
        private bool lastPreview;

        internal RallyMarker(CombatGameState combat)
        {
            this.combat = combat;
            Build();
            Hide();
        }

        private void Build()
        {
            Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
            if (shader == null)
            {
                Main.Log.LogWarning("No default line shader found; battlefield rally marker disabled.");
                return;
            }

            root = new GameObject("UCU_RallyPoint_Marker");
            lineMaterial = new Material(shader);

            outerRing = CreateLine("OuterRing", RingWidth, RingSegments);
            innerDiamond = CreateLine("InnerDiamond", CenterWidth, 4);
        }

        private LineRenderer CreateLine(string name, float width, int count)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.loop = true;
            lr.positionCount = count;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.sharedMaterial = lineMaterial;
            return lr;
        }

        internal void Show(Vector3 center, float radius, bool isPreview)
        {
            if (root == null || combat == null || combat.MapMetaData == null) return;
            float clampedRadius = Mathf.Max(12f, radius);
            bool wasActive = root.activeSelf;
            if (!wasActive) root.SetActive(true);

            if (wasActive && hasRenderedState
                && lastPreview == isPreview
                && Mathf.Approximately(lastRadius, clampedRadius)
                && (center - lastCenter).sqrMagnitude < 0.01f)
            {
                return;
            }

            hasRenderedState = true;
            lastCenter = center;
            lastRadius = clampedRadius;
            lastPreview = isPreview;

            Color color = ResolveColor(isPreview);
            outerRing.startColor = outerRing.endColor = color;
            innerDiamond.startColor = innerDiamond.endColor = new Color(color.r, color.g, color.b, Mathf.Min(1f, color.a + 0.15f));

            UpdateRing(outerRing, center, clampedRadius, RingSegments);
            UpdateRing(innerDiamond, center, CenterRadius, 4);
        }

        internal void Hide()
        {
            if (root != null && root.activeSelf)
            {
                root.SetActive(false);
            }
        }

        internal void Destroy()
        {
            if (root != null) UnityEngine.Object.Destroy(root);
            if (lineMaterial != null) UnityEngine.Object.Destroy(lineMaterial);
            root = null;
            outerRing = null;
            innerDiamond = null;
            lineMaterial = null;
            hasRenderedState = false;
        }

        private void UpdateRing(LineRenderer lr, Vector3 center, float radius, int segments)
        {
            MapMetaData meta = combat.MapMetaData;
            float step = Mathf.PI * 2f / segments;
            for (int i = 0; i < segments; i++)
            {
                float angle = i * step;
                var pt = new Vector3(center.x + Mathf.Cos(angle) * radius, center.y, center.z + Mathf.Sin(angle) * radius);
                pt.y = meta.IsWithinBounds(pt) ? meta.GetLerpedHeightAt(pt) + HeightOffset : center.y + HeightOffset;
                lr.SetPosition(i, pt);
            }
        }

        private static Color ResolveColor(bool isPreview)
        {
            if (LazySingletonBehavior<UIManager>.HasInstance && LazySingletonBehavior<UIManager>.Instance.UIColorRefs != null)
            {
                var colors = LazySingletonBehavior<UIManager>.Instance.UIColorRefs;
                Color baseColor = isPreview ? colors.blue : colors.gold;
                return new Color(baseColor.r, baseColor.g, baseColor.b, isPreview ? 0.8f : 0.92f);
            }
            return isPreview ? new Color(0.45f, 0.85f, 1f, 0.8f) : new Color(0.95f, 0.72f, 0.22f, 0.92f);
        }
    }
}
