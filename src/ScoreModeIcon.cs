using UnityEngine;
using UnityEngine.UI;

namespace NijiiroScoreMod;

internal sealed class ScoreModeIcon : IDisposable
{
    // Match the dark outer stroke and light inner keyline on RF's score and speed
    // tiles. At the 38-pixel in-game size these come out to ~2 px and ~1 px.
    private const int ArtworkSize = 400;
    private const float CornerRadius = 48f;
    private const float DarkStroke = 20f;
    private const float LightStroke = 9f;
    private static readonly Color32 Dark = new() { r = 38, g = 30, b = 28, a = 255 };
    private static readonly Color32 Light = new() { r = 249, g = 244, b = 232, a = 255 };
    private Texture2D? texture;
    private Sprite? sprite;
    private Image? slot;
    private Image? normal;
    private Image? shinuchi;
    private float nativeNormalAlpha, nativeShinuchiAlpha;
    private bool alphasApplied;

    internal void Render(Image normalIcon, Image shinuchiIcon, int selected, float inactiveAlpha)
    {
        Restore();
        if (!IsAlive(slot) || !IsAlive(sprite) || normal != normalIcon || shinuchi != shinuchiIcon ||
            slot!.rectTransform.parent != shinuchiIcon.rectTransform.parent)
        {
            Detach();
            normal = normalIcon;
            shinuchi = shinuchiIcon;
            slot = CreateSlot(shinuchiIcon);
        }

        nativeNormalAlpha = normalIcon.color.a;
        nativeShinuchiAlpha = shinuchiIcon.color.a;
        alphasApplied = true;
        float dim = Mathf.Clamp01(inactiveAlpha);
        SetAlpha(normalIcon, selected == 0 ? 1f : dim);
        SetAlpha(shinuchiIcon, selected == 1 ? 1f : dim);
        SetAlpha(slot!, selected == 2 ? 1f : dim);
        Align();
    }

    internal bool Align()
    {
        if (!IsAlive(slot) || !IsAlive(sprite) || !IsAlive(normal) || !IsAlive(shinuchi))
            return false;

        var template = shinuchi!.rectTransform;
        var target = slot!.rectTransform;
        if (target.parent != template.parent)
            return false;
        var origin = template.parent.InverseTransformPoint(normal!.rectTransform.position);
        float width = template.rect.width * Mathf.Abs(template.localScale.x);
        float step = template.localPosition.x - origin.x;
        if (step < width * 0.9f)
            step = width + Mathf.Max(4f, width * 0.1f);
        target.anchorMin = template.anchorMin;
        target.anchorMax = template.anchorMax;
        target.pivot = template.pivot;
        target.sizeDelta = template.sizeDelta;
        target.localScale = template.localScale;
        var position = template.anchoredPosition3D;
        position.x += step;
        target.anchoredPosition3D = position;
        return true;
    }

    internal void Restore()
    {
        if (!alphasApplied)
            return;
        if (normal != null)
            SetAlpha(normal, nativeNormalAlpha);
        if (shinuchi != null)
            SetAlpha(shinuchi, nativeShinuchiAlpha);
        alphasApplied = false;
    }

    internal void Detach()
    {
        Restore();
        if (slot != null)
        {
            slot.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(slot.gameObject);
        }
        slot = null;
        normal = shinuchi = null;
    }

    private Image CreateSlot(Image template)
    {
        if (!IsAlive(sprite))
        {
            if (IsAlive(texture))
                UnityEngine.Object.Destroy(texture);
            sprite = CreateSprite();
        }
        var root = new GameObject("NijiiroScoreIcon");
        var image = root.AddComponent<Image>();
        var rect = image.rectTransform;
        var source = template.rectTransform;
        rect.SetParent(source.parent, false);
        var layout = root.AddComponent<LayoutElement>();
        layout.ignoreLayout = true;
        rect.anchorMin = source.anchorMin;
        rect.anchorMax = source.anchorMax;
        rect.pivot = source.pivot;
        rect.sizeDelta = source.sizeDelta;
        rect.localScale = source.localScale;
        rect.localRotation = source.localRotation;
        rect.SetSiblingIndex(source.GetSiblingIndex() + 1);
        image.sprite = sprite;
        image.preserveAspect = true;
        image.raycastTarget = false;
        image.color = template.color;
        return image;
    }

    private static bool IsAlive(UnityEngine.Object? asset) =>
        asset is not null && !asset.WasCollected && asset;

    private static void SetAlpha(Image image, float alpha)
    {
        var color = image.color;
        color.a = alpha;
        image.color = color;
    }

    private Sprite CreateSprite()
    {
        using var resource = typeof(ScoreModeIcon).Assembly.GetManifestResourceStream("NijiiroScoreMod.NijiiroScoreIcon.png")
            ?? throw new InvalidDataException("Nijiiro score icon is missing.");
        using var bytes = new MemoryStream();
        resource.CopyTo(bytes);
        var image = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!ImageConversion.LoadImage(image, bytes.ToArray(), false))
        {
            UnityEngine.Object.Destroy(image);
            throw new InvalidDataException("Nijiiro score icon could not be decoded.");
        }
        try
        {
            Color32[] artwork = image.GetPixels32();
            var framed = FrameArtwork(artwork, image.width, image.height);
            texture = new Texture2D(ArtworkSize, ArtworkSize, TextureFormat.RGBA32, false);
            texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
            texture.SetPixels32(framed);
            texture.Apply(false, true);
            var result = Sprite.Create(texture, new Rect(0, 0, ArtworkSize, ArtworkSize), new Vector2(0.5f, 0.5f), 100);
            result.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return result;
        }
        finally
        {
            UnityEngine.Object.Destroy(image);
        }
    }

    internal static Color32[] FrameArtwork(Color32[] source, int width, int height)
    {
        var output = new Color32[ArtworkSize * ArtworkSize];
        const float inset = DarkStroke + LightStroke;
        const float innerSize = ArtworkSize - 2 * inset;
        const float center = ArtworkSize / 2f;
        for (int y = 0; y < ArtworkSize; y++)
        {
            for (int x = 0; x < ArtworkSize; x++)
            {
                float dx = Math.Abs(x + 0.5f - center);
                float dy = Math.Abs(y + 0.5f - center);
                float outer = Coverage(dx, dy, 0);
                if (outer == 0)
                    continue;
                float keyline = Coverage(dx, dy, DarkStroke);
                float art = Coverage(dx, dy, inset);
                int sx = Math.Clamp((int)((x + 0.5f - inset) * width / innerSize), 0, width - 1);
                int sy = Math.Clamp((int)((y + 0.5f - inset) * height / innerSize), 0, height - 1);
                Color32 background = Mix(Dark, Light, keyline);
                Color32 pixel = Mix(background, source[sy * width + sx], art);
                pixel.a = (byte)Math.Round(255 * outer);
                output[y * ArtworkSize + x] = pixel;
            }
        }
        return output;
    }

    private static Color32 Mix(Color32 from, Color32 to, float amount) => new()
    {
        r = (byte)(from.r + (to.r - from.r) * amount + 0.5f),
        g = (byte)(from.g + (to.g - from.g) * amount + 0.5f),
        b = (byte)(from.b + (to.b - from.b) * amount + 0.5f)
    };

    private static float Coverage(float dx, float dy, float inset)
    {
        const float cornerCenter = ArtworkSize / 2f - CornerRadius;
        float x = dx - cornerCenter;
        float y = dy - cornerCenter;
        float outsideX = Math.Max(0, x);
        float outsideY = Math.Max(0, y);
        float distance = MathF.Sqrt(outsideX * outsideX + outsideY * outsideY)
            + Math.Min(0, Math.Max(x, y)) - (CornerRadius - inset);
        return Math.Clamp(0.5f - distance, 0f, 1f);
    }

    public void Dispose()
    {
        Detach();
        if (sprite != null)
            UnityEngine.Object.Destroy(sprite);
        if (texture != null)
            UnityEngine.Object.Destroy(texture);
        sprite = null;
        texture = null;
    }
}
