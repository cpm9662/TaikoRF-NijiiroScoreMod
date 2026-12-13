using System.Buffers.Binary;

namespace NijiiroScoreMod;

internal readonly record struct FumenScore(int Notes, int ExpectedBalloonHits, double RollMilliseconds, int Branch)
{
    internal int EstimateUnit()
    {
        const int target = 1_000_000;
        var remaining = target - (ExpectedBalloonHits + ExpectedRollHits) * 100;
        if (Notes <= 0)
            throw new InvalidDataException("The chart has no scored notes.");
        // With very long rolls, the estimated special-note allowance alone can exceed one million.
        return Math.Max(1, (int)Math.Ceiling(remaining / (Notes * 10.0))) * 10;
    }

    private double ExpectedRollHits => Math.Floor(RollMilliseconds * 17 / 1000);

    internal int RankReference(int unit) => Notes <= 0 ? 0 :
        (int)Math.Min((long)Notes * unit + (ExpectedBalloonHits + ExpectedRollHits) * 100, int.MaxValue);

    internal static int Calculate(int unit, int good, int ok, int rollHits) =>
        (int)Math.Min((long)good * unit + (long)ok * (unit / 20 * 10) + (long)rollHits * 100, int.MaxValue);

    internal static FumenScore Parse(ReadOnlySpan<byte> data)
    {
        const int headerSize = 520;
        const int measureHeaderSize = 40;
        const int branchHeaderSize = 8;
        if (data.Length < headerSize)
            throw new InvalidDataException("Incomplete fumen header.");

        uint measures = BinaryPrimitives.ReadUInt32LittleEndian(data[512..]);
        if (measures == 0 || measures > (data.Length - headerSize) / (measureHeaderSize + 3 * branchHeaderSize))
            throw new InvalidDataException("Invalid fumen measure count.");

        Span<int> notes = stackalloc int[3];
        Span<int> balloonHits = stackalloc int[3];
        Span<double> rollTime = stackalloc double[3];
        notes.Clear();
        balloonHits.Clear();
        rollTime.Clear();
        int offset = headerSize;
        for (int measure = 0; measure < measures; measure++)
        {
            var measureHeader = Take(data, ref offset, measureHeaderSize);
            float bpm = BinaryPrimitives.ReadSingleLittleEndian(measureHeader);
            for (int branch = 0; branch < 3; branch++)
            {
                var header = Take(data, ref offset, branchHeaderSize);
                int count = BinaryPrimitives.ReadUInt16LittleEndian(header);
                for (int index = 0; index < count; index++)
                {
                    var note = Take(data, ref offset, 24);
                    uint type = BinaryPrimitives.ReadUInt32LittleEndian(note);
                    switch (type)
                    {
                        case >= 1 and <= 5 or 7 or 8 or 11 or 13:
                            notes[branch]++;
                            break;
                        case 6 or 9:
                            float duration = BinaryPrimitives.ReadSingleLittleEndian(note[20..]);
                            if (!float.IsFinite(duration) || duration < 0)
                                throw new InvalidDataException("Invalid roll duration.");
                            rollTime[branch] += duration;
                            Take(data, ref offset, 8);
                            break;
                        case 10 or 12:
                            int requiredHits = BinaryPrimitives.ReadUInt16LittleEndian(note[16..]);
                            float balloonDuration = BinaryPrimitives.ReadSingleLittleEndian(note[20..]);
                            balloonHits[branch] += EstimateBalloonHits(requiredHits, balloonDuration, bpm);
                            break;
                        default:
                            throw new InvalidDataException($"Unsupported fumen note type {type}.");
                    }
                }
            }
        }

        if (offset != data.Length)
            throw new InvalidDataException("Unexpected data after the fumen measures.");

        for (int branch = 2; branch >= 0; branch--)
        {
            if (notes[branch] > 0)
                return new FumenScore(notes[branch], balloonHits[branch], rollTime[branch], branch);
        }
        throw new InvalidDataException("No scored notes found in the fumen.");
    }

    private static int EstimateBalloonHits(int requiredHits, float duration, float bpm)
    {
        if (!float.IsFinite(duration) || duration < 0 || !float.IsFinite(bpm) || bpm <= 0)
            throw new InvalidDataException("Invalid balloon duration or tempo.");

        // RF.NijiiroScoring reads fumen without time-signature inference and uses a twelfth-beat allowance.
        const float millisecondsPerHit = 25f;
        float allowance = 60_000f / bpm * (1f / 12f);
        double timedHits = Math.Round((duration + allowance) / millisecondsPerHit);
        return (int)Math.Min(requiredHits, timedHits);
    }

    private static ReadOnlySpan<byte> Take(ReadOnlySpan<byte> data, ref int offset, int size)
    {
        if (offset > data.Length - size)
            throw new InvalidDataException("Truncated fumen measure.");
        var value = data.Slice(offset, size);
        offset += size;
        return value;
    }
}
