using Scripts.UserData;

namespace NijiiroScoreMod;

internal static class RecordAggregator
{
    private static readonly int[] DashboardIndexByRank = { 6, 5, 4, 1, 2, 3, 0 };
    private static readonly EnsoData.EnsoLevelType[] TrackedLevels =
    {
        ChartDifficulty.Oni,
        EnsoData.EnsoLevelType.Ura
    };

    public static RecordSnapshot Build(int songUidLimit, string sceneName)
    {
        var snapshot = new RecordSnapshot
        {
            RefreshedAtLocal = DateTimeOffset.Now,
            Scene = sceneName,
            SongUidLimit = songUidLimit
        };
        var music = TaikoSingletonMonoBehaviour<DataManager>.Instance?.MusicData;
        var slots = SharedCrowns.IndexSavedSongs(music);
        var crowns = ReadNativeCrowns(songUidLimit);
        foreach (var (key, entry) in Plugin.Instance.Records)
        {
            if (!SharedCrowns.TryParseKey(key, out var id, out var level) ||
                level is not (ChartDifficulty.Oni or EnsoData.EnsoLevelType.Ura))
                continue;

            var song = SharedCrowns.ResolveSlot(slots, id, level);
            int uid = song?.UniqueId ?? -1;
            var crown = crowns.Remove((uid, level), out var shared) ? shared : DataConst.CrownType.None;
            AddChart(snapshot, uid, id, Title(song), level, crown, entry);
        }

        foreach (var ((uid, level), crown) in crowns)
        {
            var song = music?.GetInfoByUniqueId(uid);
            AddChart(snapshot, uid, song?.Id ?? string.Empty, Title(song), level, crown, null);
        }

        snapshot.ChartRecords = snapshot.Records.Count;
        snapshot.Records.Sort((a, b) => a.SongUid != b.SongUid ? a.SongUid.CompareTo(b.SongUid)
            : string.CompareOrdinal(a.SongId + "/" + a.Difficulty, b.SongId + "/" + b.Difficulty));
        return snapshot;
    }

    private static Dictionary<(int, EnsoData.EnsoLevelType), DataConst.CrownType> ReadNativeCrowns(int songUidLimit)
    {
        var crowns = new Dictionary<(int, EnsoData.EnsoLevelType), DataConst.CrownType>();
        int read = 0, withScores = 0, failed = 0;
        Exception? firstFailure = null;

        for (int uid = 0; uid < songUidLimit; uid++)
        {
            foreach (var level in TrackedLevels)
            {
                EnsoRecordInfo record;
                try
                {
                    // UiSongButton.SetCrown reads the live profile through this P1 accessor.
                    if (!MusicDataUtility.GetNormalRecordInfo(0, uid, level, out record))
                        continue;
                    read++;
                }
                catch (Exception error)
                {
                    firstFailure ??= error;
                    failed++;
                    continue;
                }

                if (record.normalHiScore.score > 0 || record.shinuchiHiScore.score > 0)
                    withScores++;
                var crown = record.crown;
                if (record.allGood)
                    crown = DataConst.CrownType.Rainbow;
                else if (record.cleared && crown < DataConst.CrownType.Silver)
                    crown = DataConst.CrownType.Silver;
                if (crown is >= DataConst.CrownType.Silver and <= DataConst.CrownType.Rainbow)
                    crowns.Add((uid, level), crown);
            }
        }
        Plugin.Instance.Log.LogInfo($"P1 crown scan: {crowns.Count} crowned charts from {read} readable " +
            $"Oni/Ura records ({withScores} with RF scores) across {songUidLimit} song slots, {failed} lookup errors.");
        if (firstFailure is not null)
            Plugin.Instance.Log.LogWarning($"First P1 crown lookup error: {firstFailure.Message}");
        return crowns;
    }

    private static void AddChart(RecordSnapshot snapshot, int uid, string id, string? title,
        EnsoData.EnsoLevelType level, DataConst.CrownType crown, Plugin.BestScore? entry)
    {
        int score = entry?.Score ?? 0;
        int? reference = entry?.RankReferenceScore;
        int rank = ScoreRanks.GetRank(score, reference ?? 0);
        if (rank >= 0)
            snapshot.ScoreRanks[DashboardIndexByRank[rank]]++;
        else if (score > 0 && reference.GetValueOrDefault() <= 0)
            snapshot.UnrankedMissingMetadata++;

        var totals = level == ChartDifficulty.Oni ? snapshot.Oni : snapshot.Ura;
        bool cleared = crown >= DataConst.CrownType.Silver;
        bool allGood = crown == DataConst.CrownType.Rainbow;
        if (score >= 1_000_000) totals.Score1M++;
        if (cleared) totals.Cleared++;
        switch (crown)
        {
            case DataConst.CrownType.Silver: totals.Silver++; break;
            case DataConst.CrownType.Gold: totals.Gold++; break;
            case DataConst.CrownType.Rainbow: totals.Rainbow++; totals.AllGood++; break;
        }

        snapshot.Records.Add(new ChartRecord
        {
            SongUid = uid,
            SongId = id,
            SongTitle = title ?? id,
            Difficulty = ChartDifficulty.Name(level),
            Score = score,
            NijiiroScore = score,
            RankReferenceScore = reference,
            Rank = reference > 0 ? rank + 1 : null,
            Crown = crown != DataConst.CrownType.None ? crown.ToString() : string.Empty,
            Cleared = cleared,
            AllGood = allGood
        });
    }

    private static string? Title(MusicDataInterface.MusicInfoAccesser? song)
    {
        var names = song?.SongNames;
        if (names is null)
            return null;
        foreach (var language in new[] { DataConst.LanguageType.Korean, DataConst.LanguageType.English, DataConst.LanguageType.Japanese })
            if ((int)language < names.Count && !string.IsNullOrWhiteSpace(names[(int)language]))
                return names[(int)language];
        return null;
    }
}
