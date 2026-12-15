using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

internal sealed class WorldCanvasOverlay : IDisposable
{
    private sealed class Panel
    {
        public RectTransform source;
        public Canvas canvas;
        public RectTransform content;
    }

    private readonly Camera camera;
    private readonly GameObject overlay;
    private readonly List<Panel> panels = new List<Panel>();

    internal Camera ProjectionCamera => camera;

    public WorldCanvasOverlay(Camera camera, IEnumerable<Canvas> canvases)
    {
        this.camera = camera;
        overlay = new GameObject("Vision - Canvas visibles dans le noir", typeof(RectTransform), typeof(Canvas));
        SceneManager.MoveGameObjectToScene(overlay, camera.gameObject.scene);
        Canvas overlayCanvas = overlay.GetComponent<Canvas>();
        overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        overlayCanvas.targetDisplay = camera.targetDisplay;
        overlayCanvas.sortingOrder = -1;
        overlay.AddComponent<GraphicRaycaster>();

        foreach (Canvas canvas in canvases)
        {
            var source = (RectTransform)canvas.transform;
            var content = new GameObject(canvas.name, typeof(RectTransform)).GetComponent<RectTransform>();
            content.gameObject.SetActive(false);
            content.SetParent(overlay.transform, false);
            content.anchorMin = Vector2.zero;
            content.anchorMax = Vector2.zero;
            content.pivot = source.pivot;
            content.sizeDelta = source.rect.size;

            // Garde le Canvas d'origine en place comme ancre et témoin d'activation du pickup.
            while (source.childCount > 0)
                source.GetChild(0).SetParent(content, false);

            panels.Add(new Panel { source = source, canvas = canvas, content = content });
        }

        Canvas.preWillRenderCanvases += UpdatePanels;
    }

    private void UpdatePanels()
    {
        if (overlay == null || camera == null)
            return;

        for (int i = panels.Count - 1; i >= 0; i--)
        {
            Panel panel = panels[i];
            if (panel.canvas == null)
            {
                panel.content.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(panel.content.gameObject);
                panels.RemoveAt(i);
                continue;
            }

            Vector3 screenPoint = camera.WorldToScreenPoint(panel.source.position);
            bool visible = panel.canvas.isActiveAndEnabled && screenPoint.z > 0f;
            if (panel.content.gameObject.activeSelf != visible)
                panel.content.gameObject.SetActive(visible);
            if (!visible)
                continue;

            float halfHeight = camera.orthographic ? camera.orthographicSize :
                Mathf.Max(screenPoint.z, camera.nearClipPlane) * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * 0.5f);
            float pixelsPerUnit = camera.pixelHeight / (2f * halfHeight);
            Vector3 scale = panel.source.lossyScale;
            panel.content.sizeDelta = panel.source.rect.size;
            panel.content.anchoredPosition = new Vector2(screenPoint.x, screenPoint.y);
            panel.content.localScale = new Vector3(Mathf.Abs(scale.x) * pixelsPerUnit,
                Mathf.Abs(scale.y) * pixelsPerUnit, 1f);
        }
    }

    public void Dispose()
    {
        Canvas.preWillRenderCanvases -= UpdatePanels;
        if (overlay == null)
            return;

        overlay.SetActive(false);
        foreach (Panel panel in panels)
        {
            if (panel.source == null)
                continue;

            while (panel.content.childCount > 0)
                panel.content.GetChild(0).SetParent(panel.source, false);
        }

        UnityEngine.Object.Destroy(overlay);
    }
}
