using UnityEngine;
using UnityEngine.UI;

namespace NijiiroScoreMod;

internal sealed class GameplayRankDisplay : IDisposable
{
    private const float Fade = 0.2f, Bounce = 0.1f, Hold = 3f;
    private static readonly Vector2 Anchor = new(180, -145);
    private readonly RankBadges badges;
    private GameObject? root;
    private Image? icon;
    private int lastRank = -1;
    private float elapsed;

    internal GameplayRankDisplay(RankBadges badges) => this.badges = badges;

    internal void Update(int score, int reference)
    {
        int rank = ScoreRanks.GetRank(score, reference);
        if (rank > lastRank)
        {
            lastRank = rank;
            var badge = badges.GetBadge(rank);
            if (badge == null)
                return;
            if (icon == null)
                CreateIcon();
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
        icon.rectTransform.localScale = Vector3.one * (1 + 0.05f * bump);
        icon.rectTransform.anchoredPosition = Anchor + Vector2.up * (20 * (1 - fadeIn + fadeOut));
        elapsed += Time.deltaTime;
        if (elapsed >= total)
            icon.enabled = false;
    }

    private void CreateIcon()
    {
        root = new GameObject("NijiiroGameplayRank");
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 31000;
        var scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        var child = new GameObject("RankBadge");
        icon = child.AddComponent<Image>();
        var rect = icon.rectTransform;
        rect.SetParent(root.transform, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(215, 215);
        icon.preserveAspect = true;
        icon.raycastTarget = false;
    }

    public void Dispose()
    {
        if (root != null)
        {
            root.SetActive(false);
            UnityEngine.Object.Destroy(root);
        }
        root = null;
        icon = null;
    }
}
