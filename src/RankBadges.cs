using BepInEx.Logging;
using Scripts.OutGame.SongSelect;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace NijiiroScoreMod;

internal sealed class RankBadges : IDisposable
{
    private static readonly byte[] PngSignature = { 137, 80, 78, 71, 13, 10, 26, 10 };

    private const string AtlasResource = "NijiiroScoreMod.ScoreRank.png";
    private readonly ManualLogSource log;
    private readonly Sprite?[] sprites = new Sprite?[ScoreRanks.Count];
    private readonly Dictionary<int, OriginalIcon> originals = new();
    private readonly Dictionary<int, Image> panelOverlays = new();
    private Texture2D? texture;
    private bool loadFailed;

    private record OriginalIcon(Image Image, Sprite? Override, Image.Type Type, bool PreserveAspect, Sprite Badge);

    public RankBadges(ManualLogSource log)
    {
        this.log = log;
    }

    internal Sprite? GetBadge(int rank)
    {
        if (rank < 0 || rank >= sprites.Length || loadFailed)
            return null;

        // Unity can unload generated assets when the song-select scene is torn down.
        if (!IsAlive(texture) || !IsAlive(sprites[rank]))
        {
            ReleaseAssets();
            Load();
        }
        return sprites[rank];
    }

    private static bool IsAlive(Object? asset) =>
        asset is not null && !asset.WasCollected && asset;

    public void RefreshPanel(DifficultyScorePanel panel, int rank)
    {
        // Some board prefabs put the Shinuchi mark in a separate Image. Reuse it
        // when it can be identified without replacing the row's background.
        foreach (var image in panel.GetComponentsInChildren<Image>(true))
        {
            if (image.gameObject == panel.gameObject || !image.gameObject.activeSelf ||
                !image.enabled || !IsShinuchiIcon(image))
                continue;

            Restore(image);
            Apply(image, rank);
            if (panelOverlays.TryGetValue(panel.GetInstanceID(), out var previous) && IsAlive(previous))
                previous.enabled = false;
            return;
        }

        int key = panel.GetInstanceID();
        var badge = GetBadge(rank);
        if (!panelOverlays.TryGetValue(key, out var overlay) || !IsAlive(overlay))
        {
            if (!badge || !panel.tmpro)
                return;

            foreach (var entry in panelOverlays.ToArray())
            {
                if (!IsAlive(entry.Value))
                    panelOverlays.Remove(entry.Key);
            }

            overlay = new GameObject("TaikoScoreRankBadge").AddComponent<Image>();
            var parent = panel.tmpro.rectTransform;
            var rect = overlay.rectTransform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0, 0.5f);
            rect.pivot = new Vector2(1, 0.5f);
            rect.anchoredPosition = new Vector2(-2, 0);
            float size = Mathf.Clamp(parent.rect.height, 12, 36);
            rect.sizeDelta = new Vector2(size, size);
            overlay.preserveAspect = true;
            overlay.raycastTarget = false;
            panelOverlays[key] = overlay;
        }

        overlay.sprite = badge;
        overlay.enabled = badge != null;
    }

    private static bool IsShinuchiIcon(Image image)
    {
        var sprite = image.sprite;
        return IsIconName(image.gameObject.name) || (sprite && IsIconName(sprite!.name));
    }

    private static bool IsIconName(string name)
    {
        return (name.Contains("shinuchi", StringComparison.OrdinalIgnoreCase)
                || name.Contains("shinuti", StringComparison.OrdinalIgnoreCase)
                || name.Contains("真打", StringComparison.Ordinal))
            && !name.Contains("background", StringComparison.OrdinalIgnoreCase)
            && !name.Contains("panel", StringComparison.OrdinalIgnoreCase);
    }

    internal void RefreshDetailIcon(Image image, int rank)
    {
        if (!IsAlive(image))
            return;

        var badge = GetBadge(rank);
        if (badge && originals.TryGetValue(image.GetInstanceID(), out var original) &&
            original.Badge == badge && image.overrideSprite == badge)
            return;

        Restore(image);
        if (badge)
            Apply(image, badge!);
    }

    private void Apply(Image? image, int rank)
    {
        if (!IsAlive(image))
            return;
        var badge = GetBadge(rank);
        if (badge)
            Apply(image!, badge!);
    }

    private void Apply(Image image, Sprite badge)
    {
        foreach (var entry in originals.ToArray())
        {
            if (!IsAlive(entry.Value.Image))
                originals.Remove(entry.Key);
        }

        var current = image.overrideSprite;
        originals[image.GetInstanceID()] =
            new OriginalIcon(image, current == image.sprite ? null : current, image.type, image.preserveAspect, badge);
        image.type = Image.Type.Simple;
        image.preserveAspect = true;
        image.overrideSprite = badge;
    }

    public void Restore(Image? image)
    {
        if (!IsAlive(image) || !originals.Remove(image!.GetInstanceID(), out var original))
            return;
        Restore(original);
    }

    private static void Restore(OriginalIcon original)
    {
        if (IsAlive(original.Image))
        {
            var current = original.Image.overrideSprite;
            bool ownsOverride = IsAlive(original.Badge)
                ? current == original.Badge
                : !IsAlive(current) || current == original.Image.sprite;
            if (!ownsOverride)
                return;

            original.Image.overrideSprite = IsAlive(original.Override) ? original.Override : null;
            original.Image.type = original.Type;
            original.Image.preserveAspect = original.PreserveAspect;
        }
    }

    private void Load()
    {
        try
        {
            using var stream = typeof(RankBadges).Assembly.GetManifestResourceStream(AtlasResource)
                ?? throw new InvalidDataException("The embedded rank atlas is missing.");
            using var data = new MemoryStream();
            stream.CopyTo(data);
            var bytes = data.ToArray();
            if (!bytes.AsSpan().StartsWith(PngSignature))
                throw new InvalidDataException("Expected a PNG file.");

            texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
            if (!ImageConversion.LoadImage(texture, bytes, true) || texture.height % sprites.Length != 0)
                throw new InvalidDataException("Expected seven equal-height rows in a vertical atlas.");

            texture.wrapMode = TextureWrapMode.Clamp;
            int rowHeight = texture.height / sprites.Length;
            for (int row = 0; row < sprites.Length; row++)
            {
                int y = (sprites.Length - 1 - row) * rowHeight;
                sprites[row] = Sprite.Create(texture, new Rect(0, y, texture.width, rowHeight),
                    new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
                if (!sprites[row])
                    throw new InvalidDataException($"Could not create the sprite for row {row + 1}.");
                sprites[row]!.hideFlags = HideFlags.DontUnloadUnusedAsset;
            }
            log.LogInfo($"Loaded embedded rank atlas ({texture.width}x{texture.height}).");
        }
        catch (Exception error)
        {
            loadFailed = true;
            ReleaseAssets();
            log.LogWarning($"Could not load the embedded rank atlas: {error.Message}");
        }
    }

    public void Dispose()
    {
        foreach (var original in originals.Values)
            Restore(original);
        originals.Clear();
        foreach (var overlay in panelOverlays.Values)
        {
            if (IsAlive(overlay))
                Object.Destroy(overlay.gameObject);
        }
        panelOverlays.Clear();
        ReleaseAssets();
    }

    private void ReleaseAssets()
    {
        foreach (var sprite in sprites)
        {
            if (IsAlive(sprite))
                Object.Destroy(sprite);
        }
        Array.Clear(sprites, 0, sprites.Length);
        if (IsAlive(texture))
            Object.Destroy(texture);
        texture = null;
    }
}
