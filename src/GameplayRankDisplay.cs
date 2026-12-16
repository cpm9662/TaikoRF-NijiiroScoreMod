using UnityEngine;
using UnityEngine.UI;

namespace NijiiroScoreMod;

internal sealed class GameplayRankDisplay : IDisposable
{
    private const float Fade = 0.2f, Bounce = 0.1f, Hold = 3f;
    private static readonly Vector2 Anchor = new(180, -145);
    private readonly RankBadges badges;
    private RectTransform? layout;
    private Image? icon;
    private int lastRank = -1;
    private float elapsed;

    internal GameplayRankDisplay(RankBadges badges) => this.badges = badges;

    internal void Update(EnsoGraphicManager graphics, int score, int reference)
    {
        int rank = ScoreRanks.GetRank(score, reference);
        if (rank > lastRank)
        {
            var badge = badges.GetBadge(rank);
            if (badge == null)
                return;
            if (icon == null && !TryCreateIcon(graphics))
                return;
            lastRank = rank;
            icon!.sprite = badge;
            icon.enabled = true;
            elapsed = 0;
        }

        if (icon == null || !icon.enabled)
            return;
        const float total = Fade + Bounce + Hold + Fade;
        float fadeIn = Mathf.Clamp01(elapsed / Fade);
        float fadeOut = Mathf.Clamp01((elapsed - (total - Fade)) / Fade);
        float bump = Mathf.Clamp01(1f - Mathf.Abs(elapsed - Fade - Bounce / 2) / (Bounce / 2));
        icon.color = new Color(1, 1, 1, fadeIn * (1 - fadeOut));
        var rect = icon.rectTransform;
        rect.localScale = Vector3.one * (1 + 0.05f * bump);
        var canvas = layout!;
        float unit = canvas.rect.height / 1080f;
        var offset = Anchor + Vector2.up * (20 * (1 - fadeIn + fadeOut));
        rect.position = canvas.TransformPoint(new Vector2(canvas.rect.xMin, canvas.rect.yMax) + offset * unit);
        var parent = rect.parent;
        var width = parent.InverseTransformVector(canvas.TransformVector(Vector3.right * (215f * unit))).magnitude;
        var height = parent.InverseTransformVector(canvas.TransformVector(Vector3.up * (215f * unit))).magnitude;
        rect.sizeDelta = new Vector2(width, height);
        elapsed += Time.deltaTime;
        if (elapsed >= total)
            icon.enabled = false;
    }

    private bool TryCreateIcon(EnsoGraphicManager graphics)
    {
        var canvas = graphics.canvas;
        if (graphics.partsObjects is { } parts)
        {
            foreach (var part in parts)
            {
                if (part?.TryCast<GoGoEffect>() is not { } effect)
                    continue;
                var effectCanvas = (effect.anim?.transform ?? effect.transform)
                    .GetComponentsInParent<Canvas>(true)
                    .FirstOrDefault(parent => parent.isRootCanvas || parent.overrideSorting);
                if (effectCanvas)
                {
                    canvas = effectCanvas;
                    break;
                }
            }
        }
        if (canvas == null)
            return false;

        if (canvas.rootCanvas.transform.TryCast<RectTransform>() is not { } rootRect)
            return false;
        layout = rootRect;
        icon = new GameObject("NijiiroGameplayRank").AddComponent<Image>();
        var rect = icon.rectTransform;
        // Draw after Go-Go in its own sorting canvas, under the game's pause canvas.
        rect.SetParent(canvas.transform, false);
        rect.SetAsLastSibling();
        rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
        rect.pivot = new Vector2(0.5f, 0.5f);
        icon.preserveAspect = true;
        icon.raycastTarget = false;
        return true;
    }

    public void Dispose()
    {
        if (icon != null)
        {
            icon.enabled = false;
            UnityEngine.Object.Destroy(icon.gameObject);
        }
        layout = null;
        icon = null;
    }
}
