using HarmonyLib;
using Scripts.OutGame.SongSelect;
using Scripts.UserData;

namespace NijiiroScoreMod;

internal static class SharedCrowns
{
    [HarmonyPatch(typeof(SongSelectSceneUiController), nameof(SongSelectSceneUiController.Setup))]
    private static class ImportLegacyCrowns
    {
        private static void Prefix()
        {
            var plugin = Plugin.Instance;
            try
            {
                var common = TaikoSingletonMonoBehaviour<CommonObjects>.Instance;
                var save = common?.SaveData;
                var music = common?.MyDataManager?.MusicData;
                if (save?.Data?.MusicsData is null || music is null || !save.allowSave)
                    return;

                var slots = IndexSavedSongs(music);
                int upgraded = 0;
                foreach (var (key, entry) in plugin.Records)
                {
                    if (entry.Crown is not (>= DataConst.CrownType.Silver and <= DataConst.CrownType.Rainbow) ||
                        !TryParseKey(key, out var id, out var level))
                        continue;

                    var song = ResolveSlot(slots, id, level);
                    if (song is not null && NativeCrownSync.TryUpdate(song.UniqueId, level, entry.Crown.Value, out _))
                        upgraded++;
                }

                if (upgraded > 0)
                {
                    save.Save();
                    plugin.Log.LogInfo($"Imported {upgraded} legacy Nijiiro crowns into shared RF records.");
                }
            }
            catch (Exception error)
            {
                plugin.Log.LogWarning($"Could not import legacy Nijiiro crowns: {error}");
            }
        }
    }

    internal static bool TryParseKey(string key, out string id, out EnsoData.EnsoLevelType level)
    {
        int split = key.LastIndexOf('/');
        id = split > 0 ? key[..split] : string.Empty;
        level = EnsoData.EnsoLevelType.Num;
        return split > 0 && ChartDifficulty.TryParse(key[(split + 1)..], out level) &&
            level is >= EnsoData.EnsoLevelType.Easy and <= EnsoData.EnsoLevelType.Ura;
    }

    internal static ILookup<string, MusicDataInterface.MusicInfoAccesser> IndexSavedSongs(MusicDataInterface? music)
    {
        var songs = music?.MusicInfoAccesserList;
        var relevant = new HashSet<string>(StringComparer.Ordinal);
        foreach (string key in Plugin.Instance.Records.Keys)
        {
            if (TryParseKey(key, out var id, out _))
                relevant.Add(id);
        }
        var matches = new List<MusicDataInterface.MusicInfoAccesser>();
        if (songs is not null)
        {
            foreach (var song in songs)
            {
                if (song is { Debug: false } && relevant.Contains(song.Id))
                    matches.Add(song);
            }
        }
        return matches.ToLookup(song => song.Id, StringComparer.Ordinal);
    }

    internal static MusicDataInterface.MusicInfoAccesser? ResolveSlot(
        ILookup<string, MusicDataInterface.MusicInfoAccesser> slots, string id, EnsoData.EnsoLevelType level)
    {
        var candidates = slots[id].DistinctBy(song => song.UniqueId).ToArray();
        if (candidates.Length <= 1)
            return candidates.FirstOrDefault();

        // Legacy keys contain the song ID alone. Prefer the only played slot, then the only default slot.
        var played = candidates.Where(song =>
            MusicDataUtility.GetNormalRecordInfo(0, song.UniqueId, level, out var record) && record.playCount > 0)
            .ToArray();
        if (played.Length == 1)
            return played[0];

        var defaults = (played.Length == 0 ? candidates : played).Where(song => song.IsDefault).ToArray();
        return defaults.Length == 1 ? defaults[0] : null;
    }
}
