using HarmonyLib;
using Scripts.OutGame.SongSelect;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace NijiiroScoreMod;

internal static class SongCardRanks
{
    private static readonly Dictionary<int, Image> badges = new();
    private static UiSongCenterButton? card;
    private static MusicDataInterface.MusicInfoAccesser? song;
    private static bool warned;

    [HarmonyPatch(typeof(UiSongCenterButton), nameof(UiSongCenterButton.Setup))]
    private static class SetupCard
    {
        [HarmonyPostfix, HarmonyPriority(Priority.Last)]
        private static void Postfix(UiSongCenterButton __instance, MusicDataInterface.MusicInfoAccesser? __0,
            bool __2)
        {
            if (SceneManager.GetActiveScene().name != "SongSelect")
                return;

            if (card != __instance)
                Clear();

            card = __instance;
            song = __2 ? null : __0;
            Refresh();
        }
    }

    [HarmonyPatch(typeof(UiSongCenterButton), nameof(UiSongCenterButton.UpdateRandom))]
    private static class UpdateRoulette
    {
        private static void Postfix(UiSongCenterButton __instance)
        {
            if (card != __instance)
                return;

            song = null;
            Refresh();
        }
    }

    internal static void Refresh()
    {
        if (card is not { WasCollected: false } view || !view ||
            SceneManager.GetActiveScene().handle != view.gameObject.scene.handle)
            return;

        // The center card and its difficulty panels are reused as the selection scrolls.
        foreach (var badge in badges.Values)
        {
            if (badge)
                badge.enabled = false;
        }

        try
        {
            var plugin = Plugin.Instance;
            var playData = TaikoSingletonMonoBehaviour<CommonObjects>.Instance?.MyDataManager?.PlayData;
            // The space below the first crown is used by the second player in local 2P.
            if (!plugin.IsNijiiroSelected || view.IsRandom || view.ensoType != EnsoData.EnsoType.Normal ||
                playData?.IsLocal2PActive == true ||
                song is not { WasCollected: false, Stars: { } stars } selected ||
                view.difficulties is not { } panels)
                return;

            string songId = selected.Id;
            foreach (var panel in panels)
            {
                if (!panel)
                    continue;

                var level = panel.difficulty;
                if (level is < EnsoData.EnsoLevelType.Easy or > EnsoData.EnsoLevelType.Ura ||
                    (int)level >= stars.Length || stars[(int)level] <= 0)
                    continue;

                var best = plugin.Records.GetValueOrDefault(ChartDifficulty.Key(songId, level));
                if (best is null)
                    continue;

                var sprite = plugin.Badges.GetBadge(ScoreRanks.GetRank(best.Score, best.RankReferenceScore ?? 0));
                if (sprite && panel.diffCrowns is { Length: > 0 } crowns && crowns[0])
                    ShowBadge(crowns[0].rectTransform, sprite!);
            }
        }
        catch (Exception error)
        {
            if (!warned)
                Plugin.Instance.Log.LogWarning($"Could not show the song card's Nijiiro ranks: {error}");
            warned = true;
        }
    }

    private static void ShowBadge(RectTransform crown, Sprite sprite)
    {
        int key = crown.GetInstanceID();
        var parent = crown.parent;
        if (!badges.TryGetValue(key, out var badge) || !badge)
        {
            badge = new GameObject("NijiiroSongCardRank").AddComponent<Image>();
            badge.rectTransform.SetParent(parent, false);
            badge.preserveAspect = true;
            badge.raycastTarget = false;
            badges[key] = badge;
        }

        // Keep the badge a sibling so a rank can show even when the crown is hidden.
        var rect = badge.rectTransform;
        var bounds = crown.rect;
        rect.anchorMin = rect.anchorMax = crown.anchorMin;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = bounds.size;
        rect.localScale = crown.localScale;
        var centerBelowCrown = new Vector2(bounds.center.x, bounds.center.y - bounds.height);
        rect.localPosition = parent.InverseTransformPoint(crown.TransformPoint(centerBelowCrown));
        badge.sprite = sprite;
        badge.enabled = true;
    }

    internal static void Clear()
    {
        foreach (var badge in badges.Values)
        {
            if (badge)
            {
                badge.enabled = false;
                Object.Destroy(badge.gameObject);
            }
        }
        badges.Clear();
        card = null;
        song = null;
    }
}
