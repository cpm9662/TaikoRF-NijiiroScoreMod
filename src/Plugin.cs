using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Scripts.UserData;
using System.Text.Json;

namespace NijiiroScoreMod;

[BepInPlugin(Id, "Nijiiro Score Mod", PluginVersion.Value)]
[BepInProcess("Taiko no Tatsujin Rhythm Festival.exe")]
public sealed class Plugin : BasePlugin
{
    public const string Id = "com.RF.NijiiroScore";
    private static Plugin instance = null!;
    private readonly Harmony harmony = new(Id);
    private readonly Dictionary<IntPtr, FumenScore> charts = new();
    private IntPtr preparedManager;
    private Run? run;
    private Run? result;
    private bool suppressNativeRecord;
    private bool singleHitBigNotes;
    private ConfigEntry<bool> enabled = null!;
    private bool diagnosticLog;
    private bool canWriteRecords = true;
    private string recordPath = "";
    private Dictionary<string, BestScore> records = new(StringComparer.Ordinal);
    private Dictionary<string, int> noteScores = new(StringComparer.Ordinal);
    private bool gameplayRanks;
    private readonly List<UnityEngine.MonoBehaviour> legacyDashboards = new();
    private ScoreIconLayoutWatcher? scoreIconWatcher;
    internal static Plugin Instance => instance;
    internal static RecordRefreshWatcher? Watcher { get; private set; }
    internal static string OutputDirectory => Path.Combine(Paths.PluginPath, "NijiiroScoreMod");
    internal static string OutputPath => Path.Combine(OutputDirectory, "latest-records.json");
    internal bool IsNijiiroSelected => enabled.Value;
    internal IReadOnlyDictionary<string, BestScore> Records => records;
    internal RankBadges Badges { get; private set; } = null!;

    public override void Load()
    {
        instance = this;
        var previous = FindPreviousConfig();
        enabled = BindSetting(previous, "Scoring", "EnableNijiiro", false,
            "Last saved score choice. Change it in the offline 1P in-game Score option.");
        singleHitBigNotes = BindSetting(previous, "Scoring", "SingleHitBigNotes", true,
            "Treat a single-side hit as strong during eligible Nijiiro plays. Restart required.").Value;
        diagnosticLog = BindSetting(previous, "Diagnostics", "LogEndCounters", true,
            "Log native and Nijiiro judgment/roll totals at the end of each play.").Value;
        gameplayRanks = BindSetting(previous, "Rank", "ShowDuringPlay", true,
            "Animate score rank milestones during Nijiiro plays.").Value;
        var dashboard = BindSetting(previous, "Dashboard", "Enabled", true,
            "Show the Nijiiro dashboard in standard song selection.");
        var storage = OutputDirectory;
        recordPath = Path.Combine(storage, "nijiiro-best-scores-v1.json");
        noteScores = ReadChartData<int>(Path.Combine(storage, "note-scores.json"), (current, _) => current);
        records = ReadChartData<BestScore>(recordPath, MergeBestScores, protectRecords: true);

        try
        {
            harmony.PatchAll(typeof(Plugin).Assembly);
            Badges = new RankBadges(Log);
            var input = AccessTools.Method(typeof(EnsoInput), nameof(EnsoInput.GetLastInputForCore), new[] { typeof(int) });
            if (singleHitBigNotes && Harmony.GetPatchInfo(input)?.Postfixes.Any(
                    patch => patch.PatchMethod.DeclaringType?.FullName == "TnTRFMod.Patches.BetterBigHitPatch") == true)
                Log.LogWarning("TnTRFMod's global BetterBigHit patch is active. Disable it for mode-specific input behavior.");
            ScoreOptionMenu.Install(enabled, Log);
            ResultRankLayout.Install(this);
        }
        catch (Exception error)
        {
            harmony.UnpatchSelf();
            Badges?.Dispose();
            Badges = null!;
            Log.LogError($"Nijiiro patches were rolled back: {error}");
        }
        if (Badges is not null)
        {
            try { scoreIconWatcher = AddComponent<ScoreIconLayoutWatcher>(); }
            catch (Exception error) { Log.LogWarning($"Could not start Score icon layout: {error.Message}"); }
        }
        if (dashboard.Value && Badges is not null)
        {
            try
            {
                Watcher = AddComponent<RecordRefreshWatcher>();
            }
            catch (Exception error)
            {
                Log.LogWarning($"Could not start the Nijiiro dashboard: {error.Message}");
            }
        }
    }

    private ConfigFile? FindPreviousConfig()
    {
        if (File.Exists(Config.ConfigFilePath) || !Directory.Exists(Paths.ConfigPath))
            return null;

        try
        {
            var lastReleaseConfig = Path.Combine(Paths.ConfigPath, "com.SMNA.taiko.nijiiro-score.cfg");
            var paths = File.Exists(lastReleaseConfig)
                ? new[] { lastReleaseConfig }
                : Directory.GetFiles(Paths.ConfigPath, "com.*.taiko.nijiiro-score.cfg");
            if (paths.Length != 1)
                return null;

            var previous = new ConfigFile(paths[0], saveOnInit: false) { SaveOnConfigSet = false };
            Log.LogInfo("Imported settings from the previous plugin ID.");
            return previous;
        }
        catch (Exception error)
        {
            Log.LogWarning($"Could not read previous settings: {error.GetType().Name}");
            return null;
        }
    }

    private ConfigEntry<bool> BindSetting(ConfigFile? previous, string section, string key, bool defaultValue, string description)
    {
        bool initialValue = previous?.Bind(section, key, defaultValue, description).Value ?? defaultValue;
        return Config.Bind(section, key, initialValue, description);
    }

    public override bool Unload()
    {
        harmony.UnpatchSelf();
        SongBoardRanks.Clear();
        SongCardRanks.Clear();
        ScoreOptionMenu.Release();
        if (scoreIconWatcher != null)
            UnityEngine.Object.Destroy(scoreIconWatcher);
        ResultRankLayout.Release();
        EndRankDisplay();
        Badges?.Dispose();
        if (Watcher != null)
        {
            Watcher.ReleaseUi();
            UnityEngine.Object.Destroy(Watcher);
            Watcher = null;
        }
        foreach (var watcher in legacyDashboards)
            if (watcher != null)
                watcher.enabled = true;
        legacyDashboards.Clear();
        charts.Clear();
        run = result = null;
        return true;
    }

    internal void DisableDuplicateDashboard()
    {
        if (legacyDashboards.Count > 0)
            return;
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            var name = assembly.GetName().Name;
            var type = name switch
            {
                "TaikoScoreRecords" => assembly.GetType("TaikoScoreRecords.Plugin"),
                "TaikoRecordDashboard" => assembly.GetType("TaikoRecordDashboard.Plugin"),
                _ => null
            };
            if (type?.GetProperty("Watcher", System.Reflection.BindingFlags.Static |
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)?.GetValue(null)
                is not UnityEngine.MonoBehaviour watcher || watcher == null || !watcher.enabled)
                continue;
            try
            {
                AccessTools.Method(watcher.GetType(), "ReleaseUi")?.Invoke(watcher, null);
                watcher.enabled = false;
                legacyDashboards.Add(watcher);
            }
            catch (Exception error) { Log.LogWarning($"Could not suspend the old dashboard: {error.Message}"); }
        }
    }

    private T? ReadJson<T>(string path, bool protectRecords = false) where T : class
    {
        try
        {
            if (!File.Exists(path))
                return null;
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path))
                ?? throw new InvalidDataException("Expected a JSON object.");
        }
        catch (Exception error)
        {
            if (protectRecords)
                canWriteRecords = false;
            Log.LogWarning($"Could not load {Path.GetFileName(path)}: {error.Message}");
            return null;
        }
    }

    private Dictionary<string, T> ReadChartData<T>(string path, Func<T, T, T> merge, bool protectRecords = false)
    {
        var entries = ReadJson<Dictionary<string, T>>(path, protectRecords) ?? new(StringComparer.Ordinal);
        if (ChartDifficulty.NormalizeKeys(entries, merge))
        {
            try { WriteChartData(path, entries); }
            catch (Exception error)
            {
                Log.LogWarning($"Could not update difficulty keys in {Path.GetFileName(path)}: {error.Message}");
            }
        }
        return entries;
    }

    private static BestScore MergeBestScores(BestScore current, BestScore legacy)
    {
        var best = legacy.Score > current.Score ? legacy : current;
        var crown = current.Crown >= legacy.Crown || legacy.Crown is null ? current.Crown : legacy.Crown;
        int? reference = best.RankReferenceScore;
        if (reference is null && current.Score == legacy.Score && current.NoteUnit == legacy.NoteUnit &&
            current.InputPromotion == legacy.InputPromotion)
            reference = current.RankReferenceScore ?? legacy.RankReferenceScore;
        return best with { Crown = crown, RankReferenceScore = reference };
    }

    private static void WriteChartData<T>(string path, Dictionary<string, T> entries)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(entries, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, path, overwrite: true);
    }

    private void Prepare(EnsoGameManager manager)
    {
        if (!enabled.Value || preparedManager == manager.Pointer)
            return;
        var settings = manager.settings;
        if (settings is null || settings.playerNum != 1 || settings.ensoType != EnsoData.EnsoType.Normal ||
            manager.ensoParam is not { IsOnlineMode: false } parameter || (int)parameter.networkGameMode != 0)
            return;
        var players = settings.ensoPlayerSettings;
        if (players is null || players.Count == 0 ||
            players[0] is not { playerType: EnsoData.PlayerType.Player, special: DataConst.SpecialTypes.None } player)
            return;
        var chartPlayers = manager.fumenLoader?.playerData;
        if (chartPlayers is null || chartPlayers.Count == 0 ||
            chartPlayers[0] is not { isReadSucceed: true } chartPlayer)
            return;

        preparedManager = manager.Pointer;
        result = null;
        var song = TaikoSingletonMonoBehaviour<DataManager>.Instance?.MusicData?.GetInfoByUniqueId(settings.musicUniqueId);
        string? songId = song?.Id;
        if (string.IsNullOrWhiteSpace(songId))
            return;
        string key = ChartDifficulty.Key(songId, player.courseType);
        bool exact = noteScores.TryGetValue(key, out var unit) && unit is > 0 and <= 1_000_000 && unit % 10 == 0;
        charts.TryGetValue(chartPlayer.Pointer, out var chart);
        if (!exact && chart.Notes == 0)
        {
            Log.LogWarning($"No usable fumen for {key}. RF scoring is active for this play.");
            return;
        }

        if (!exact)
            unit = chart.EstimateUnit();
        run = new Run(manager.Pointer, parameter.Pointer, settings.musicUniqueId, player.courseType,
            key, unit, chart.RankReference(unit), exact, singleHitBigNotes);
        var previous = records.GetValueOrDefault(key);
        if (run.CanCompare(previous))
            run.PreviousBest = previous!.Score;
        Log.LogInfo($"Nijiiro {key}: {unit} points per Ryo ({(exact ? "override" : "estimate")}, " +
            $"branch={chart.Branch}, notes={chart.Notes}, estimated balloon hits={chart.ExpectedBalloonHits}, roll ms={chart.RollMilliseconds:F1}).");
    }

    private void SaveBest(Run active, EnsoData.PlayerResult native)
    {
        if (!canWriteRecords || active.Score <= 0)
            return;
        records.TryGetValue(active.Key, out var previous);
        int? reference = active.RankReference > 0 ? active.RankReference : null;
        var best = active.CanCompare(previous) && previous!.Score >= active.Score
            ? previous with { RankReferenceScore = reference ?? previous.RankReferenceScore }
            : new BestScore(active.Score, active.Unit, active.Exact, active.PromoteInput,
                active.Good, active.Ok, active.RollHits, DateTimeOffset.UtcNow, reference, previous?.Crown,
                native.hitresult?.fuka, native.combomax);
        if (best == previous)
            return;

        var next = new Dictionary<string, BestScore>(records, StringComparer.Ordinal)
        {
            [active.Key] = best
        };
        try
        {
            WriteChartData(recordPath, next);
            records = next;
        }
        catch (Exception error)
        {
            Log.LogWarning($"Could not save the Nijiiro best score: {error.Message}");
        }
    }

    private Run? ResultFor(ResultPlayer view)
    {
        if (result is not { } completed || view.localSettings is not { } settings ||
            settings.playerNum != 1 || settings.ensoType != EnsoData.EnsoType.Normal ||
            settings.musicUniqueId != completed.MusicUniqueId)
            return null;
        var players = settings.ensoPlayerSettings;
        return players is not null && players.Count > 0 &&
            players[0] is { special: DataConst.SpecialTypes.None, playerType: EnsoData.PlayerType.Player } player &&
            player.courseType == completed.Difficulty
            ? completed : null;
    }

    internal int GetResultRank(ResultPlayer view) => ResultFor(view) is { } play
        ? ScoreRanks.GetRank(play.Score, play.RankReference) : -1;

    private void EndRankDisplay()
    {
        run?.RankDisplay?.Dispose();
        if (run is { } active)
            active.RankDisplay = null;
    }

    internal sealed record BestScore(int Score, int NoteUnit, bool UsesOverride, bool InputPromotion,
        int Ryo, int Ka, int RollHits, DateTimeOffset SetAtUtc, int? RankReferenceScore = null,
        DataConst.CrownType? Crown = null, int? Fuka = null, int? MaxCombo = null);

    private sealed class Run
    {
        internal readonly IntPtr Manager;
        internal readonly IntPtr Parameter;
        internal readonly int MusicUniqueId;
        internal readonly EnsoData.EnsoLevelType Difficulty;
        internal readonly string Key;
        internal readonly int Unit;
        internal readonly int RankReference;
        internal GameplayRankDisplay? RankDisplay;
        internal bool RankDisplayFailed;
        internal readonly bool Exact;
        internal readonly bool PromoteInput;
        internal int PreviousBest;
        internal int Good, Ok, RollHits;
        internal bool Failed, Finalized;
        internal float LastFrameTime = float.NaN;
        internal int HudRefreshes, PopupsShown, PopupsSkipped, InputsPromoted, BigSamples;
        internal int NextPopupHit;
        internal IntPtr PopupView;
        internal int Score => FumenScore.Calculate(Unit, Good, Ok, RollHits);
        internal bool IsNewBest => Score > PreviousBest;

        internal bool CanCompare(BestScore? entry) => entry is not null && entry.NoteUnit == Unit &&
            entry.InputPromotion == PromoteInput &&
            (entry.RankReferenceScore is null || entry.RankReferenceScore == RankReference);

        internal Run(IntPtr manager, IntPtr parameter, int musicUniqueId, EnsoData.EnsoLevelType difficulty,
            string key, int unit, int rankReference, bool exact, bool promoteInput)
        {
            Manager = manager;
            Parameter = parameter;
            MusicUniqueId = musicUniqueId;
            Difficulty = difficulty;
            Key = key;
            Unit = unit;
            RankReference = rankReference;
            Exact = exact;
            PromoteInput = promoteInput;
        }

        internal void ReadHits(TaikoCoreFrameResults frame)
        {
            LastFrameTime = frame.totalTime;
            int count = frame.hitResultInfoNum;
            if (count == 0)
                return;
            var events = frame.hitResultInfo;
            if (events is null || count < 0 || count > events.Count)
                throw new InvalidDataException("The game returned an invalid frame hit count.");
            for (int index = 0; index < count; index++)
            {
                var hit = events[index];
                if (hit is null || hit.player != 0)
                    continue;
                var award = ClassifyHit(hit);
                switch (award)
                {
                    case HitAward.Ryo:
                        Good++;
                        break;
                    case HitAward.Ka:
                        Ok++;
                        break;
                    case HitAward.Roll:
                        RollHits++;
                        break;
                }
                if (instance.diagnosticLog && BigSamples < 12 && award is HitAward.Ryo or HitAward.Ka &&
                    (TaikoCoreTypes.OnpuTypes)hit.onpuType is TaikoCoreTypes.OnpuTypes.DaiDon or TaikoCoreTypes.OnpuTypes.DaiKatsu)
                {
                    BigSamples++;
                    instance.Log.LogInfo($"Big note {Key} #{BigSamples}: {award}, RF +{hit.addScore} " +
                        $"(bonus +{hit.addBonusScore}), Nijiiro +{PointsFor(award)}, total={Score}.");
                }
            }
        }

        // ScorePlayer.Update walks this buffer in order, calling SetAddScorePool only for positive base amounts.
        internal int NextPopupPoints(ScorePlayer view, int nativeAmount)
        {
            var frame = view.frameResults;
            var hits = frame?.hitResultInfo;
            int count = frame?.hitResultInfoNum ?? 0;
            if (hits is null || count > hits.Count)
                return -1;
            while (NextPopupHit < count)
            {
                var hit = hits[NextPopupHit++];
                if (hit is null || hit.player != 0 || hit.addScore <= 0)
                    continue;
                if (hit.addScore != nativeAmount)
                    return -1;
                return PointsFor(ClassifyHit(hit));
            }
            return -1;
        }

        private int PointsFor(HitAward award) => award switch
        {
            HitAward.Ryo => Unit,
            HitAward.Ka => Unit / 20 * 10,
            HitAward.Roll => 100,
            _ => 0
        };

        private static HitAward ClassifyHit(Blittables.HitResultInfo hit)
        {
            var judgment = (TaikoCoreTypes.HitResultTypes)hit.hitResult;
            if (judgment is not (TaikoCoreTypes.HitResultTypes.Ryo or TaikoCoreTypes.HitResultTypes.Ka))
                return HitAward.None;
            return (TaikoCoreTypes.OnpuTypes)hit.onpuType switch
            {
                >= TaikoCoreTypes.OnpuTypes.Don and <= TaikoCoreTypes.OnpuTypes.Ka
                    or TaikoCoreTypes.OnpuTypes.DaiDon or TaikoCoreTypes.OnpuTypes.DaiKatsu
                    or TaikoCoreTypes.OnpuTypes.WDon or TaikoCoreTypes.OnpuTypes.WKatsu
                    => judgment == TaikoCoreTypes.HitResultTypes.Ryo ? HitAward.Ryo : HitAward.Ka,
                TaikoCoreTypes.OnpuTypes.Renda or TaikoCoreTypes.OnpuTypes.DaiRenda
                    or TaikoCoreTypes.OnpuTypes.GekiRenda or TaikoCoreTypes.OnpuTypes.Imo
                    when hit.addScore > 0 || hit.addBonusScore > 0 => HitAward.Roll,
                _ => HitAward.None
            };
        }

        private enum HitAward { None, Ryo, Ka, Roll }
    }

    [HarmonyPatch(typeof(FumenLoader.PlayerData), nameof(FumenLoader.PlayerData.WriteFumenBuffer))]
    private static class CaptureChart
    {
        private static void Postfix(FumenLoader.PlayerData __instance, Il2CppStructArray<byte> __0)
        {
            instance.charts.Remove(__instance.Pointer);
            if (!instance.enabled.Value || __0 is null || __0.Length == 0 || __0.Length > 8 * 1024 * 1024)
                return;
            try
            {
                var bytes = new byte[__0.Length];
                __0.CopyTo(bytes, 0);
                instance.charts[__instance.Pointer] = FumenScore.Parse(bytes);
            }
            catch (Exception error)
            {
                instance.Log.LogWarning($"Fumen score metadata unavailable: {error.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(FumenLoader.PlayerData), nameof(FumenLoader.PlayerData.DestroyFumenBuffer))]
    private static class ForgetChart
    {
        private static void Prefix(FumenLoader.PlayerData __instance) => instance.charts.Remove(__instance.Pointer);
    }

    [HarmonyPatch(typeof(EnsoGameManager), nameof(EnsoGameManager.ProcPreparing))]
    private static class PreparePlay
    {
        private static void Postfix(EnsoGameManager __instance)
        {
            try { instance.Prepare(__instance); }
            catch (Exception error) { instance.Log.LogWarning($"Could not prepare Nijiiro scoring: {error.Message}"); }
        }
    }

    [HarmonyPatch(typeof(EnsoGameManager), nameof(EnsoGameManager.Start))]
    private static class ClearPreviousPlay
    {
        private static void Prefix()
        {
            instance.EndRankDisplay();
            instance.run = instance.result = null;
            instance.preparedManager = IntPtr.Zero;
        }
    }

    [HarmonyPatch(typeof(EnsoGameManager), nameof(EnsoGameManager.ProcExecMain))]
    private static class ReadFrame
    {
        private static void Postfix(EnsoGameManager __instance)
        {
            if (instance.run is not { Failed: false, Finalized: false } active || active.Manager != __instance.Pointer)
                return;
            try { active.ReadHits(__instance.ensoParam.GetFrameResults()); }
            catch (Exception error)
            {
                active.Failed = true;
                instance.Log.LogWarning($"Nijiiro frame processing stopped for {active.Key}: {error.Message}");
                instance.EndRankDisplay();
                return;
            }
        }
    }

    [HarmonyPatch(typeof(EnsoGameManager), nameof(EnsoGameManager.Update))]
    private static class UpdateGameplayRank
    {
        private static void Postfix(EnsoGameManager __instance)
        {
            if (!instance.gameplayRanks || instance.run is not { Failed: false, RankDisplayFailed: false } active ||
                active.Manager != __instance.Pointer || active.RankReference <= 0)
                return;
            if (__instance.state is not (EnsoGameManager.State.Exec or EnsoGameManager.State.ToResult))
            {
                instance.EndRankDisplay();
                return;
            }
            if (__instance.ensoParam is not { IsPause: false, IsSystemPause: false } ||
                __instance.graphicManager is not { } graphics)
                return;

            try
            {
                (active.RankDisplay ??= new GameplayRankDisplay(instance.Badges))
                    .Update(graphics, active.Score, active.RankReference);
            }
            catch (Exception error)
            {
                active.RankDisplayFailed = true;
                instance.EndRankDisplay();
                instance.Log.LogWarning($"Could not show the Nijiiro gameplay rank: {error.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(EnsoInput), nameof(EnsoInput.GetLastInputForCore), typeof(int))]
    private static class PromoteBigNoteInput
    {
        private static void Postfix(EnsoInput __instance, int __0, ref TaikoCoreTypes.UserInputType __result)
        {
            if (__0 != 0 || instance.run is not { Failed: false, Finalized: false, PromoteInput: true } active ||
                __instance.ensoParam?.Pointer != active.Parameter)
                return;
            var original = __result;
            __result = original switch
            {
                TaikoCoreTypes.UserInputType.Don_Weak or TaikoCoreTypes.UserInputType.Don_Pad
                    => TaikoCoreTypes.UserInputType.Don_Strong,
                TaikoCoreTypes.UserInputType.Katsu_Weak or TaikoCoreTypes.UserInputType.Katsu_Pad
                    => TaikoCoreTypes.UserInputType.Katsu_Strong,
                _ => original
            };
            if (__result != original)
                active.InputsPromoted++;
        }
    }

    private Run? HudRun(ScorePlayer view)
    {
        if (run is not { Failed: false } active)
            return null;
        return view.ensoParam?.Pointer == active.Parameter ? active : null;
    }

    [HarmonyPatch(typeof(ScorePlayer), nameof(ScorePlayer.SetScore), typeof(int), typeof(bool), typeof(bool), typeof(bool))]
    private static class HudScore
    {
        private static void Prefix(ScorePlayer __instance, ref int __0, ref bool __1, ref bool __2, ref bool __3)
        {
            if (instance.HudRun(__instance) is not { } active)
                return;
            __0 = active.Score;
            __1 = __instance.m_bIsHighScoreReach;
            __2 = __3 = __instance.m_bIsHighScoreUpdate;
        }
    }

    [HarmonyPatch(typeof(ScorePlayer), nameof(ScorePlayer.Update))]
    private static class RefreshHud
    {
        private static void Prefix(ScorePlayer __instance, out (Run? Play, int NativeBest) __state)
        {
            __state = default;
            if (instance.HudRun(__instance) is not { } active)
                return;
            __state = (active, __instance.m_iHighScore);
            active.PopupView = __instance.Pointer;
            active.NextPopupHit = 0;
            // RF skips its own high-score comparison when this per-HUD threshold is zero.
            __instance.m_iHighScore = 0;
        }

        private static Exception? Finalizer(ScorePlayer __instance, Exception? __exception,
            (Run? Play, int NativeBest) __state)
        {
            if (__state.Play is { } active)
            {
                active.PopupView = IntPtr.Zero;
                __instance.m_iHighScore = __state.NativeBest;
            }
            return __exception;
        }

        private static void Postfix(ScorePlayer __instance)
        {
            if (instance.HudRun(__instance) is not { } active || !__instance.IsReady)
                return;
            int score = active.Score;
            if (active.PreviousBest > 0 && active.IsNewBest && !__instance.m_bIsHighScoreUpdate)
            {
                __instance.m_bIsHighScoreReach = true;
                __instance.m_bIsHighScoreUpdate = true;
                __instance.StartNewHighScore("result_bestscore");
                __instance.highScoreMaster?.AnimClipsAPI_PlayClip(0, 1f, 0f, 0f);
                if (__instance.highScoreSpriteAnim is { } animation && animation)
                {
                    animation.ChangeAnimation(0, 0f);
                    animation.isAutoUpdate = true;
                }
                __instance.SetScore(score, true, true, true);
            }
            if (__instance.m_iPrevScore != score)
            {
                // RF's Update may write its own score without calling the patched SetScore entry point.
                int nativeDisplay = __instance.m_iPrevScore;
                __instance.SetScore(score, false, false, false);
                if (active.HudRefreshes++ == 0 && instance.diagnosticLog)
                    instance.Log.LogInfo($"Nijiiro HUD {active.Key}: RF display={nativeDisplay}, Nijiiro={score}.");
            }

        }
    }

    [HarmonyPatch(typeof(ScorePlayer), nameof(ScorePlayer.SetAddScorePool), typeof(int), typeof(int), typeof(bool))]
    private static class NativeScorePopup
    {
        private static bool Prefix(ScorePlayer __instance, int __0, ref int __1)
        {
            if (instance.run is not { Failed: false } active || active.PopupView != __instance.Pointer)
                return true;
            int nativeAmount = __1;
            int points = active.NextPopupPoints(__instance, nativeAmount);
            if (points <= 0)
            {
                if (active.PopupsSkipped++ == 0 && points < 0 && instance.diagnosticLog)
                    instance.Log.LogWarning($"Could not match RF popup +{nativeAmount} to an active hit for {active.Key}.");
                return false;
            }
            __1 = points;
            if (active.PopupsShown++ < 8 && instance.diagnosticLog)
                instance.Log.LogInfo($"Nijiiro native popup {active.Key}: slot={__0}, RF +{nativeAmount}, Nijiiro +{points}.");
            return true;
        }
    }

    [HarmonyPatch(typeof(EnsoGameManager), nameof(EnsoGameManager.SetResults))]
    private static class FinishPlay
    {
        private static void Prefix(EnsoGameManager __instance, out bool __state)
        {
            __state = instance.suppressNativeRecord;
            if (instance.run?.Manager == __instance.Pointer)
                instance.suppressNativeRecord = true;
        }

        private static Exception? Finalizer(Exception? __exception, bool __state)
        {
            instance.suppressNativeRecord = __state;
            return __exception;
        }

        private static void Postfix(EnsoGameManager __instance)
        {
            if (instance.run is not { Failed: false, Finalized: false } active || active.Manager != __instance.Pointer)
                return;
            active.Finalized = true;
            try
            {
                var finalFrame = __instance.ensoParam.GetFrameResults();
                if (finalFrame is not null && finalFrame.totalTime > active.LastFrameTime)
                    active.ReadHits(finalFrame);
                instance.result = active;
                var native = __instance.ensoParam.GetPlayerResult(0);
                if (instance.diagnosticLog)
                {
                    var judgment = native?.hitresult;
                    instance.Log.LogInfo($"Nijiiro {active.Key}: {active.Score}, Ryo/Ka/roll={active.Good}/{active.Ok}/{active.RollHits}; " +
                        $"RF score={native?.score}, Ryo/Ka/special Ryo/special Ka/total roll={judgment?.ryo}/{judgment?.ka}/{judgment?.toku_ryo}/{judgment?.toku_ka}/{native?.rendatotal}; " +
                        $"HUD corrections={active.HudRefreshes}, native popups updated={active.PopupsShown}, " +
                        $"unmatched or unscored popups={active.PopupsSkipped}, inputs promoted={active.InputsPromoted}.");
                }
                if (native is not null)
                {
                    native.isHiScore = native.isAllOnpuEnd && active.IsNewBest;
                    if (native.isAllOnpuEnd)
                        instance.SaveBest(active, native);
                }
            }
            catch (Exception error) { instance.Log.LogWarning($"Could not finalize Nijiiro records: {error.Message}"); }
        }
    }

    [HarmonyPatch(typeof(Scripts.UserData.RecordData), nameof(Scripts.UserData.RecordData.UpdateRecordData))]
    private static class ProtectNativeRecords
    {
        private static bool Prefix(EnsoData.PlayerResult __1)
        {
            if (!instance.suppressNativeRecord)
                return true;
            // Crown sync is independent of RF's score and replay writes.
            if (instance.run is { Failed: false } active &&
                __1 is { isAllOnpuEnd: true } completed && completed.level == active.Difficulty)
            {
                try
                {
                    if (NativeCrownSync.TryUpdate(active.MusicUniqueId, active.Difficulty, completed.crown,
                            out var previous))
                        instance.Log.LogInfo($"Updated existing crown for {active.Key}: {previous} -> {completed.crown}.");
                }
                catch (Exception error)
                {
                    instance.Log.LogWarning($"Could not update the existing crown for {active.Key}: {error.Message}");
                }
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(MusicDataUtility), nameof(MusicDataUtility.UpdateNormalRecordInfo))]
    private static class ProtectNativeHighScores
    {
        // SetResults also calls this directly, outside RecordData.UpdateRecordData.
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(int __0, int __1, EnsoData.EnsoLevelType __2) =>
            !instance.suppressNativeRecord || instance.run is not { } active ||
            __0 != 0 || __1 != active.MusicUniqueId || __2 != active.Difficulty;
    }

    [HarmonyPatch(typeof(EnsoGameManager), nameof(EnsoGameManager.UpdateTrainingReplayData))]
    private static class ProtectNativeReplay
    {
        private static bool Prefix(EnsoGameManager __instance) =>
            !instance.suppressNativeRecord || instance.run?.Manager != __instance.Pointer;
    }

    [HarmonyPatch(typeof(ResultPlayer), nameof(ResultPlayer.DisplayScore), typeof(int), typeof(bool))]
    private static class ResultScore
    {
        private static void Prefix(ResultPlayer __instance, ref int __0)
        {
            if (instance.ResultFor(__instance) is { } completed)
                __0 = completed.Score;
        }
    }

    [HarmonyPatch(typeof(ResultPlayer), nameof(ResultPlayer.SkipDispResult))]
    private static class SkippedResult
    {
        private static void Postfix(ResultPlayer __instance)
        {
            if (instance.ResultFor(__instance) is not { } completed)
                return;
            string score = completed.Score.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (__instance.textScore is { } scoreText)
                scoreText.text = score;
            if (__instance.uiTextScore is { } uiText)
                uiText.text = score;
        }
    }

    [HarmonyPatch(typeof(EnsoGameManager), nameof(EnsoGameManager.RestartPlay))]
    private static class RestartPlay
    {
        private static void Prefix(EnsoGameManager __instance)
        {
            EndPlay.ClearRun(__instance);
            instance.result = null;
        }
    }

    [HarmonyPatch(typeof(EnsoGameManager), nameof(EnsoGameManager.OnDestroy))]
    private static class EndPlay
    {
        private static void Prefix(EnsoGameManager __instance) => ClearRun(__instance);

        internal static void ClearRun(EnsoGameManager manager)
        {
            if (instance.preparedManager == manager.Pointer)
                instance.preparedManager = IntPtr.Zero;
            if (instance.run?.Manager == manager.Pointer)
            {
                instance.EndRankDisplay();
                instance.run = null;
            }
        }
    }
}
