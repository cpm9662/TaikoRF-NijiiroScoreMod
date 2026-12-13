namespace NijiiroScoreMod;

internal static class ChartDifficulty
{
    // RF's interop enum retains its original name for this course.
    internal const EnsoData.EnsoLevelType Oni = EnsoData.EnsoLevelType.Mania;
    private const string LegacyOniSuffix = "/Mania";

    internal static string Name(EnsoData.EnsoLevelType level) => level == Oni ? nameof(Oni) : level.ToString();

    internal static string Key(string songId, EnsoData.EnsoLevelType level) => $"{songId}/{Name(level)}";

    internal static bool TryParse(string name, out EnsoData.EnsoLevelType level)
    {
        if (name == nameof(Oni))
        {
            level = Oni;
            return true;
        }
        return Enum.TryParse(name, out level);
    }

    internal static bool NormalizeKeys<T>(Dictionary<string, T> entries, Func<T, T, T> merge)
    {
        var legacyKeys = entries.Keys.Where(key => key.EndsWith(LegacyOniSuffix, StringComparison.Ordinal)).ToArray();
        foreach (string oldKey in legacyKeys)
        {
            string key = Key(oldKey[..^LegacyOniSuffix.Length], Oni);
            T legacy = entries[oldKey];
            if (entries.TryGetValue(key, out var current) && current is not null)
                entries[key] = legacy is null ? current : merge(current, legacy);
            else
                entries[key] = legacy;
            entries.Remove(oldKey);
        }
        return legacyKeys.Length > 0;
    }
}
