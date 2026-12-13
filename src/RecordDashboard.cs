using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using HarmonyLib;
using Il2CppInterop.Runtime.Attributes;
using Scripts.UserData;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

namespace NijiiroScoreMod;

public sealed class RecordRefreshWatcher : MonoBehaviour
{
    private const float NumberOutlineWidth = 0.22f;
    private const float NumberYOffset = -4f;
    private const string GameFontName = "P_taiko_font_all";
    private const string Digits = "0123456789";

    public RecordRefreshWatcher(IntPtr ptr) : base(ptr) { }

    private string _lastScene = string.Empty;
    private int _refreshAtFrame = -1;
    private bool _loggedMissingData;
    private bool _difficultySelectionOpen;
    private Texture2D? _dashboardTexture;
    private Material? _gameNumberMaterial;
    private float _nextFontLookup;
    private bool _fontLookupFinished;
    private int _activateFontAtFrame = -1;
    private RecordSnapshot? _snapshot;
    private GameObject? _uiRoot;
    private Canvas? _dashboardCanvas;
    private RawImage? _artwork;
    private readonly TextMeshProUGUI[] _dashboardLabels = new TextMeshProUGUI[10];
    private bool _uiBuildFailedLogged;
    private bool _nijiiroDashboardActive;
    private readonly SongDashboardLayout _songDashboardLayout = new();

    public void Update()
    {
        string sceneName;
        try
        {
            sceneName = SceneManager.GetActiveScene().name;
        }
        catch
        {
            return;
        }

        var isSongSelect = IsStandardSongSelect(sceneName);
        if (!string.Equals(sceneName, _lastScene, StringComparison.Ordinal))
        {
            _lastScene = sceneName;
            if (!isSongSelect)
            {
                _difficultySelectionOpen = false;
                _refreshAtFrame = -1;
            }
            else
            {
                Plugin.Instance.DisableDuplicateDashboard();
                // Let the game's result update/save transition finish before querying the live profile.
                _refreshAtFrame = Time.frameCount + 2;
                _nextFontLookup = 0f;
            }
        }

        bool active = isSongSelect && Plugin.Instance.IsNijiiroSelected && IsSongSelectReady();
        if (_nijiiroDashboardActive != active)
        {
            _nijiiroDashboardActive = active;
            _refreshAtFrame = active ? Time.frameCount + 2 : -1;
        }
        if (!active)
        {
            _refreshAtFrame = -1;
            if (_uiRoot != null && _uiRoot.activeSelf)
                _uiRoot.SetActive(false);
            return;
        }

        if (_refreshAtFrame >= 0 && Time.frameCount >= _refreshAtFrame)
        {
            _refreshAtFrame = -1;
            RefreshRecords(sceneName);
        }

        if (isSongSelect && !_difficultySelectionOpen && _refreshAtFrame < 0)
        {
            EnsureDashboardUi();
            if (_uiRoot != null && _dashboardCanvas != null)
            {
                if (!_uiRoot.activeSelf)
                    _uiRoot.SetActive(true);
                if (_activateFontAtFrame >= 0 && Time.frameCount >= _activateFontAtFrame)
                    ActivateGameFontLabels();
                if (!_fontLookupFinished && Time.unscaledTime >= _nextFontLookup)
                    TryApplyGameFont();
            }
        }
        else if (_uiRoot != null && _uiRoot.activeSelf)
        {
            _uiRoot.SetActive(false);
        }
    }

    [HideFromIl2Cpp]
    internal void BindSongDashboard(Scripts.OutGame.SongSelect.SongSelectSceneUiController controller) =>
        _songDashboardLayout.Bind(controller);

    public void LateUpdate()
    {
        if (_uiRoot && _uiRoot!.activeSelf && _dashboardCanvas && _artwork)
            _dashboardCanvas!.enabled = _songDashboardLayout.Position(_dashboardCanvas, _artwork!.rectTransform);
    }

    private static bool IsSongSelectReady()
    {
        // Unity activates SongSelect before RF has closed the loading screen.
        var sceneChanger = TaikoSingletonMonoBehaviour<CommonObjects>.Instance?.MySceneManager;
        if (!sceneChanger || sceneChanger!.IsSceneChanging || sceneChanger.IsSceneLoading || sceneChanger.IsLoading)
            return false;

        if (sceneChanger.load?.IsAnimating == true)
            return false;
        var loadingView = sceneChanger.uiLoad;
        var loadingCanvas = loadingView ? loadingView!.canvasGroup : null;
        return !loadingCanvas || !loadingCanvas!.gameObject.activeInHierarchy || loadingCanvas.alpha <= 0f;
    }

    private static bool IsStandardSongSelect(string sceneName)
    {
        if (!sceneName.Contains("SongSelect", StringComparison.OrdinalIgnoreCase))
            return false;

        string[] excluded = { "Training", "MyBattle", "Network", "War", "Ninja", "ThunderShrine", "DonChanBand" };
        return !excluded.Any(fragment => sceneName.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    internal void SetDifficultySelectionOpen(bool isOpen)
    {
        if (_difficultySelectionOpen == isOpen)
            return;
        _difficultySelectionOpen = isOpen;
        Plugin.Instance.Log.LogInfo($"Dashboard visibility state changed: difficulty selector {(isOpen ? "open" : "closed")}.");
    }

    private void TryApplyGameFont()
    {
        _nextFontLookup = Time.unscaledTime + 2f;
        var previousFont = _dashboardLabels[0].font;
        var changed = 0;
        try
        {
            foreach (var font in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
            {
                if (font == null || !string.Equals(font.name, GameFontName, StringComparison.Ordinal))
                    continue;

                var sourceMaterial = font.material;
                var atlas = font.atlasTexture;
                if (sourceMaterial == null || atlas == null || sourceMaterial.mainTexture != atlas ||
                    !font.HasCharacters(Digits))
                    continue;

                _gameNumberMaterial = CreateNumberMaterial(sourceMaterial);
                SetNumberFont(_dashboardLabels[0], font, _gameNumberMaterial);
                var spacing = GetAdditionalDigitSpacing(_dashboardLabels[0], font);
                _dashboardLabels[0].characterSpacing = spacing;
                for (changed = 1; changed < _dashboardLabels.Length; changed++)
                {
                    SetNumberFont(_dashboardLabels[changed], font, _gameNumberMaterial);
                    _dashboardLabels[changed].characterSpacing = spacing;
                }
                // Match the lifecycle that fixes rendering when the difficulty dialog closes.
                // Re-enable on the next frame so TMP registers with the enabled canvas from scratch.
                foreach (var label in _dashboardLabels)
                    label.gameObject.SetActive(false);
                _activateFontAtFrame = Time.frameCount + 1;
                _fontLookupFinished = true;
                return;
            }
        }
        catch (Exception ex)
        {
            _fontLookupFinished = true;
            Plugin.Instance.Log.LogWarning($"Could not apply dashboard font {GameFontName}: {ex.Message}");
            if (previousFont != null)
            {
                for (var i = 0; i < _dashboardLabels.Length && i <= changed; i++)
                {
                    var label = _dashboardLabels[i];
                    SetNumberFont(label, previousFont, previousFont.material);
                    label.outlineWidth = NumberOutlineWidth;
                    label.outlineColor = Color.black;
                    label.characterSpacing = 0f;
                }
            }
            ReleaseNumberMaterial();
            RebuildNumberMeshes();
        }
    }

    [HideFromIl2Cpp]
    private static Material CreateNumberMaterial(Material source)
    {
        var material = new Material(source);
        material.SetFloat("_FaceDilate", 0f);
        material.SetFloat("_OutlineWidth", NumberOutlineWidth);
        material.SetColor("_OutlineColor", Color.black);
        material.SetColor("_UnderlayColor", Color.clear);
        material.DisableKeyword("UNDERLAY_ON");
        material.DisableKeyword("UNDERLAY_INNER");
        material.DisableKeyword("GLOW_ON");
        return material;
    }

    [HideFromIl2Cpp]
    private static void SetNumberFont(TextMeshProUGUI label, TMP_FontAsset font, Material material)
    {
        label.font = font;
        label.fontSharedMaterial = material;
        label.UpdateMeshPadding();
    }

    [HideFromIl2Cpp]
    private static float GetAdditionalDigitSpacing(TextMeshProUGUI label, TMP_FontAsset font)
    {
        var totalSideBearing = 0f;
        foreach (var digit in Digits)
        {
            var metrics = font.characterLookupTable[(uint)digit].glyph.metrics;
            totalSideBearing += metrics.horizontalAdvance - metrics.width;
        }

        var face = font.faceInfo;
        var meanGap = Mathf.Max(0f, totalSideBearing / Digits.Length) * label.fontSize / face.pointSize * face.scale;

        // Measure how TMP maps its tracking units to this label's canvas units.
        const float probeSpacing = 10f;
        var originalText = label.text;
        try
        {
            label.text = Digits;
            var originalWidth = label.GetPreferredValues().x;
            label.characterSpacing = probeSpacing;
            var widthIncrease = label.GetPreferredValues().x - originalWidth;
            return widthIncrease > 0f ? probeSpacing * meanGap * (Digits.Length - 1) / widthIncrease : 0f;
        }
        finally
        {
            label.text = originalText;
            label.characterSpacing = 0f;
        }
    }

    private void RebuildNumberMeshes()
    {
        foreach (var label in _dashboardLabels)
        {
            label.UpdateMeshPadding();
            label.SetAllDirty();
            label.ForceMeshUpdate(false, true);
        }
    }

    private void ActivateGameFontLabels()
    {
        _activateFontAtFrame = -1;
        foreach (var label in _dashboardLabels)
            label.gameObject.SetActive(true);

        try
        {
            RebuildNumberMeshes();
            foreach (var label in _dashboardLabels)
            {
                var material = label.materialForRendering;
                // The CanvasRenderer texture binding can survive a material change.
                // Bind the material and its actual atlas together after rebuilding the mesh.
                label.canvasRenderer.SetMaterial(material, material.mainTexture);
            }
            var first = _dashboardLabels[0];
            var atlas = first.canvasRenderer.GetMaterial().mainTexture;
            Plugin.Instance.Log.LogInfo($"Dashboard game font renderer ready: {first.font.name}, atlas {atlas.name} ({atlas.width}x{atlas.height}).");
        }
        catch (Exception ex)
        {
            Plugin.Instance.Log.LogWarning($"Could not finalize dashboard number rendering: {ex.Message}");
        }
    }

    private void RefreshRecords(string sceneName)
    {
        try
        {
            var musicData = MusicDataUtility.musicData1P;
            var songs = musicData?.Datas;
            if (songs == null)
            {
                if (!_loggedMissingData)
                {
                    Plugin.Instance.Log.LogWarning("P1 song-record array is not ready; will retry on the next song-select return.");
                    _loggedMissingData = true;
                }
                return;
            }

            _loggedMissingData = false;
            var snapshot = RecordAggregator.Build(songs.Length, sceneName);
            _snapshot = snapshot;
            UpdateDashboardValues();
            WriteSnapshot(snapshot);
            Plugin.Instance.Log.LogInfo(
                $"Record totals refreshed ({snapshot.ChartRecords} recorded charts): " +
                $"{snapshot.UnrankedMissingMetadata} Nijiiro records awaiting chart metadata; " +
                $"Oni 1M+ {snapshot.Oni.Score1M}, crowns S/G/R {snapshot.Oni.Silver}/{snapshot.Oni.Gold}/{snapshot.Oni.Rainbow}; " +
                $"Ura 1M+ {snapshot.Ura.Score1M}, crowns S/G/R {snapshot.Ura.Silver}/{snapshot.Ura.Gold}/{snapshot.Ura.Rainbow}. " +
                $"Record playerNo={snapshot.RecordPlayerNo} [{string.Join(", ", snapshot.PlayerRouting)}]. " +
                $"JSON: {Plugin.OutputPath}");
        }
        catch (Exception ex)
        {
            Plugin.Instance.Log.LogError($"Failed to refresh song records: {ex}");
        }
    }

    private void EnsureDashboardUi()
    {
        if (_uiRoot != null || _uiBuildFailedLogged)
            return;

        try
        {
            EnsureDashboardTexture();

            _uiRoot = new GameObject("TaikoRecordDashboardCanvas");
            UnityEngine.Object.DontDestroyOnLoad(_uiRoot);
            var canvas = _uiRoot.AddComponent<Canvas>();
            _dashboardCanvas = canvas;
            canvas.enabled = false;
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.overrideSorting = true;
            canvas.sortingOrder = 32000;

            var scaler = _uiRoot.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var panel = new GameObject("DashboardArtwork");
            panel.transform.SetParent(_uiRoot.transform, false);
            _artwork = panel.AddComponent<RawImage>();
            var panelRect = panel.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(1f, 0f);
            panelRect.anchorMax = new Vector2(1f, 0f);
            panelRect.pivot = new Vector2(1f, 0f);
            panelRect.anchoredPosition = new Vector2(-18f, 0f);
            panelRect.sizeDelta = SongDashboardLayout.ArtworkSize;
            panel.transform.localScale = new Vector3(2f / 3f, 2f / 3f, 1f);

            _artwork.texture = _dashboardTexture;
            _artwork.color = _dashboardTexture != null ? Color.white : new Color(0.16f, 0.08f, 0.30f, 0.98f);
            _artwork.raycastTarget = false;

            var countPositions = new[]
            {
                new Vector2(460f, 275f), // 極 / rainbow
                new Vector2(110f, 205f), // 雅 / gold
                new Vector2(290f, 205f), // 雅 / pink
                new Vector2(460f, 205f), // 雅 / purple
                new Vector2(110f, 132f), // 粋 / silver
                new Vector2(290f, 132f), // 粋 / copper
                new Vector2(460f, 132f), // 粋 / bronze
                new Vector2(110f, 54f),  // silver crown
                new Vector2(290f, 54f),  // gold crown
                new Vector2(460f, 54f)   // rainbow crown
            };
            for (var i = 0; i < _dashboardLabels.Length; i++)
            {
                _dashboardLabels[i] = CreateText(panel.transform, $"DashboardValue{i + 1}", "0",
                    countPositions[i].x, countPositions[i].y + NumberYOffset, 100f, 40f, 30f);
                var labelRect = _dashboardLabels[i].rectTransform;
                var center = labelRect.anchoredPosition + labelRect.sizeDelta * 0.5f;
                var anchor = new Vector2(center.x / SongDashboardLayout.ArtworkSize.x,
                    center.y / SongDashboardLayout.ArtworkSize.y);
                labelRect.anchorMin = labelRect.anchorMax = anchor;
                labelRect.pivot = new Vector2(0.5f, 0.5f);
                labelRect.anchoredPosition = Vector2.zero;
                _dashboardLabels[i].enableWordWrapping = false;
                _dashboardLabels[i].outlineWidth = NumberOutlineWidth;
                _dashboardLabels[i].outlineColor = Color.black;
            }
            _uiRoot.SetActive(true);
            UpdateDashboardValues();
            Plugin.Instance.Log.LogInfo($"Dashboard Canvas created; artwork={(_dashboardTexture != null ? "loaded" : "missing, fallback color used")}.");
        }
        catch (Exception ex)
        {
            if (_uiRoot != null)
                UnityEngine.Object.Destroy(_uiRoot);
            _uiRoot = null;
            _dashboardCanvas = null;
            if (!_uiBuildFailedLogged)
            {
                Plugin.Instance.Log.LogError($"Could not create dashboard Canvas: {ex}");
                _uiBuildFailedLogged = true;
            }
        }
    }

    private static TextMeshProUGUI CreateText(Transform parent, string objectName, string value,
        float x, float y, float width, float height, float fontSize)
    {
        var textObject = new GameObject(objectName);
        textObject.transform.SetParent(parent, false);
        var text = textObject.AddComponent<TextMeshProUGUI>();
        var rect = textObject.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.zero;
        rect.pivot = Vector2.zero;
        rect.anchoredPosition = new Vector2(x, y);
        rect.sizeDelta = new Vector2(width, height);

        text.text = value;
        text.fontSize = fontSize;
        text.fontStyle = FontStyles.Bold;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;
        text.raycastTarget = false;
        return text;
    }

    private void EnsureDashboardTexture()
    {
        if (_dashboardTexture != null)
            return;

        var currentArtwork = Path.Combine(Plugin.OutputDirectory, "dashboard.png");
        var legacyArtwork = Path.Combine(BepInEx.Paths.PluginPath, "TaikoRecordDashboard", "dashboard.png");
        foreach (var path in new[] { currentArtwork, legacyArtwork })
        {
            if (!File.Exists(path))
                continue;
            try
            {
                if (TryLoadArtwork(File.ReadAllBytes(path)))
                    return;
                Plugin.Instance.Log.LogWarning($"Invalid dashboard artwork: {path}");
            }
            catch (Exception ex)
            {
                Plugin.Instance.Log.LogWarning($"Dashboard artwork could not be loaded: {ex.Message}");
            }
        }

        try
        {
            const string resource = "NijiiroScoreMod.dashboard.png";
            using var stream = typeof(RecordRefreshWatcher).Assembly.GetManifestResourceStream(resource)
                ?? throw new InvalidDataException("The embedded dashboard artwork is missing.");
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            if (!TryLoadArtwork(bytes.ToArray()))
                Plugin.Instance.Log.LogWarning("The embedded dashboard artwork is invalid.");
        }
        catch (Exception ex)
        {
            Plugin.Instance.Log.LogWarning($"Dashboard artwork could not be loaded: {ex.Message}");
        }
    }

    private bool TryLoadArtwork(byte[] bytes)
    {
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            if (!ImageConversion.LoadImage(texture, bytes, true))
                return false;
            _dashboardTexture = texture;
            return true;
        }
        finally
        {
            if (_dashboardTexture != texture)
                UnityEngine.Object.Destroy(texture);
        }
    }

    internal void ReleaseUi()
    {
        if (_uiRoot != null)
            UnityEngine.Object.Destroy(_uiRoot);
        if (_dashboardTexture != null)
            UnityEngine.Object.Destroy(_dashboardTexture);
        ReleaseNumberMaterial();
    }

    private void ReleaseNumberMaterial()
    {
        if (_gameNumberMaterial != null)
            UnityEngine.Object.Destroy(_gameNumberMaterial);
        _gameNumberMaterial = null;
    }

    private void UpdateDashboardValues()
    {
        if (_snapshot == null || _uiRoot == null)
            return;

        for (var i = 0; i < ScoreRanks.Count; i++)
            _dashboardLabels[i].text = _snapshot.ScoreRanks[i].ToString();

        _dashboardLabels[7].text = (_snapshot.Oni.Silver + _snapshot.Ura.Silver).ToString();
        _dashboardLabels[8].text = (_snapshot.Oni.Gold + _snapshot.Ura.Gold).ToString();
        _dashboardLabels[9].text = (_snapshot.Oni.Rainbow + _snapshot.Ura.Rainbow).ToString();
    }

    private static void WriteSnapshot(RecordSnapshot snapshot)
    {
        Directory.CreateDirectory(Plugin.OutputDirectory);
        var json = JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { WriteIndented = true });
        var tempPath = Plugin.OutputPath + ".tmp";
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, Plugin.OutputPath, true);
    }
}

[HarmonyPatch(typeof(Scripts.OutGame.SongSelect.SongSelectSceneUiController), "OpenDifficulty")]
internal static class DifficultySelectOpenPatch
{
    [HarmonyPrefix]
    private static void Prefix()
    {
        if (Plugin.Watcher != null)
            Plugin.Watcher.SetDifficultySelectionOpen(true);
    }
}

[HarmonyPatch(typeof(Scripts.OutGame.SongSelect.SongSelectSceneUiController), "CloseDifficulty")]
internal static class DifficultySelectClosePatch
{
    [HarmonyPrefix]
    private static void Prefix()
    {
        if (Plugin.Watcher != null)
            Plugin.Watcher.SetDifficultySelectionOpen(false);
    }
}

[HarmonyPatch(typeof(Scripts.OutGame.SongSelect.SongSelectNetworkSceneUiController), "OpenDifficulty")]
internal static class NetworkDifficultySelectOpenPatch
{
    [HarmonyPrefix]
    private static void Prefix()
    {
        if (Plugin.Watcher != null)
            Plugin.Watcher.SetDifficultySelectionOpen(true);
    }
}

[HarmonyPatch(typeof(Scripts.OutGame.SongSelect.SongSelectNetworkSceneUiController), "CloseDifficulty")]
internal static class NetworkDifficultySelectClosePatch
{
    [HarmonyPrefix]
    private static void Prefix()
    {
        if (Plugin.Watcher != null)
            Plugin.Watcher.SetDifficultySelectionOpen(false);
    }
}


internal sealed class RecordSnapshot
{
    public DateTimeOffset RefreshedAtLocal { get; set; }
    public string Scene { get; set; } = string.Empty;
    public int SongUidLimit { get; set; }
    public int RecordPlayerNo { get; set; }
    public string[] PlayerRouting { get; set; } = Array.Empty<string>();
    public int ChartRecords { get; set; }
    public int UnrankedMissingMetadata { get; set; }
    public int[] ScoreRanks { get; set; } = new int[7];
    public DifficultyTotals Oni { get; set; } = new();
    public DifficultyTotals Ura { get; set; } = new();
    public List<ChartRecord> Records { get; set; } = new();
}

internal sealed class DifficultyTotals
{
    public int Score1M { get; set; }
    public int Cleared { get; set; }
    public int Silver { get; set; }
    public int Gold { get; set; }
    public int Rainbow { get; set; }
    public int AllGood { get; set; }
}

internal sealed class ChartRecord
{
    public int SongUid { get; set; }
    public string SongId { get; set; } = string.Empty;
    public string SongTitle { get; set; } = string.Empty;
    public string Difficulty { get; set; } = string.Empty;
    public int Score { get; set; }
    public int NijiiroScore { get; set; }
    public int? RankReferenceScore { get; set; }
    public int? Rank { get; set; }
    public string Crown { get; set; } = string.Empty;
    public bool Cleared { get; set; }
    public bool AllGood { get; set; }
}
