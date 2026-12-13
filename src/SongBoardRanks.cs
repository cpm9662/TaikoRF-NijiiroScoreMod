using DG.Tweening;
using HarmonyLib;
using Scripts.OutGame.SongSelect;
using Scripts.UserData;
using UnityEngine.SceneManagement;

namespace NijiiroScoreMod;

internal enum SongScoreMode
{
    Normal,
    Shinuchi,
    Nijiiro
}

internal static class SongBoardRanks
{
    private static AllDifficultyScoreBoard? currentBoard;
    private static MusicDataInterface.MusicInfoAccesser? currentSong;
    private static int sceneHandle;
    private static bool warned;

    [HarmonyPatch(typeof(AllDifficultyScoreBoard), nameof(AllDifficultyScoreBoard.Setup))]
    private static class SetupBoard
    {
        [HarmonyPostfix, HarmonyPriority(Priority.Last - 1)]
        private static void Postfix(AllDifficultyScoreBoard __instance, MusicDataInterface.MusicInfoAccesser __0)
        {
            var scene = SceneManager.GetActiveScene();
            if (scene.name != "SongSelect" || __0 is null)
                return;

            currentBoard = __instance;
            currentSong = __0;
            sceneHandle = scene.handle;
            Refresh();
        }
    }

    [HarmonyPatch(typeof(AllDifficultyScoreBoard), nameof(AllDifficultyScoreBoard.TryStartShinuchiSequense))]
    private static class StartSwitch
    {
        [HarmonyPrefix, HarmonyPriority(Priority.First + 1)]
        private static bool Prefix() => SceneManager.GetActiveScene().name != "SongSelect";
    }

    [HarmonyPatch(typeof(AllDifficultyScoreBoard), nameof(AllDifficultyScoreBoard.ResetScoreBoard))]
    private static class ResetBoard
    {
        [HarmonyPostfix]
        private static void Postfix(AllDifficultyScoreBoard __instance)
        {
            if (__instance == currentBoard)
                Clear();
        }
    }

    internal static void Clear()
    {
        currentBoard = null;
        currentSong = null;
    }

    internal static void Refresh(SongScoreMode? savedMode = null)
    {
        var board = currentBoard;
        var song = currentSong;
        if (board is null || board.WasCollected || !board || song is null ||
            SceneManager.GetActiveScene().handle != sceneHandle)
            return;

        try
        {
            var mode = savedMode ?? ReadMode();
            var sequence = board.switchshinuchiSequense;
            if (sequence != null)
            {
                sequence.Kill(complete: false);
                board.switchshinuchiSequense = null;
            }

            var primary = board.scorePanels;
            var alternate = board.scorePanelsShinuchi;
            int count = Math.Min(Math.Max(primary.Count, alternate.Count), (int)EnsoData.EnsoLevelType.Num);
            string songId = song.Id;
            int songUid = song.UniqueId;
            int player = board.playerIndex;
            for (int row = 0; row < count; row++)
            {
                var level = (EnsoData.EnsoLevelType)row;
                var (score, rank) = ReadScore(mode, player, songId, songUid, level);
                if (row < primary.Count && primary[row] is { } panel && panel)
                {
                    panel.SetScore(score);
                    Plugin.Instance.Badges.RefreshPanel(panel, rank);
                }

                // RF can use either panel for a row, depending on whether it has a Shinuchi record.
                if (row < alternate.Count && alternate[row] is { } alternatePanel && alternatePanel)
                    alternatePanel.SetScore(score);
            }

            if (board.isExistSwitchData)
                board.ChangeViewData(mode == SongScoreMode.Shinuchi);
        }
        catch (Exception error)
        {
            if (!warned)
                Plugin.Instance.Log.LogWarning($"Could not pin the My Best score board: {error}");
            warned = true;
        }
    }

    private static SongScoreMode ReadMode()
    {
        if (Plugin.Instance.IsNijiiroSelected)
            return SongScoreMode.Nijiiro;

        var songSelect = TaikoSingletonMonoBehaviour<CommonObjects>.Instance?.SaveData?.Data?.SongSelectData;
        return songSelect?.OptionData.ScoreType == DataConst.OptionOnOff.On
            ? SongScoreMode.Shinuchi
            : SongScoreMode.Normal;
    }

    private static (int Score, int Rank) ReadScore(SongScoreMode mode, int player, string songId, int songUid,
        EnsoData.EnsoLevelType level)
    {
        if (mode == SongScoreMode.Nijiiro)
        {
            var entry = Plugin.Instance.Records.GetValueOrDefault(ChartDifficulty.Key(songId, level));
            int score = entry?.Score ?? 0;
            return (score, ScoreRanks.GetRank(score, entry?.RankReferenceScore ?? 0));
        }

        if (!MusicDataUtility.GetNormalRecordInfo(player, songUid, level, out var record))
            return (0, -1);

        return (mode == SongScoreMode.Shinuchi ? record.shinuchiHiScore.score : record.normalHiScore.score, -1);
    }
}
