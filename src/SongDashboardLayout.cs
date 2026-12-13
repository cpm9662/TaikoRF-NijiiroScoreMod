using HarmonyLib;
using Scripts.OutGame.SongSelect;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NijiiroScoreMod;

internal sealed class SongDashboardLayout
{
    internal static readonly Vector2 ArtworkSize = new(600f, 356f);
    private RectTransform? bestBoard;
    private RectTransform? nameplate;
    private Canvas? bestCanvas;
    private Canvas? nameplateCanvas;
    private SongSelectSceneUiController? controller;
    private int sceneHandle = -1;
    private int nextLookupFrame;

    [HarmonyPatch(typeof(SongSelectSceneUiController), nameof(SongSelectSceneUiController.Setup))]
    private static class BindSongSelect
    {
        [HarmonyPostfix]
        private static void Postfix(SongSelectSceneUiController __instance) =>
            Plugin.Watcher?.BindSongDashboard(__instance);
    }

    internal void Bind(SongSelectSceneUiController view)
    {
        controller = view;
        bestBoard = nameplate = null;
        bestCanvas = nameplateCanvas = null;
        nextLookupFrame = 0;
    }

    internal bool Position(Canvas overlay, RectTransform panel)
    {
        if (!FindReferences())
            return false;

        var root = overlay.transform.TryCast<RectTransform>();
        if (root is null || !TryGetBounds(bestBoard!, bestCanvas!, root, out var best) ||
            !TryGetBounds(nameplate!, nameplateCanvas!, root, out var plate) || best.width <= 0f)
            return false;

        float gap = Mathf.Max(0f, plate.yMin - best.yMax);
        float width = best.width / panel.localScale.x;
        panel.sizeDelta = new Vector2(width, width * ArtworkSize.y / ArtworkSize.x);
        panel.anchorMin = panel.anchorMax = root.pivot;
        panel.pivot = new Vector2(0f, 1f);
        panel.anchoredPosition = new Vector2(best.xMin, best.yMin - gap);
        return true;
    }

    private bool FindReferences()
    {
        int activeScene = SceneManager.GetActiveScene().handle;
        if (activeScene != sceneHandle)
        {
            sceneHandle = activeScene;
            bestBoard = nameplate = null;
            bestCanvas = nameplateCanvas = null;
            nextLookupFrame = 0;
        }

        if (bestBoard && nameplate && bestCanvas && nameplateCanvas)
            return true;
        if (Time.frameCount < nextLookupFrame)
            return false;
        nextLookupFrame = Time.frameCount + 10;

        var view = controller;
        if (view is null || view.WasCollected)
            return false;

        var boards = view.scoreBoards;
        var players = view.UiDonPlayers?.DonPlayers;
        if (boards is null || boards.Count == 0 || players is null || players.Count == 0)
            return false;

        var boardRect = boards[0]?.backgroundRectTransform;
        var plateRect = players[0]?.Nameplate?.background?.rectTransform;
        if (!boardRect || !plateRect || boardRect!.gameObject.scene.handle != activeScene)
            return false;

        bestBoard = boardRect;
        nameplate = plateRect;
        bestCanvas = bestBoard.GetComponentInParent<Canvas>()?.rootCanvas;
        nameplateCanvas = nameplate!.GetComponentInParent<Canvas>()?.rootCanvas;
        return bestCanvas && nameplateCanvas;
    }

    private static bool TryGetBounds(RectTransform source, Canvas sourceCanvas, RectTransform root, out Rect bounds)
    {
        var camera = sourceCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : sourceCanvas.worldCamera;
        var rect = source.rect;
        Vector2 min = new(float.PositiveInfinity, float.PositiveInfinity);
        Vector2 max = new(float.NegativeInfinity, float.NegativeInfinity);
        for (int corner = 0; corner < 4; corner++)
        {
            var point = new Vector3((corner & 1) == 0 ? rect.xMin : rect.xMax,
                (corner & 2) == 0 ? rect.yMin : rect.yMax, 0f);
            var screen = RectTransformUtility.WorldToScreenPoint(camera, source.TransformPoint(point));
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, null, out var local))
            {
                bounds = default;
                return false;
            }
            min = Vector2.Min(min, local);
            max = Vector2.Max(max, local);
        }
        bounds = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        return true;
    }
}
