using HarmonyLib;
using Scripts.OutGame.SongSelect.DiffSetting;
using UnityEngine.SceneManagement;

namespace NijiiroScoreMod;

internal static class DifficultyBest
{
    private static IntPtr modelPointer;
    private static string? songId;
    private static int sceneHandle;
    private static UiDiffSelect1P? currentView;
    private static DiffSelect1P? currentModel;
    private static EnsoData.EnsoLevelType currentLevel;
    private static bool warned;

    [HarmonyPatch(typeof(DiffSelectBase), nameof(DiffSelectBase.SetData))]
    private static class TrackSong
    {
        private static void Prefix(DiffSelectBase __instance, MusicDataInterface.MusicInfoAccesser __0)
        {
            var scene = SceneManager.GetActiveScene();
            if (scene.name != "SongSelect" || __instance.TryCast<DiffSelect1P>() is null)
                return;

            modelPointer = __instance.Pointer;
            songId = __0?.Id;
            sceneHandle = scene.handle;
            currentView = null;
            currentModel = null;
        }
    }

    [HarmonyPatch(typeof(UiDiffSelect1P), nameof(UiDiffSelect1P.SetView))]
    private static class SetDetailView
    {
        private static void Postfix(UiDiffSelect1P __instance, DiffSelect1P __0)
        {
            if (__0.Pointer != modelPointer || sceneHandle != SceneManager.GetActiveScene().handle)
                return;
            var level = __0.GetHightlightedType();
            if (level is >= EnsoData.EnsoLevelType.Easy and <= EnsoData.EnsoLevelType.Ura)
                __instance.UpdateScore(__0, level);
        }
    }

    [HarmonyPatch(typeof(UiDiffSelect1P), nameof(UiDiffSelect1P.UpdateScore))]
    private static class UpdateDetail
    {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(UiDiffSelect1P __instance, DiffSelect1P __0, EnsoData.EnsoLevelType __1)
        {
            if (sceneHandle != SceneManager.GetActiveScene().handle || __0.Pointer != modelPointer ||
                songId is not { } id || __1 is < EnsoData.EnsoLevelType.Easy or > EnsoData.EnsoLevelType.Ura ||
                __instance.scoreBoard is not { } board || !board)
                return;

            currentView = __instance;
            currentModel = __0;
            currentLevel = __1;
            try
            {
                var plugin = Plugin.Instance;
                if (!plugin.IsNijiiroSelected)
                {
                    plugin.Badges.Restore(board.shinuchiIcon);
                    return;
                }

                var best = plugin.Records.GetValueOrDefault(ChartDifficulty.Key(id, __1));
                var display = new HiScoreRecordInfo
                {
                    score = best?.Score ?? 0,
                    excellent = DisplayCount(best?.Ryo),
                    good = DisplayCount(best?.Ka),
                    bad = DisplayCount(best?.Fuka),
                    combo = DisplayCount(best?.MaxCombo),
                    renda = DisplayCount(best?.RollHits)
                };
                int rank = ScoreRanks.GetRank(display.score, best?.RankReferenceScore ?? 0);
                board.SetView(ref display, rank >= 0);
                if (best is { Fuka: null } && board.badCount)
                    board.badCount.text = "-";
                if (best is { MaxCombo: null } && board.maxCombo)
                    board.maxCombo.text = "-";
                plugin.Badges.RefreshDetailIcon(board.shinuchiIcon, rank);
            }
            catch (Exception error)
            {
                if (!warned)
                    Plugin.Instance.Log.LogWarning($"Could not show the Nijiiro difficulty record: {error}");
                warned = true;
            }
        }

        private static short DisplayCount(int? value) => (short)Math.Clamp(value ?? 0, 0, short.MaxValue);
    }

    [HarmonyPatch(typeof(UiDiffSelect1P), nameof(UiDiffSelect1P.Teardown))]
    private static class CloseDetail
    {
        private static void Postfix(UiDiffSelect1P __instance)
        {
            if (currentView == __instance)
            {
                currentView = null;
                currentModel = null;
            }
        }
    }

    internal static void Refresh()
    {
        if (sceneHandle == SceneManager.GetActiveScene().handle &&
            currentView is { WasCollected: false } view && view &&
            currentModel is { WasCollected: false } model)
            view.UpdateScore(model, currentLevel);
    }
}
