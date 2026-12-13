namespace NijiiroScoreMod;

internal static class ScoreRanks
{
    // Ascending rank order also matches the rows of ScoreRank.png from top to bottom.
    private static readonly int[] Percentages = { 50, 60, 70, 80, 90, 95, 100 };

    internal const int Count = 7;

    internal static int GetThreshold(int referenceScore, int rank) =>
        (int)((long)referenceScore * Percentages[rank] / 100);

    internal static int GetRank(int score, int referenceScore)
    {
        if (score <= 0 || referenceScore <= 0)
            return -1;

        for (int rank = Count - 1; rank >= 0; rank--)
        {
            if (score >= GetThreshold(referenceScore, rank))
                return rank;
        }
        return -1;
    }
}
