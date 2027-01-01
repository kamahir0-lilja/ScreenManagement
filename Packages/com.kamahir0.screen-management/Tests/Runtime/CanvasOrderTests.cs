using System;
using System.Collections;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Lilja.ScreenManagement.Tests
{
    /// <summary>
    /// 1つのプレハブの中に、いろいろな Canvas があるときの、順の付け方のテスト。
    /// 画素では確かめられない（-nographics で動かす）ので、描画を決める値で確かめる。
    /// </summary>
    public sealed class CanvasOrderTests : ScreenManagementTestBase
    {
        /// <summary>
        /// Screen を一番奥の Layer に出し、渡した関数で確かめて、閉じる。この Layer の順は、100 から。
        /// </summary>
        private static async UniTask Show(Action<GameObject> build, Action<ProbeScreen> check)
        {
            var screen = new ProbeScreen(
                "S",
                new EventLog(),
                TestPrefabs.Custom("CanvasOrder", root => BuildActive(root, build))
            );
            var session = new ScriptSession(
                async (s, _, _) =>
                {
                    await s.NewLayer().ShowAsync(screen, "a");
                    check(screen);
                    return "end";
                }
            );
            await TestAsync.Result(session.CallAsync(TestContext.Create(), "args"), "結果");
        }

        // 雛形の置き場は非アクティブ。その下では overrideSorting を付けても効かないので、作る間だけ外に出す
        private static void BuildActive(GameObject root, Action<GameObject> build)
        {
            var holder = root.transform.parent;
            root.transform.SetParent(null, false);
            build(root);
            root.transform.SetParent(holder, false);
        }

        private static Canvas AddCanvas(
            GameObject parent,
            string name,
            int order = 0,
            RenderMode mode = RenderMode.ScreenSpaceOverlay
        )
        {
            // 入れ子にした後では、renderMode が親の Canvas に効く。自分の値にするため、先に付ける
            var canvas = new GameObject(name, typeof(RectTransform)).AddComponent<Canvas>();
            canvas.renderMode = mode;
            canvas.sortingOrder = order;
            canvas.transform.SetParent(parent.transform, false);
            return canvas;
        }

        /// <summary> 自分で順を決めている（overrideSorting を付けた）、入れ子の Canvas を足す </summary>
        private static Canvas AddOverridingCanvas(
            Canvas parent,
            string name,
            int order,
            RenderMode mode = RenderMode.ScreenSpaceOverlay
        )
        {
            var canvas = AddCanvas(parent.gameObject, name, 0, mode);
            canvas.overrideSorting = true;
            canvas.sortingOrder = order;
            return canvas;
        }

        private static Canvas Find(ProbeScreen screen, string path) =>
            screen.Child(path).GetComponent<Canvas>();

        [UnityTest]
        public IEnumerator Nested_canvas_is_still_sorted_inside_its_parent() =>
            UniTask.ToCoroutine(() =>
                Show(
                    root =>
                    {
                        var parent = AddCanvas(root, "Parent", 3);
                        AddCanvas(parent.gameObject, "Nested");
                    },
                    screen =>
                    {
                        Assert.AreEqual(100, Find(screen, "Parent").sortingOrder);
                        Assert.IsFalse(
                            Find(screen, "Parent/Nested").overrideSorting,
                            "付けると、親の Canvas の中で後ろに並ぶ UI より、手前に描かれる"
                        );
                    }
                )
            );

        [UnityTest]
        public IEnumerator Nested_canvas_in_rect_mask_is_still_clipped() =>
            UniTask.ToCoroutine(() =>
                Show(
                    root =>
                    {
                        var parent = AddCanvas(root, "Parent");
                        var viewport = new GameObject("Viewport", typeof(RectTransform));
                        viewport.transform.SetParent(parent.transform, false);
                        viewport.AddComponent<RectMask2D>();
                        AddCanvas(viewport, "Content").gameObject.AddComponent<Image>();
                    },
                    screen =>
                        Assert.AreSame(
                            screen.Child("Parent/Viewport").GetComponent<RectMask2D>(),
                            MaskUtilities.GetRectMaskForClippable(
                                screen.Child("Parent/Viewport/Content").GetComponent<Image>()
                            ),
                            "入れ子の Canvas の中の UI も、切り抜かれる"
                        )
                )
            );

        [UnityTest]
        public IEnumerator Canvases_with_same_order_stay_at_same_order() =>
            UniTask.ToCoroutine(async () =>
            {
                CollectionAssert.AreEqual(new[] { 101, 101, 100 }, await Reorder(1, 1, 0));
                CollectionAssert.AreEqual(
                    new[] { 102, 100, 100, 101, 101 },
                    await Reorder(50, -3, -3, 7, 7)
                );
                // 数が多いと、並べ替えのやり方が変わる
                CollectionAssert.AreEqual(
                    Array.ConvertAll(new int[20], _ => 100),
                    await Reorder(new int[20])
                );
            });

        /// <summary> 渡した順の Canvas を、並べて持つ Screen を出し、付いた順を返す </summary>
        private static async UniTask<List<int>> Reorder(params int[] orders)
        {
            var result = new List<int>();
            await Show(
                root =>
                {
                    for (var i = 0; i < orders.Length; i++)
                    {
                        AddCanvas(root, $"Canvas{i}", orders[i]);
                    }
                },
                screen =>
                {
                    foreach (var canvas in screen.Canvases)
                    {
                        result.Add(canvas.sortingOrder);
                    }
                }
            );
            return result;
        }

        [UnityTest]
        public IEnumerator Inactive_nested_canvas_with_override_sorting_gets_layer_order() =>
            UniTask.ToCoroutine(() =>
                Show(
                    root =>
                    {
                        var parent = AddCanvas(root, "Parent");
                        AddOverridingCanvas(parent, "Shown", 7);
                        // 非アクティブの間、入れ子の Canvas の renderMode は、自分の値になる
                        AddOverridingCanvas(parent, "Hidden", 8, RenderMode.WorldSpace)
                            .gameObject.SetActive(false);
                    },
                    screen =>
                    {
                        Assert.AreEqual(100, Find(screen, "Parent").sortingOrder);
                        Assert.AreEqual(101, Find(screen, "Parent/Shown").sortingOrder);

                        // 後で表示しても、この Layer の順にいる
                        var hidden = Find(screen, "Parent/Hidden");
                        hidden.gameObject.SetActive(true);
                        Assert.IsTrue(hidden.overrideSorting);
                        Assert.AreEqual(102, hidden.sortingOrder);
                    }
                )
            );

        [UnityTest]
        public IEnumerator World_space_canvas_keeps_its_order() =>
            UniTask.ToCoroutine(() =>
                Show(
                    root =>
                    {
                        var world = AddCanvas(root, "World", 5, RenderMode.WorldSpace);
                        AddOverridingCanvas(world, "Shown", 6);
                        AddOverridingCanvas(world, "Hidden", 7).gameObject.SetActive(false);
                        AddCanvas(root, "Overlay", 10);
                    },
                    screen =>
                    {
                        Assert.AreEqual(5, Find(screen, "World").sortingOrder);
                        Assert.AreEqual(6, Find(screen, "World/Shown").sortingOrder);
                        Assert.AreEqual(7, Find(screen, "World/Hidden").sortingOrder);
                        Assert.AreEqual(
                            100,
                            Find(screen, "Overlay").sortingOrder,
                            "World Space の Canvas は、順の番号を使わない"
                        );
                    }
                )
            );

        [UnityTest]
        public IEnumerator Nested_canvases_do_not_count_toward_the_limit() =>
            UniTask.ToCoroutine(() =>
                Show(
                    root =>
                    {
                        var parent = AddCanvas(root, "Parent");
                        for (var i = 0; i < 100; i++)
                        {
                            AddCanvas(parent.gameObject, $"Nested{i}");
                        }
                    },
                    screen => Assert.AreEqual(100, Find(screen, "Parent").sortingOrder)
                )
            );
    }
}
