using HarmonyLib;
using Il2CppInterop.Runtime.Attributes;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace NijiiroScoreMod;

internal static class ResultRankLayout
{
    private static ResultRankLayoutWatcher? watcher;
    private static RankBadges? badges;
    private static bool warned;

    internal static void Install(Plugin plugin)
    {
        try
        {
            watcher = plugin.AddComponent<ResultRankLayoutWatcher>();
            watcher.enabled = false;
            badges = new RankBadges(plugin.Log);
        }
        catch (Exception error)
        {
            Release();
            Warn(error);
        }
    }

    internal static void Release()
    {
        if (watcher != null)
        {
            watcher.Clear();
            Object.Destroy(watcher);
        }
        watcher = null;
        badges?.Dispose();
        badges = null;
    }

    internal static void Warn(Exception error)
    {
        if (!warned)
            Plugin.Instance.Log.LogWarning($"Could not show the solo result rank layout: {error}");
        warned = true;
    }

    private static void Show(ResultPlayer player, bool reveal = false)
    {
        if (watcher == null || badges is null)
            return;
        try
        {
            int rank = Plugin.Instance.GetResultRank(player);
            if (rank < 0)
                return;
            watcher.Show(player, badges.GetBadge(rank), reveal);
        }
        catch (Exception error)
        {
            watcher.Clear(player);
            Warn(error);
        }
    }

    [HarmonyPatch(typeof(ResultPlayer), nameof(ResultPlayer.DisplayCrown))]
    private static class CrownPatch
    {
        [HarmonyPostfix, HarmonyPriority(Priority.Last)]
        private static void Postfix(ResultPlayer __instance) => Show(__instance, reveal: true);
    }

    [HarmonyPatch(typeof(ResultPlayer), nameof(ResultPlayer.DisplayScore), typeof(int), typeof(bool))]
    private static class ScorePatch
    {
        [HarmonyPostfix, HarmonyPriority(Priority.Last)]
        private static void Postfix(ResultPlayer __instance) => Show(__instance);
    }

    [HarmonyPatch(typeof(ResultPlayer), nameof(ResultPlayer.SkipDispResult))]
    private static class SkipPatch
    {
        [HarmonyPostfix, HarmonyPriority(Priority.Last)]
        private static void Postfix(ResultPlayer __instance) => Show(__instance, reveal: true);
    }

    [HarmonyPatch]
    private static class ResetPatch
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(ResultPlayer), nameof(ResultPlayer.DisplayMain));
            yield return AccessTools.Method(typeof(ResultPlayer), nameof(ResultPlayer.DisableMain));
            yield return AccessTools.Method(typeof(ResultPlayer), nameof(ResultPlayer.OnDestroy));
        }

        [HarmonyPrefix]
        private static void Prefix(ResultPlayer __instance) => watcher?.Clear(__instance);
    }
}

public sealed class ResultRankLayoutWatcher : MonoBehaviour
{
    private const float CrownScale = 0.60f;
    private const float CrownShift = 50f;
    private const float IconDrop = 17f;
    private const float ExtraLabelDrop = 24f;
    private const float BadgeOffset = -45f;
    private const float BadgeDrop = 2f;
    private const float BadgeSize = 102f;

    private ResultPlayer? player;
    private Transform? crown;
    private RectTransform? canvasRect;
    private Image? badge;
    private Placement[] placements = Array.Empty<Placement>();
    private bool followsCrown;
    private bool crownRevealed;
    private Image[] crownImages = Array.Empty<Image>();
    private SpriteRenderer[] crownSprites = Array.Empty<SpriteRenderer>();

    public ResultRankLayoutWatcher(IntPtr ptr) : base(ptr) { }

    [HideFromIl2Cpp]
    internal void Show(ResultPlayer result, Sprite? sprite, bool reveal)
    {
        if (player != result)
        {
            Clear();
            var main = result.resultMain?.transform;
            var icon = result.crownIcon?.transform;
            var effect = result.crownEffect?.transform;
            if (!main || !icon || !effect)
                return;
            var canvas = main!.GetComponentInParent<Canvas>()?.rootCanvas;
            if (!canvas || canvas!.transform.TryCast<RectTransform>() is not { } root)
                return;

            crown = icon;
            canvasRect = root;
            player = result;
            var targets = new Dictionary<int, Placement>();
            Add(icon, CrownScale);
            Add(effect, CrownScale);
            Add(result.textCrownDondaFull?.rectTransform, 1f, isLabel: true);
            Add(result.uiTextCrownDondaFull?.rectTransform, 1f, isLabel: true);
            Add(result.textCrownBlack?.rectTransform, 1f, isLabel: true);
            Add(result.uiTextCrownBlack?.rectTransform, 1f, isLabel: true);
            Add(result.textCrownWhite?.rectTransform, 1f, isLabel: true);
            Add(result.uiTextCrownWhite?.rectTransform, 1f, isLabel: true);
            placements = targets.Values.OrderBy(placement => placement.Depth).ToArray();
            foreach (var placement in placements)
            {
                var ancestor = placements.LastOrDefault(candidate =>
                    candidate != placement && placement.Target.IsChildOf(candidate.Target));
                placement.ParentScale = ancestor?.Scale ?? 1f;
            }

            badge = new GameObject("TaikoResultScoreRankBadge").AddComponent<Image>();
            var results = result.localResults?.ensoPlayerResult;
            followsCrown = results is not null && results.Count > 0 &&
                results[0].crown is >= DataConst.CrownType.Silver and <= DataConst.CrownType.Rainbow;
            if (followsCrown)
            {
                crownImages = icon!.GetComponentsInChildren<Image>(true).ToArray();
                crownSprites = icon.GetComponentsInChildren<SpriteRenderer>(true).ToArray();
            }
            // Share the Crown group's animated visibility and opacity when there is a crown.
            var crownMain = result.crownMain?.transform;
            var badgeParent = followsCrown && crownMain && icon!.IsChildOf(crownMain)
                ? crownMain : main;
            badge.rectTransform.SetParent(badgeParent, false);
            badge.preserveAspect = true;
            badge.raycastTarget = false;
            enabled = true;

            void Add(Transform? target, float scale, bool isLabel = false)
            {
                if (target && target != main && !main!.IsChildOf(target!))
                    targets.TryAdd(target!.GetInstanceID(), new Placement(target, scale, isLabel));
            }
        }
        crownRevealed |= reveal;
        if (badge != null)
        {
            badge.sprite = sprite;
            badge.enabled = false;
        }
    }

    public void Update()
    {
        // Restore the last offsets before the game's Animator evaluates this frame.
        foreach (var placement in placements)
            placement.Restore();
    }

    public void LateUpdate()
    {
        try
        {
            if (!player || !crown || !canvasRect || !badge)
            {
                Clear();
                return;
            }
            if (!player!.isActiveAndEnabled || !badge!.gameObject.activeInHierarchy)
            {
                badge!.enabled = false;
                return;
            }

            var canvas = canvasRect!;
            float unit = canvas.rect.height / 1080f;
            if (unit <= 0f)
                return;
            var center = crown!.position;
            if (crown.TryCast<RectTransform>() is { } rect)
                center = rect.TransformPoint(rect.rect.center);
            var iconDrop = canvas.TransformVector(Vector3.down * (IconDrop * unit));
            var shift = canvas.TransformVector(Vector3.right * (CrownShift * unit)) + iconDrop;
            var labelShift = shift + canvas.TransformVector(Vector3.down * (ExtraLabelDrop * unit));

            foreach (var placement in placements)
                placement.Capture();

            var badgeRect = badge!.rectTransform;
            var badgeOffset = new Vector3(BadgeOffset, -(IconDrop + BadgeDrop), 0f);
            var badgeCenter = center + canvas.TransformVector(badgeOffset * unit);
            var parent = badgeRect.parent;
            var badgeSize = Vector2.one * (BadgeSize * unit);
            if (followsCrown)
            {
                // Read the native pose before applying the mod's crown layout.
                var main = player.resultMain.transform;
                badgeSize.x *= main.InverseTransformVector(crown.TransformVector(Vector3.right)).magnitude;
                badgeSize.y *= main.InverseTransformVector(crown.TransformVector(Vector3.up)).magnitude;
            }
            float width = parent.InverseTransformVector(canvas.TransformVector(Vector3.right * badgeSize.x)).magnitude;
            float height = parent.InverseTransformVector(canvas.TransformVector(Vector3.up * badgeSize.y)).magnitude;
            foreach (var placement in placements)
                if (!placement.IsLabel)
                    placement.Apply(center, shift);

            var crownCenter = crown.TryCast<RectTransform>() is { } crownRect
                ? crownRect.TransformPoint(crownRect.rect.center) : crown.position;
            var labelCenter = (badgeCenter + crownCenter) * 0.5f;
            foreach (var placement in placements)
                if (placement.IsLabel)
                    placement.Apply(center, labelShift, canvas, labelCenter);

            var color = badge.color;
            color.a = followsCrown ? CrownOpacity() : 1f;
            badge.color = color;
            badge.enabled = badge.sprite != null && (!followsCrown || crownRevealed);
            badgeRect.sizeDelta = new Vector2(width, height);
            badgeRect.position = badgeCenter;
        }
        catch (Exception error)
        {
            Clear();
            ResultRankLayout.Warn(error);
        }
    }

    private float CrownOpacity()
    {
        if (crownImages.Length == 0 && crownSprites.Length == 0)
            return 1f;
        float opacity = 0f;
        foreach (var image in crownImages)
            if (image && image.gameObject.activeInHierarchy && image.enabled)
                opacity = Mathf.Max(opacity, image.color.a * image.canvasRenderer.GetAlpha());
        foreach (var sprite in crownSprites)
            if (sprite && sprite.gameObject.activeInHierarchy && sprite.enabled)
                opacity = Mathf.Max(opacity, sprite.color.a);
        return opacity;
    }

    [HideFromIl2Cpp]
    internal void Clear(ResultPlayer? result = null)
    {
        if (result is not null && player != result)
            return;
        Update();
        if (badge != null)
        {
            badge.enabled = false;
            Object.Destroy(badge.gameObject);
        }
        badge = null;
        player = null;
        crown = null;
        canvasRect = null;
        placements = Array.Empty<Placement>();
        followsCrown = crownRevealed = false;
        crownImages = Array.Empty<Image>();
        crownSprites = Array.Empty<SpriteRenderer>();
        enabled = false;
    }

    private sealed class Placement
    {
        internal Transform Target { get; }
        internal float Scale { get; }
        internal bool IsLabel { get; }
        internal float ParentScale { get; set; } = 1f;
        internal int Depth { get; }

        private Vector3 localPosition;
        private Vector3 localScale;
        private Vector3 originalPosition;
        private Vector3 appliedPosition;
        private Vector3 appliedScale;
        private bool applied;
        private readonly TMPro.TMP_Text? label;

        internal Placement(Transform target, float scale, bool isLabel)
        {
            Target = target;
            Scale = scale;
            IsLabel = isLabel;
            if (isLabel)
                label = target.GetComponent<TMPro.TMP_Text>();
            for (var parent = target.parent; parent != null; parent = parent.parent)
                Depth++;
        }

        internal void Capture()
        {
            if (!Target)
                return;
            localPosition = Target.localPosition;
            localScale = Target.localScale;
            originalPosition = Target.position;
        }

        internal void Apply(Vector3 center, Vector3 shift, RectTransform? canvas = null, Vector3 labelCenter = default)
        {
            if (!Target)
                return;
            Target.localScale = localScale * (Scale / ParentScale);
            Target.position = center + (originalPosition - center) * Scale + shift;
            if (IsLabel && canvas && Target.TryCast<RectTransform>() is { } rect)
            {
                Vector3 localCenter = rect.rect.center;
                if (label && label!.textBounds.size.x > 0f)
                    localCenter = label.textBounds.center;
                float dx = canvas!.InverseTransformPoint(labelCenter).x -
                    canvas.InverseTransformPoint(rect.TransformPoint(localCenter)).x;
                Target.position += canvas.TransformVector(Vector3.right * dx);
            }
            appliedPosition = Target.localPosition;
            appliedScale = Target.localScale;
            applied = true;
        }

        internal void Restore()
        {
            if (!applied || !Target)
                return;
            if (Target.localPosition == appliedPosition)
                Target.localPosition = localPosition;
            if (Target.localScale == appliedScale)
                Target.localScale = localScale;
            applied = false;
        }
    }
}
