using System.Collections.Generic;
using UnityEngine;

namespace Lilja.ScreenManagement
{
    /// <summary> Canvas の描画の順 </summary>
    internal static class CanvasOrder
    {
        // Canvas の描画の順は「通し番号 × 100 + その中での順」。Unity の上限が 32767 なので、通し番号は 326 まで。
        // 通し番号は、スタックの下から順に、Session のシーンと Layer に1つずつ付ける
        private const int OrdersPerSerial = 100;
        private const int MaxSerial = 326;

        public static void RequireSerial(int serial)
        {
            if (serial > MaxSerial)
            {
                throw new ScreenOperationException(
                    $"描画の順を使い切りました。スタックにある Session のシーンと Layer は、合わせて {MaxSerial + 1} までです。"
                );
            }
        }

        /// <summary> Canvas に、元の順を保ったまま、通し番号の範囲の順を付ける </summary>
        // 経緯: layer-serial-order / テスト: Canvas_order_follows_layer_serial_across_sessions
        public static void Apply(string owner, GameObject[] roots, int serial)
        {
            var canvases = new List<Canvas>();
            foreach (var root in roots)
            {
                canvases.AddRange(root.GetComponentsInChildren<Canvas>(true));
            }

            if (canvases.Count > OrdersPerSerial)
            {
                throw new ScreenOperationException(
                    $"{owner}に Canvas が {canvases.Count} 個あります。1つのシーン、1つのプレハブに置ける Canvas は {OrdersPerSerial} 個までです。"
                );
            }

            canvases.Sort((x, y) => x.sortingOrder.CompareTo(y.sortingOrder));
            for (var i = 0; i < canvases.Count; i++)
            {
                if (canvases[i].renderMode != RenderMode.WorldSpace)
                {
                    canvases[i].overrideSorting = true;
                    canvases[i].sortingOrder = serial * OrdersPerSerial + i;
                }
            }
        }
    }
}
