using System.Collections.Generic;
using UnityEngine;

namespace Lilja.ScreenManagement
{
    /// <summary>
    /// 背面への入力を遮るためのユーティリティクラス。
    /// </summary>
    public static class CanvasOrderUtility
    {
        private static readonly List<Canvas> _canvasBuffer = new(16);

        /// <summary>
        /// 最前面の画面の背後への入力を遮断するための、描画を伴わない不可視のレイキャストブロッカーを生成します。
        /// </summary>
        /// <param name="rootObjects">背面遮断を行う画面のルートオブジェクト群</param>
        public static void CreateBehindRaycastBlocker(GameObject[] rootObjects)
        {
            if (rootObjects == null || rootObjects.Length == 0)
            {
                return;
            }

            _canvasBuffer.Clear();

            foreach (var root in rootObjects)
            {
                if (root == null)
                {
                    continue;
                }
                root.GetComponentsInChildren(true, _canvasBuffer);
            }

            if (_canvasBuffer.Count == 0)
            {
                return;
            }

            Canvas targetCanvas = null;
            var minOrder = int.MaxValue;

            foreach (var canvas in _canvasBuffer)
            {
                if (canvas.renderMode == RenderMode.WorldSpace)
                {
                    continue;
                }

                if (canvas.sortingOrder < minOrder)
                {
                    minOrder = canvas.sortingOrder;
                    targetCanvas = canvas;
                }
            }

            _canvasBuffer.Clear();

            if (targetCanvas == null)
            {
                return;
            }

            var blocker = new GameObject("RaycastBlocker", typeof(RectTransform));
            blocker.transform.SetParent(targetCanvas.transform, false);
            blocker.transform.SetAsFirstSibling();

            var rect = blocker.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.sizeDelta = Vector2.zero;
            rect.anchoredPosition = Vector2.zero;

            var graphic = blocker.AddComponent<InvisibleGraphic>();
            graphic.raycastTarget = true;
        }
    }
}
