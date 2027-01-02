#nullable enable
using System.Collections.Generic;
using UnityEngine;

namespace Lilja.ScreenManagement
{
    /// <summary> Canvas の描画の順 </summary>
    internal static class CanvasOrder
    {
        // Canvas の描画の順は「Layer の番号 × 100 + その中での順」。Unity の上限が 32767 なので、番号は 326 まで
        private const int MaxLayerNumber = 326;
        private const int OrdersPerLayer = 100;

        /// <summary> 描画の順を付けられる段かを確かめる </summary>
        // 経緯: unify-session-layer / テスト: Screen_can_be_shown_up_to_the_last_layer, Session_cannot_be_called_when_no_layer_number_is_left
        public static void RequireWithinLimit(Layer layer)
        {
            if (layer.Number > MaxLayerNumber)
            {
                throw new ScreenOperationException(
                    $"Layer は、スタック全体で {MaxLayerNumber + 1} 段までです。これより手前には、Screen も Session も重ねられません。Next をたどりすぎていないかを確かめてください。"
                );
            }
        }

        /// <summary> Canvas に、元の順を保ったまま、載っている Layer の範囲の順を付ける </summary>
        // 経緯: layer-serial-order / テスト: Canvas_order_follows_layer_number_across_sessions
        public static void Apply(string owner, GameObject[] roots, Layer layer)
        {
            var canvases = new List<Canvas>();
            foreach (var root in roots)
            {
                foreach (var canvas in root.GetComponentsInChildren<Canvas>(true))
                {
                    if (HasOwnOrder(canvas))
                    {
                        canvases.Add(canvas);
                    }
                }
            }

            if (canvases.Count > OrdersPerLayer)
            {
                throw new ScreenOperationException(
                    $"{owner}に、sortingOrder を付け直す Canvas が {canvases.Count} 個あります。1つのシーン、1つのプレハブに {OrdersPerLayer} 個までです。"
                );
            }

            canvases.Sort((x, y) => x.sortingOrder.CompareTo(y.sortingOrder));
            var order = layer.Number * OrdersPerLayer;
            var previous = 0;
            for (var i = 0; i < canvases.Count; i++)
            {
                var original = canvases[i].sortingOrder;
                // 元が同じ値なら、同じ値にする。別の値にすると、Unity が決めていた前後と、逆になることがある
                // 経緯: preserve-canvas-order / テスト: Canvases_with_same_order_stay_at_same_order
                if (i > 0 && original != previous)
                {
                    order++;
                }

                canvases[i].sortingOrder = order;
                previous = original;
            }
        }

        /// <summary> 自分の順で描かれる Canvas か。World Space の Canvas と、親の中で描かれる入れ子の Canvas は違う </summary>
        private static bool HasOwnOrder(Canvas canvas)
        {
            // rootCanvas は使わない。非アクティブな間は、入れ子でも自分自身を返す
            // 経緯: preserve-canvas-order / テスト: Inactive_nested_canvas_with_override_sorting_gets_layer_order, World_space_canvas_keeps_its_order
            var top = canvas.GetComponentsInParent<Canvas>(true)[^1];
            // 入れ子の Canvas に overrideSorting を付けて、順を付けることはしない。親の中での前後と、親の切り抜きが、効かなくなる
            // 経緯: preserve-canvas-order / テスト: Nested_canvas_is_still_sorted_inside_its_parent, Nested_canvas_in_rect_mask_is_still_clipped
            return top.renderMode != RenderMode.WorldSpace
                && (canvas == top || canvas.overrideSorting);
        }
    }
}
