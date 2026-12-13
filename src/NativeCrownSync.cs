using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace NijiiroScoreMod;

internal static class NativeCrownSync
{
    internal static bool TryUpdate(int songUid, EnsoData.EnsoLevelType level, DataConst.CrownType earned,
        out DataConst.CrownType previous)
    {
        previous = DataConst.CrownType.None;
        if (songUid < 0 || !IsEligible(level, earned))
            return false;

        // This is the live P1 array used by RF and extended by TekaTeka for its TJA saves.
        var data = TaikoSingletonMonoBehaviour<CommonObjects>.Instance?.SaveData?.Data?.MusicsData;
        var songs = data?.Datas;
        if (songs is null || songUid >= songs.Count)
            return false;
        var song = songs[songUid];
        var entriesByMode = song?.normalRecordInfo;
        if (entriesByMode is null || entriesByMode.Count == 0)
            return false;
        // RF's MusicInfoEx.UpdateNormalRecordInfo reads the first (ordinary play) row.
        var entries = entriesByMode[0];
        return TryUpdateArray(entries, level, earned, out previous);
    }

    internal static unsafe bool TryUpdateArray(Il2CppStructArray<EnsoRecordInfo>? records,
        EnsoData.EnsoLevelType level, DataConst.CrownType earned, out DataConst.CrownType previous)
    {
        previous = DataConst.CrownType.None;
        int index = (int)level;
        if (records is null || !IsEligible(level, earned) || index >= records.Length)
            return false;

        IntPtr array = records.Pointer;
        int stride = IL2CPP.il2cpp_array_element_size(IL2CPP.il2cpp_object_get_class(array));
        // Interop's generic indexer advances by sizeof(EnsoRecordInfo), which omits native tail padding.
        if (stride != (sizeof(EnsoRecordInfo) + 3 & ~3))
            throw new InvalidDataException($"Unexpected RF record array stride: {stride}.");

        return TryMergeRow((byte*)array + 4 * IntPtr.Size, stride, level, earned, out previous);
    }

    internal static unsafe bool TryMergeRow(byte* first, int stride, EnsoData.EnsoLevelType level,
        DataConst.CrownType earned, out DataConst.CrownType previous)
    {
        ref var record = ref *(EnsoRecordInfo*)(first + (int)level * stride);
        previous = record.crown;
        return TryMerge(ref record, level, earned);
    }

    internal static bool TryMerge(ref EnsoRecordInfo record, EnsoData.EnsoLevelType level, DataConst.CrownType earned)
    {
        if (!IsEligible(level, earned) || record.crown >= earned)
            return false;

        record.crown = earned;
        record.cleared = true;
        if (earned == DataConst.CrownType.Rainbow)
            record.allGood = true;
        return true;
    }

    private static bool IsEligible(EnsoData.EnsoLevelType level, DataConst.CrownType earned) =>
        level is >= EnsoData.EnsoLevelType.Easy and <= EnsoData.EnsoLevelType.Ura &&
        earned is >= DataConst.CrownType.Silver and <= DataConst.CrownType.Rainbow;
}
