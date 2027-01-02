#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Lilja.ScreenManagement.Tests
{
    /// <summary>
    /// Session の中の Layer と Screen の動作のテスト。
    /// </summary>
    public sealed class LayerTests : ScreenManagementTestBase
    {
        /// <summary>
        /// Session を開き、中身を渡した関数で動かす。関数が終わると Session も閉じる。
        /// </summary>
        private static UniTask<string> Run(
            SessionContext context,
            Func<ScriptSession, CancellationToken, UniTask> body
        )
        {
            var session = new ScriptSession(
                async (s, _, cancellationToken) =>
                {
                    await body(s, cancellationToken);
                    return "end";
                }
            );
            return session.CallAsync(context, "args");
        }

        [UnityTest]
        public IEnumerator Screens_are_listed_from_back_to_front() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var back = new ProbeScreen("Back", log);
                var middle = new ProbeScreen("Middle", log);
                var front = new ProbeScreen("Front", log);

                var task = Run(context, async (session, _) =>
                {
                    Assert.AreEqual(0, session.Screens.Count);
                    var backLayer = session.NewLayer();
                    var middleLayer = session.NewLayer();
                    var frontLayer = session.NewLayer();
                    Assert.AreEqual(0, session.Screens.Count, "段を取っただけでは、増えない");
                    Assert.IsNull(back.Layer, "出す前は、Layer は無い");

                    // 出した順に関係なく、奥から並ぶ
                    await frontLayer.ShowAsync(front, "f");
                    await backLayer.ShowAsync(back, "b");
                    await middleLayer.ShowAsync(middle, "m");
                    CollectionAssert.AreEqual(new[] { back, middle, front }, session.Screens);
                    Assert.IsFalse(
                        session.Screens is IList<ScreenBase> { IsReadOnly: false },
                        "一覧は、書き込めない"
                    );
                    Assert.AreEqual((Layer)middleLayer, middle.Layer);

                    await middleLayer.CloseAsync();
                    CollectionAssert.AreEqual(new[] { back, front }, session.Screens);
                    Assert.IsNull(middle.Layer, "閉じた Screen に、Layer は無い");
                });
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Screens_are_empty_after_session_closes() =>
            UniTask.ToCoroutine(async () =>
            {
                var context = TestContext.Create();
                var screen = new ProbeScreen("S", new EventLog());
                ScriptSession? held = null;

                var task = Run(context, async (session, _) =>
                {
                    held = session;
                    await session.NewLayer().ShowAsync(screen, "a");
                    Assert.AreEqual(1, session.Screens.Count);
                });
                await TestAsync.Result(task, "結果");

                Assert.AreEqual(0, held!.Screens.Count, "Session が閉じたら、Screen も閉じる");
            });

        [UnityTest]
        public IEnumerator Reading_next_layer_changes_nothing() =>
            UniTask.ToCoroutine(async () =>
            {
                var context = TestContext.Create();
                var content = new ProbeScreen("Content", new EventLog());
                var popup = new ProbeScreen("Popup", new EventLog());

                var task = Run(context, async (session, _) =>
                {
                    var first = session.ReadNextLayer();
                    Assert.AreEqual(first, session.ReadNextLayer(), "続けて読んでも、同じ段");
                    Assert.IsTrue(first == session.ReadNextLayer());
                    Assert.AreNotEqual(first, first.Next);
                    Assert.AreEqual("Layer", first.ToString(), "番号は見せない");

                    await session.Show(first, content, "c");
                    var second = session.ReadNextLayer();
                    Assert.AreEqual(first.Next, second, "出すと、次の段に進む");

                    // 間を空けて出しても、一番手前の次になる
                    await session.Show(second.Next, popup, "p");
                    Assert.AreEqual(second.Next.Next, session.ReadNextLayer());

                    await session.Close(second.Next);
                    Assert.AreEqual(second, session.ReadNextLayer(), "閉じると、戻る");
                });
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Next_layer_can_be_read_only_while_session_runs() =>
            UniTask.ToCoroutine(async () =>
            {
                var session = new NextLayerReader();
                Assert.IsInstanceOf<ScreenOperationException>(session.Read(), "呼ばれる前");

                await TestAsync.Result(session.CallAsync(TestContext.Create(), "a"), "結果");

                Assert.IsInstanceOf<ScreenOperationException>(session.OnLoaded, "シーンのフック");
                Assert.IsNull(session.OnRun, "中身の中では、読める");
                Assert.IsInstanceOf<ScreenOperationException>(session.Read(), "閉じた後");
            });

        /// <summary> 次の段を、いろいろな時期に読む Session </summary>
        private sealed class NextLayerReader : Session<string, string>
        {
            public Exception? OnLoaded { get; private set; }

            public Exception? OnRun { get; private set; }

            /// <returns> 読んだときの例外。読めたら null </returns>
            public Exception? Read()
            {
                try
                {
                    _ = NextLayer;
                    return null;
                }
                catch (Exception exception)
                {
                    return exception;
                }
            }

            protected override void OnSceneLoaded() => OnLoaded = Read();

            protected override UniTask<string> RunAsync(string args, CancellationToken token)
            {
                OnRun = Read();
                return UniTask.FromResult("end");
            }
        }

        [UnityTest]
        public IEnumerator Popups_shown_on_next_layer_stack_up() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var content = new ProbeScreen("Content", log, TestPrefabs.Canvases(1));
                var first = new ProbeScreen("First", log, TestPrefabs.Canvases(1));
                var second = new ProbeScreen("Second", log, TestPrefabs.Canvases(1));

                var task = Run(context, async (session, token) =>
                {
                    await session.Show(session.ReadNextLayer(), content, "c");
                    var onFirst = session.ShowAndWait(session.ReadNextLayer(), first, "1", token);
                    await TestAsync.Until(() => !context.IsOperating, "1枚目");
                    var onSecond = session.ShowAndWait(session.ReadNextLayer(), second, "2", token);
                    await TestAsync.Until(() => !context.IsOperating, "2枚目");

                    CollectionAssert.AreEqual(new[] { content, first, second }, session.Screens);
                    Assert.Less(
                        first.Canvases[0].sortingOrder,
                        second.Canvases[0].sortingOrder,
                        "後から出した方が、手前になる"
                    );

                    second.Finish("2");
                    Assert.AreEqual("2", await TestAsync.Result(onSecond, "2枚目の結果"));
                    CollectionAssert.AreEqual(new[] { content, first }, session.Screens);
                    first.Finish("1");
                    Assert.AreEqual("1", await TestAsync.Result(onFirst, "1枚目の結果"));
                    CollectionAssert.AreEqual(new[] { content }, session.Screens);
                });
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Screen_keeps_its_session_and_layer_until_it_closes() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var screen = new ProbeScreen("S", log);

                void AssertNotShown(string when)
                {
                    Assert.IsNull(screen.Session, when);
                    Assert.IsNull(screen.Layer, when);
                    Assert.IsNull(screen.Context, when);
                }

                AssertNotShown("出る前");
                var task = Run(context, async (session, cancellationToken) =>
                {
                    var layer = session.NewLayer();
                    await layer.ShowAsync(screen, "a");

                    void AssertShown(string when)
                    {
                        Assert.AreSame(session, screen.Session, when);
                        Assert.AreEqual((Layer)layer, screen.Layer, when);
                        Assert.AreSame(screen, layer.Current, when);
                        Assert.AreSame(context, screen.Context, when);
                    }

                    AssertShown("出ている間");

                    // 背後をアンロードする Session を呼ぶ
                    var upper = new ProbeScreen("U", log) { AloneMode = BelowMode.Unload };
                    var upperTask = upper.CallAsync(session, "u", cancellationToken);
                    await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");
                    Assert.IsFalse(
                        screen.HasPrefabInstance,
                        "インスタンスは、アンロードされている"
                    );
                    Assert.IsFalse(screen.IsDisposedProbe);
                    AssertShown("背後でアンロードされている間");

                    upper.Finish("x");
                    await upperTask;
                    Assert.IsTrue(screen.HasPrefabInstance);
                    AssertShown("最前面に戻った後");

                    await layer.CloseAsync();
                    AssertNotShown("閉じた後");
                });
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Covered_session_cannot_close_layer_of_upper_session() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var upperScreen = new ProbeScreen("Upper", log);
                Exception? onClose = null;

                var task = Run(context, async (lower, cancellationToken) =>
                {
                    // 上の Session は、自分の Layer に Screen を出して、結果を待つ
                    var upper = new ScriptSession(
                        async (session, _, upperToken) =>
                        {
                            var layer = session.NewLayer();
                            return await layer.CallAsync(upperScreen, "u", upperToken);
                        }
                    );
                    var upperTask = upper.CallAsync(lower, "args", cancellationToken);
                    await TestAsync.Until(() => log.Contains("Upper:Enter(Opened)"), "上の表示");

                    // 背後の Session が、上の Session の Layer を閉じようとする
                    onClose = await TestAsync.Settle(
                        lower.Close(upperScreen.Layer!.Value),
                        "閉じる"
                    );

                    CollectionAssert.AreEqual(
                        new[] { upperScreen },
                        upper.Screens,
                        "上の Session の Screen は、出たまま"
                    );
                    Assert.IsFalse(upperScreen.IsDisposedProbe);
                    upperScreen.Finish("x");
                    await upperTask;
                });
                await TestAsync.Result(task, "結果");

                Assert.IsInstanceOf<ScreenOperationException>(
                    onClose,
                    "背後の Session からは、閉じられない"
                );
            });

        [UnityTest]
        public IEnumerator Unset_layer_is_rejected() =>
            UniTask.ToCoroutine(async () =>
            {
                var screen = new ProbeScreen("S", new EventLog());
                // フィールドに置いて、値を入れ忘れたときの値
                var unset = default(Layer);

                var task = Run(TestContext.Create(), async (session, _) =>
                {
                    foreach (
                        var operation in new[]
                        {
                            TestAsync.Settle(session.Show(unset, screen, "a"), "出す"),
                            TestAsync.Settle(session.ShowAndWait(unset, screen, "a"), "出して待つ"),
                            TestAsync.Settle(session.Close(unset), "閉じる"),
                        }
                    )
                    {
                        var exception = await operation;
                        Assert.IsInstanceOf<ScreenOperationException>(exception);
                        StringAssert.Contains("NextLayer", exception?.Message);
                    }

                    Assert.AreEqual(0, session.Screens.Count);
                });
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Two_screens_on_the_same_layer_in_one_operation_are_rejected() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var content = new ProbeScreen("Content", log);
                var header = new ProbeScreen("Header", log);

                var task = Run(TestContext.Create(), async (session, _) =>
                {
                    // Next をたどらずに、続けて読むと、同じ段になる
                    var contentLayer = session.ReadNextLayer();
                    var headerLayer = session.ReadNextLayer();
                    var exception = await TestAsync.Settle(
                        session.ShowAll(
                            contentLayer.With(content, "c"),
                            headerLayer.With(header, "h")
                        ),
                        "出す"
                    );
                    Assert.IsInstanceOf<ScreenOperationException>(exception);
                    StringAssert.Contains("Next で", exception?.Message, "直し方が分かる");
                    Assert.AreEqual(0, session.Screens.Count);
                    Assert.AreEqual(0, log.Entries.Count, "どちらも、始めていない");

                    // 断られた Screen は、段を直せば出せる
                    await session.ShowAll(
                        contentLayer.With(content, "c"),
                        contentLayer.Next.With(header, "h")
                    );
                    CollectionAssert.AreEqual(new[] { content, header }, session.Screens);
                });
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Shown_screen_cannot_be_shown_in_another_root() =>
            UniTask.ToCoroutine(async () =>
            {
                var screen = new ProbeScreen("S", new EventLog());

                var task = Run(TestContext.Create(), async (session, _) =>
                {
                    await session.NewLayer().ShowAsync(screen, "a");

                    // もう1つのルートの、同じ段に出そうとする
                    var other = Run(TestContext.Create(), async (otherSession, _) =>
                    {
                        var layer = otherSession.NewLayer();
                        Assert.AreEqual(screen.Layer, (Layer)layer, "段は、同じ");
                        var exception = await TestAsync.Settle(
                            layer.ShowAsync(screen, "b"),
                            "出す"
                        );
                        Assert.IsInstanceOf<ScreenOperationException>(exception);
                        Assert.AreEqual(0, otherSession.Screens.Count);
                    });
                    await TestAsync.Result(other, "もう1つのルート");

                    Assert.AreSame(session, screen.Session, "元の Session に、出たまま");
                    Assert.IsFalse(screen.IsDisposedProbe);
                });
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Layer_of_other_session_is_rejected() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var kept = new ProbeScreen("Kept", log);
                var intruder = new ProbeScreen("Intruder", log);
                Exception? onClose = null;
                Exception? onShow = null;
                Exception? onWait = null;

                var task = Run(context, async (lower, cancellationToken) =>
                {
                    var lowerLayer = lower.NewLayer();
                    await lowerLayer.ShowAsync(kept, "a");

                    var upper = new ScriptSession(
                        async (session, _, _) =>
                        {
                            onClose = await TestAsync.Settle(session.Close(lowerLayer), "閉じる");
                            onShow = await TestAsync.Settle(
                                session.ShowAll(lowerLayer.With(intruder, "b")),
                                "出す"
                            );
                            onWait = await TestAsync.Settle(
                                session.ShowAndWait(lowerLayer, intruder, "b"),
                                "出して待つ"
                            );
                            return "end";
                        }
                    );
                    await upper.CallAsync(lower, "args", cancellationToken);

                    Assert.AreSame(kept, lowerLayer.Current, "持ち主の Screen は、載ったまま");
                    Assert.IsFalse(kept.IsDisposedProbe);
                });
                await TestAsync.Result(task, "結果");

                Assert.IsInstanceOf<ScreenOperationException>(onClose);
                Assert.IsInstanceOf<ScreenOperationException>(onShow);
                Assert.IsInstanceOf<ScreenOperationException>(onWait);
                Assert.IsFalse(
                    log.Contains("Intruder:Initialize(b)"),
                    "別の Session の Layer には、何も出ない"
                );
            });

        /// <summary>
        /// 結果を持たない Screen。
        /// </summary>
        private sealed class NoResultScreen : Screen<string>
        {
            public string? Args { get; private set; }

            public void Finish()
            {
                Complete();
            }

            protected override UniTask InitializeAsync(
                string args,
                CancellationToken cancellationToken
            )
            {
                Args = args;
                return UniTask.CompletedTask;
            }
        }

        [UnityTest]
        public IEnumerator Screen_without_result_can_be_completed() =>
            UniTask.ToCoroutine(async () =>
            {
                var context = TestContext.Create();
                var screen = new NoResultScreen();

                var task = screen.CallAsync(context, "a");
                await TestAsync.Until(() => screen.Layer != null && !context.IsOperating, "出る");
                Assert.AreEqual("a", screen.Args);

                screen.Finish();
                await TestAsync.Result(task, "終わり");

                Assert.AreEqual(
                    0,
                    context.Sessions.Count,
                    "終わりを知らせると、待っている側が再開して、閉じる"
                );
            });

        [UnityTest]
        public IEnumerator Screen_lifecycle_runs_in_order() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var screen = new ProbeScreen("S", log);

                var task = screen.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("S:Enter(Opened)"), "入場");
                screen.Finish("done");
                await TestAsync.Result(task, "結果");

                CollectionAssert.AreEqual(
                    new[]
                    {
                        "S:Initialize(a)",
                        "S:Instantiated",
                        "S:Enter(Opened)",
                        "S:Exit(Closed)",
                        "S:InstanceDestroy",
                        "S:Dispose",
                    },
                    log.Entries,
                    log.ToString()
                );
            });

        [UnityTest]
        public IEnumerator Screen_without_view_can_be_shown() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var screen = new ProbeScreen("S", log, ProbeScreen.NoPrefab);

                var task = screen.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("S:Enter(Opened)"), "入場");
                screen.Finish("done");

                Assert.AreEqual("done", await TestAsync.Result(task, "結果"));
                CollectionAssert.AreEqual(
                    new[] { "S:Initialize(a)", "S:Enter(Opened)", "S:Exit(Closed)", "S:Dispose" },
                    log.Entries,
                    "プレハブが無ければ、インスタンスのフックは呼ばれない"
                );
            });

        [UnityTest]
        public IEnumerator Canvas_order_follows_layer_number_across_sessions() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var back = new ProbeScreen("Back", log, TestPrefabs.Canvases(2));
                var front = new ProbeScreen("Front", log, TestPrefabs.Canvases(1));
                var upper = new ProbeScreen("Upper", log, TestPrefabs.Canvases(1));

                var task = Run(context, async (session, cancellationToken) =>
                {
                    // Layer の番号：この Session のシーンが 0、Screen の段が 1 と 2
                    var backLayer = session.NewLayer();
                    var frontLayer = session.NewLayer();
                    await backLayer.ShowAsync(back, "b");
                    await frontLayer.ShowAsync(front, "f");
                    Assert.AreEqual(
                        100,
                        back.Canvases[0].sortingOrder,
                        "番号 1 の Layer は、100 から"
                    );
                    Assert.AreEqual(101, back.Canvases[1].sortingOrder);
                    Assert.AreEqual(
                        200,
                        front.Canvases[0].sortingOrder,
                        "番号 2 の Layer は、200 から"
                    );

                    // 上に呼んだ Session は、続きの番号を使う。シーンが 3、Layer が 4
                    var upperTask = upper.CallAsync(session, "u", cancellationToken);
                    await TestAsync.Until(() => log.Contains("Upper:Enter(Opened)"), "上の表示");
                    Assert.AreEqual(400, upper.Canvases[0].sortingOrder);
                    upper.Finish("x");
                    await upperTask;

                    // 上が閉じたら、その番号は空く。次の段は、番号 3
                    var third = new ProbeScreen("Third", log, TestPrefabs.Canvases(1));
                    await session.NewLayer().ShowAsync(third, "t");
                    Assert.AreEqual(300, third.Canvases[0].sortingOrder);
                });

                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Screen_can_be_shown_up_to_the_last_layer() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var last = new ProbeScreen("Last", log, TestPrefabs.Canvases(1));
                var beyond = new ProbeScreen("Beyond", log);

                var task = Run(context, async (session, _) =>
                {
                    // シーンの段が番号 0 を使うので、Screen を出せるのは 326 段（番号 1 から 326）
                    var layer = session.ReadNextLayer();
                    for (var i = 1; i < 326; i++)
                    {
                        layer = layer.Next;
                    }
                    await session.Show(layer, last, "l");
                    Assert.AreEqual(32600, last.Canvases[0].sortingOrder);

                    Assert.IsInstanceOf<ScreenOperationException>(
                        await TestAsync.Settle(
                            session.Show(session.ReadNextLayer(), beyond, "b"),
                            "出す"
                        ),
                        "Canvas の順の数値に収まらない段には、出せない"
                    );
                    CollectionAssert.AreEqual(new[] { last }, session.Screens);
                    Assert.IsFalse(log.Contains("Beyond:Initialize(b)"));
                });
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Session_cannot_be_called_when_no_layer_number_is_left() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                Exception? caught = null;
                var stacked = -1;
                var last = new ProbeScreen("Last", log);

                var outer = new ScriptSession(
                    async (session, _, cancellationToken) =>
                    {
                        var layer = session.ReadNextLayer();
                        for (var i = 1; i < 326; i++)
                        {
                            layer = layer.Next;
                        }
                        await session.Show(layer, last, "l");

                        // 一番手前の段まで使っている。上に呼ぶ Session のシーンの分が無い。
                        // 上の Session は、Screen を出さない（出す所の検査ではなく、呼ぶ所の検査で止まることを見る）
                        var upper = new ScriptSession((_, _, _) => UniTask.FromResult("end"));
                        caught = await TestAsync.Settle(
                            upper.CallAsync(session, "u", cancellationToken),
                            "上の呼び出し"
                        );
                        stacked = context.Sessions.Count;
                        // 断るのは、背後を非アクティブにしたり、画面を隠したりする前。背後の Session には、何も届いていない
                        Assert.IsFalse(log.Contains("Outer:Paused"));
                        Assert.IsFalse(log.Contains("Last:Exit(Paused)"));
                        return "end";
                    },
                    log: log,
                    name: "Outer"
                );

                await TestAsync.Result(outer.CallAsync(context, "args"), "結果");
                Assert.IsInstanceOf<ScreenOperationException>(caught);
                Assert.AreEqual(1, stacked, "呼んだ Session は、スタックに入っていない");
            });

        [UnityTest]
        public IEnumerator Layers_are_drawn_from_back_to_front() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var back = new ProbeScreen("Back", log, TestPrefabs.Canvases(2));
                var front = new ProbeScreen("Front", log, TestPrefabs.Canvases(1));
                var upper = new ProbeScreen("Upper", log, TestPrefabs.Canvases(1));

                var task = Run(context, async (session, cancellationToken) =>
                {
                    var backLayer = session.NewLayer();
                    var frontLayer = session.NewLayer();
                    // 手前を先に出しても、順は Layer で決まる
                    await frontLayer.ShowAsync(front, "f");
                    await backLayer.ShowAsync(back, "b");

                    Assert.Less(
                        back.Canvases[0].sortingOrder,
                        back.Canvases[1].sortingOrder,
                        "1つのプレハブの中の順は保たれる"
                    );
                    Assert.Less(
                        back.Canvases[1].sortingOrder,
                        front.Canvases[0].sortingOrder,
                        "手前の Layer の Screen が、手前に描かれる"
                    );

                    var upperTask = upper.CallAsync(session, "u", cancellationToken);
                    await TestAsync.Until(() => log.Contains("Upper:Enter(Opened)"), "上の表示");
                    Assert.Less(
                        front.Canvases[0].sortingOrder,
                        upper.Canvases[0].sortingOrder,
                        "上に呼んだ Session は、背後の Session の全 Layer より手前になる"
                    );
                    upper.Finish("x");
                    await upperTask;
                });

                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Show_replaces_current_screen() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var b = new ProbeScreen("B", log);

                var task = Run(context, async (session, _) =>
                {
                    var layer = session.NewLayer();
                    await layer.ShowAsync(a, "a");
                    await layer.ShowAsync(b, "b");

                    Assert.AreSame(b, layer.Current);
                    Assert.IsTrue(a.IsDisposedProbe, "入れ替えで出ていった Screen は、破棄される");
                    Assert.IsNull(a.Layer);
                });
                await TestAsync.Result(task, "結果");

                log.AssertOrder(
                    "A:Exit(Closed)",
                    "A:InstanceDestroy",
                    "A:Dispose",
                    "B:Initialize(b)",
                    "B:Instantiated",
                    "B:Enter(Opened)"
                );
            });

        [UnityTest]
        public IEnumerator Closed_screen_cannot_be_shown_again() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var closed = new ProbeScreen("Closed", log);
                var replaced = new ProbeScreen("Replaced", log);
                var current = new ProbeScreen("Current", log);

                var task = Run(context, async (session, _) =>
                {
                    var layer = session.NewLayer();
                    await layer.ShowAsync(closed, "1");
                    await layer.CloseAsync();
                    Assert.IsTrue(closed.IsDisposedProbe, "閉じた Screen は、破棄される");

                    await layer.ShowAsync(replaced, "2");
                    await layer.ShowAsync(current, "3");

                    foreach (var screen in new[] { closed, replaced })
                    {
                        var exception = await TestAsync.Settle(
                            layer.ShowAsync(screen, "4"),
                            "出す"
                        );
                        Assert.IsInstanceOf<ScreenOperationException>(exception);
                    }

                    Assert.AreSame(current, layer.Current, "断られても、出ている Screen は残る");
                });
                await TestAsync.Result(task, "結果");

                Assert.AreEqual(1, log.CountOf("Closed:Instantiated"));
                Assert.AreEqual(1, log.CountOf("Replaced:Instantiated"));
            });

        [UnityTest]
        public IEnumerator Shown_screen_cannot_be_moved_to_another_layer() =>
            UniTask.ToCoroutine(async () =>
            {
                var context = TestContext.Create();
                var shown = new ProbeScreen("Shown", new EventLog());
                var unshown = new ProbeScreen("Unshown", new EventLog());

                var task = Run(context, async (session, _) =>
                {
                    var back = session.NewLayer();
                    var front = session.NewLayer();
                    await back.ShowAsync(shown, "a");

                    var onMove = await TestAsync.Settle(front.ShowAsync(shown, "b"), "別の Layer");
                    Assert.IsInstanceOf<ScreenOperationException>(onMove);
                    Assert.AreSame(shown, back.Current, "元の Layer に、出たまま");
                    Assert.AreEqual((Layer)back, shown.Layer);
                    Assert.IsNull(front.Current);

                    var onBoth = await TestAsync.Settle(
                        session.ShowAll(back.With(unshown, "c"), front.With(unshown, "c")),
                        "2つの Layer"
                    );
                    Assert.IsInstanceOf<ScreenOperationException>(onBoth);
                    Assert.AreSame(shown, back.Current);
                    Assert.IsNull(front.Current);
                });
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Shown_screen_stays_when_passed_again() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var frame = new ProbeScreen("Frame", log);
                var a = new ProbeScreen("A", log);
                var b = new ProbeScreen("B", log);

                var task = Run(context, async (session, _) =>
                {
                    var contentLayer = session.NewLayer();
                    var frameLayer = session.NewLayer();
                    await session.ShowAll(contentLayer.With(a, "a"), frameLayer.With(frame, "1"));
                    var root = frame.Root;

                    // 中身だけを入れ替えるときも、枠を一緒に渡す
                    await session.ShowAll(contentLayer.With(b, "b"), frameLayer.With(frame, "2"));
                    Assert.AreSame(b, contentLayer.Current);
                    Assert.AreSame(frame, frameLayer.Current);
                    Assert.AreSame(root, frame.Root, "インスタンスは、そのまま残る");

                    // 枠だけを渡す
                    await frameLayer.ShowAsync(frame, "3");
                    Assert.AreSame(frame, frameLayer.Current);
                    Assert.AreSame(root, frame.Root);

                    Assert.AreEqual("1", frame.Args, "2回目からの引数は、使われない");
                    Assert.AreEqual(1, log.CountOf("Frame:Instantiated"));
                    Assert.AreEqual(1, log.CountOf("Frame:Enter(Opened)"));
                    Assert.IsFalse(log.Contains("Frame:Exit(Closed)"));
                });
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Replacing_content_keeps_other_layers() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var background = new ProbeScreen("Background", log);
                var header = new ProbeScreen("Header", log);
                var top = new ProbeScreen("Top", log);
                var detail = new ProbeScreen("Detail", log);

                var task = Run(context, async (session, _) =>
                {
                    var backgroundLayer = session.NewLayer();
                    var contentLayer = session.NewLayer();
                    var headerLayer = session.NewLayer();
                    await session.ShowAll(
                        backgroundLayer.With(background, "bg"),
                        contentLayer.With(top, "top"),
                        headerLayer.With(header, "header")
                    );
                    var backgroundRoot = background.Root;
                    var headerRoot = header.Root;

                    await contentLayer.ShowAsync(detail, "detail");

                    Assert.AreSame(detail, contentLayer.Current);
                    Assert.IsTrue(
                        backgroundRoot != null && background.HasPrefabInstance,
                        "背景は出たまま"
                    );
                    Assert.IsTrue(
                        headerRoot != null && header.HasPrefabInstance,
                        "ヘッダーは出たまま"
                    );
                    Assert.AreEqual(
                        1,
                        log.CountOf("Background:Instantiated"),
                        "背景は再生成されない"
                    );
                    Assert.AreEqual(
                        1,
                        log.CountOf("Header:Instantiated"),
                        "ヘッダーは再生成されない"
                    );
                    Assert.IsFalse(log.Contains("Header:Exit(Closed)"));
                    Assert.IsFalse(
                        log.Contains("Header:Exit(Paused)"),
                        "中身の入れ替えは、ほかの Layer に届かない"
                    );
                    Assert.IsFalse(log.Contains("Background:Exit(Paused)"));
                });
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Layer_call_returns_screen_result_and_disposes_screen() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var screen = new ProbeScreen("S", log);
                string? received = null;
                TestLayer? layer = null;

                var task = Run(context, async (session, cancellationToken) =>
                {
                    layer = session.NewLayer();
                    received = await layer.CallAsync(screen, "a", cancellationToken);
                    Assert.IsNull(layer.Current, "結果を受け取ったら、Layer は空く");
                    Assert.IsTrue(screen.IsDisposedProbe);
                });
                await TestAsync.Until(() => log.Contains("S:Enter(Opened)"), "入場");
                screen.Finish("picked");
                await TestAsync.Result(task, "結果");

                Assert.AreEqual("picked", received, "Screen の結果を、Session が受け取る");
            });

        [UnityTest]
        public IEnumerator Only_the_first_result_is_returned() =>
            UniTask.ToCoroutine(async () =>
            {
                var context = TestContext.Create();
                var screen = new ProbeScreen("S", new EventLog());

                var task = Run(context, async (session, cancellationToken) =>
                {
                    await session.NewLayer().ShowAsync(screen, "a");
                    screen.Finish("first");
                    screen.Finish("second");

                    Assert.AreEqual("first", await screen.WaitForResultAsync(cancellationToken));
                    Assert.AreEqual(
                        "first",
                        await screen.WaitForResultAsync(cancellationToken),
                        "もう一度待っても、同じ結果が届く"
                    );
                });
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Result_set_inside_hook_resumes_waiter_after_operation() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var b = new ProbeScreen("B", log);
                var release = new UniTaskCompletionSource();
                ScriptSession? lower = null;

                lower = new ScriptSession(
                    async (session, _, cancellationToken) =>
                    {
                        var layer = session.NewLayer();
                        await layer.ShowAsync(a, "a");
                        var result = await a.WaitForResultAsync(cancellationToken);
                        // 結果を受け取ったら、すぐ次の Screen を出す
                        await layer.ShowAsync(b, "b");
                        await release.Task.AttachExternalCancellation(cancellationToken);
                        return result;
                    }
                );
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "A の表示");

                // 次に入場が届いたとき（上の Session が閉じて戻ったとき）に、フックの中で結果を返す
                a.OnEnter = () =>
                {
                    a.Finish("from hook");
                    return UniTask.CompletedTask;
                };
                var upper = new ProbeScreen("U", log);
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");
                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");

                await TestAsync.Until(
                    () => log.Contains("B:Enter(Opened)"),
                    "待っていた側の続きが、次の Screen を出す"
                );

                release.TrySetResult();
                Assert.AreEqual("from hook", await TestAsync.Result(lowerTask, "背後の結果"));
            });

        [UnityTest]
        public IEnumerator Waiter_can_show_next_screen_after_screen_fails_inside_hook() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var b = new ProbeScreen("B", log);
                var release = new UniTaskCompletionSource();
                ScriptSession? lower = null;

                lower = new ScriptSession(
                    async (session, _, cancellationToken) =>
                    {
                        var layer = session.NewLayer();
                        await layer.ShowAsync(a, "a");
                        try
                        {
                            await a.WaitForResultAsync(cancellationToken);
                        }
                        catch (InvalidOperationException)
                        {
                            // 失敗を受け取ったら、すぐ次の Screen を出す
                            await layer.ShowAsync(b, "b");
                        }
                        await release.Task.AttachExternalCancellation(cancellationToken);
                        return "end";
                    }
                );
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "A の表示");

                // 次に入場が届いたときに、フックの中で失敗として終わる
                a.OnEnter = () =>
                {
                    a.FailWith(new InvalidOperationException("failed in hook"));
                    return UniTask.CompletedTask;
                };
                var upper = new ProbeScreen("U", log);
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");
                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");

                await TestAsync.Until(
                    () => log.Contains("B:Enter(Opened)"),
                    "待っていた側の続きが、次の Screen を出す"
                );

                release.TrySetResult();
                Assert.AreEqual("end", await TestAsync.Result(lowerTask, "背後の結果"));
            });

        [UnityTest]
        public IEnumerator Waiting_for_result_inside_hook_does_not_hang() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var done = new ProbeScreen("Done", log);
                var waiter = new ProbeScreen("Waiter", log);
                string? received = null;
                // 入場のフックの中で、ほかの Screen の結果を待つ
                waiter.OnEnter = async () => received = await done.WaitForResultAsync();

                var task = Run(context, async (session, _) =>
                {
                    var back = session.NewLayer();
                    var front = session.NewLayer();
                    await back.ShowAsync(done, "d");
                    done.Finish("ready");
                    await front.ShowAsync(waiter, "w");
                });

                await TestAsync.Result(task, "結果");
                Assert.AreEqual("ready", received, "止まらずに、結果を受け取れる");
            });

        [UnityTest]
        public IEnumerator Wait_started_in_hook_resumes_after_later_operation() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var starter = new ProbeScreen("Starter", log);
                var next = new ProbeScreen("Next", log);
                var release = new UniTaskCompletionSource();
                ScriptSession? lower = null;
                TestLayer? nextLayer = null;
                Exception? watchFailure = null;

                // 入場のフックの中から、待たずに、別の Screen の結果を見張り始める
                starter.OnEnter = () =>
                {
                    UniTask.Void(async () =>
                    {
                        try
                        {
                            await a.WaitForResultAsync();
                            await nextLayer!.ShowAsync(next, "n");
                        }
                        catch (Exception exception)
                        {
                            watchFailure = exception;
                        }
                    });
                    return UniTask.CompletedTask;
                };

                lower = new ScriptSession(
                    async (session, _, cancellationToken) =>
                    {
                        var layerA = session.NewLayer();
                        var layerStarter = session.NewLayer();
                        nextLayer = session.NewLayer();
                        await layerA.ShowAsync(a, "a");
                        await layerStarter.ShowAsync(starter, "s");
                        await release.Task.AttachExternalCancellation(cancellationToken);
                        return "end";
                    }
                );
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("Starter:Enter(Opened)"), "見張りの開始");
                starter.OnEnter = null;

                // 後の、別の操作の途中（上が閉じて戻ったときの入場のフック）で、結果が出る
                a.OnEnter = () =>
                {
                    a.Finish("late");
                    return UniTask.CompletedTask;
                };
                var upper = new ProbeScreen("U", log);
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");
                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");

                await TestAsync.Until(
                    () => log.Contains("Next:Enter(Opened)") || watchFailure != null,
                    "見張っていた側の続き"
                );
                Assert.IsNull(watchFailure, "見張っていた側の続きは、操作が終わってから走る");

                release.TrySetResult();
                await TestAsync.Result(lowerTask, "背後の結果");
            });

        [UnityTest]
        public IEnumerator Wait_started_before_show_resumes_after_operation_when_disposed() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var b = new ProbeScreen("B", log);
                var replacement = new ProbeScreen("D", log);
                var next = new ProbeScreen("C", log);
                Exception? watchFailure = null;
                var watched = false;

                var task = Run(context, async (session, _) =>
                {
                    var layer = session.NewLayer();
                    var other = session.NewLayer();

                    // 出す前から、結果を待ち始める
                    UniTask.Void(async () =>
                    {
                        try
                        {
                            await b.WaitForResultAsync();
                        }
                        catch (OperationCanceledException)
                        {
                            try
                            {
                                // 破棄されたと分かったら、すぐ別の Screen を出す
                                await other.ShowAsync(next, "c");
                            }
                            catch (Exception exception)
                            {
                                watchFailure = exception;
                            }
                        }
                        watched = true;
                    });

                    await layer.ShowAsync(b, "b");
                    // 入れ替えで、待たれている Screen が破棄される
                    await layer.ShowAsync(replacement, "d");
                    await TestAsync.Until(() => watched, "待っていた側の続き");
                });
                await TestAsync.Result(task, "結果");

                Assert.IsNull(
                    watchFailure,
                    "待っていた側の続きは、入れ替えの操作が終わってから走る"
                );
                Assert.IsTrue(log.Contains("C:Enter(Opened)"));
            });

        [UnityTest]
        public IEnumerator Wait_started_before_show_resumes_after_operation_when_show_fails() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var broken = new ProbeScreen(
                    "Broken",
                    log,
                    TestPrefabs.Failing(new InvalidOperationException("preload failed"))
                );
                var next = new ProbeScreen("C", log);
                Exception? watchFailure = null;
                var watched = false;

                var task = Run(context, async (session, _) =>
                {
                    var layer = session.NewLayer();
                    var other = session.NewLayer();

                    // 出す前から、結果を待ち始める
                    UniTask.Void(async () =>
                    {
                        try
                        {
                            await broken.WaitForResultAsync();
                        }
                        catch (OperationCanceledException)
                        {
                            try
                            {
                                // 破棄されたと分かったら、すぐ別の Screen を出す
                                await other.ShowAsync(next, "c");
                            }
                            catch (Exception exception)
                            {
                                watchFailure = exception;
                            }
                        }
                        watched = true;
                    });

                    // 先読みで失敗する。Screen は、一度も Layer に載らずに破棄される
                    try
                    {
                        await layer.ShowAsync(broken, "b");
                    }
                    catch (InvalidOperationException) { }
                    await TestAsync.Until(() => watched, "待っていた側の続き");
                });
                await TestAsync.Result(task, "結果");

                Assert.IsNull(watchFailure, "待っていた側の続きは、出す操作が終わってから走る");
                Assert.IsTrue(log.Contains("C:Enter(Opened)"));
            });

        [UnityTest]
        public IEnumerator Waiter_resumes_on_main_thread_when_canceled_from_another_thread() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var mainThread = Environment.CurrentManagedThreadId;
                var a = new ProbeScreen("A", log);
                using var stopWaiting = new CancellationTokenSource();
                var resumedThread = -1;
                var release = new UniTaskCompletionSource();

                var task = Run(context, async (session, cancellationToken) =>
                {
                    await session.NewLayer().ShowAsync(a, "a");
                    try
                    {
                        await a.WaitForResultAsync(stopWaiting.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        resumedThread = Environment.CurrentManagedThreadId;
                    }
                    await release.Task.AttachExternalCancellation(cancellationToken);
                });
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "表示");

                // メインスレッドではないスレッドで、待つのをやめさせる
                await UniTask.RunOnThreadPool(() => stopWaiting.Cancel());
                await TestAsync.Until(() => resumedThread >= 0, "待っていた側の続き");

                Assert.AreEqual(
                    mainThread,
                    resumedThread,
                    "待っていた側の続きは、メインスレッドで走る"
                );
                release.TrySetResult();
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Batch_is_loaded_from_back_layer_regardless_of_argument_order() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var b = new ProbeScreen("B", log);

                var task = Run(context, async (session, _) =>
                {
                    var back = session.NewLayer();
                    var front = session.NewLayer();
                    // 手前の Layer を先に渡す
                    await session.ShowAll(front.With(b, "b"), back.With(a, "a"));
                });
                await TestAsync.Result(task, "結果");

                log.AssertOrder(
                    "A:Instantiated",
                    "B:Instantiated",
                    "A:Enter(Opened)",
                    "B:Enter(Opened)"
                );
                Assert.Less(
                    log.IndexOf("A:Instantiated"),
                    log.IndexOf("B:Instantiated"),
                    "渡した順に関係なく、奥の Layer から読み込む"
                );
            });

        [UnityTest]
        public IEnumerator Show_with_transition_covers_the_replacement() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var swap = new RecordingTransition(log, "Swap");
                var a = new ProbeScreen("A", log);
                var b = new ProbeScreen("B", log);

                var task = Run(context, async (session, _) =>
                {
                    var layer = session.NewLayer();
                    await layer.ShowAsync(a, "a");
                    await layer.ShowAsync(b, "b", transition: swap);
                    Assert.IsFalse(swap.IsCovering, "出し終えたら、画面は見えている");
                });
                await TestAsync.Result(task, "結果");

                // 出ていく Screen に退場を届けてから画面を隠し、画面を隠している間に入れ替えて、最後に画面を見せる
                log.AssertOrder(
                    "A:Exit(Closed)",
                    "Swap:Out",
                    "A:InstanceDestroy",
                    "B:Instantiated",
                    "B:Enter(Opened)",
                    "Swap:In"
                );
            });

        [UnityTest]
        public IEnumerator Screen_can_call_session_and_continue_after_it() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var upper = new ProbeScreen("U", log) { AloneMode = BelowMode.Unload };
                var release = new UniTaskCompletionSource();

                var task = Run(context, async (session, cancellationToken) =>
                {
                    await session.NewLayer().ShowAsync(a, "a");
                    await release.Task.AttachExternalCancellation(cancellationToken);
                });
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "A の表示");

                // Screen が、自分を呼ぶ側として Session を呼ぶ
                var upperTask = upper.CallAsync(a, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");
                Assert.IsFalse(
                    a.HasPrefabInstance,
                    "呼んだ Screen のインスタンスはアンロードされている"
                );
                upper.Finish("x");

                Assert.AreEqual(
                    "x",
                    await TestAsync.Result(upperTask, "上の結果"),
                    "結果は、呼んだ Screen の側で受け取れる"
                );
                Assert.IsTrue(
                    a.HasPrefabInstance,
                    "戻ると、呼んだ Screen のインスタンスは再生成されている"
                );

                release.TrySetResult();
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Screen_receives_parts_of_any_type() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var screen = new ProbeScreen("S", log, TestPrefabs.Canvases(1));

                Assert.Throws<ScreenOperationException>(
                    () => screen.Part<TestView>(),
                    "生成する前は、受け取れない"
                );

                var task = screen.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("S:Enter(Opened)"), "入場");

                Assert.IsNotNull(
                    screen.Part<Canvas>(),
                    "Unity のコンポーネントを、子からも、型で受け取れる"
                );
                Assert.IsNotNull(screen.Part<TestView>(), "自作のコンポーネントを、型で受け取れる");
                Assert.AreSame(
                    screen.Root,
                    screen.Part<TestView>().gameObject,
                    "受け取るのは、自分のプレハブのインスタンスのコンポーネント"
                );

                screen.Finish("done");
                await TestAsync.Result(task, "結果");
                Assert.Throws<ScreenOperationException>(
                    () => screen.Part<TestView>(),
                    "破棄された後は、受け取れない"
                );
            });

        [UnityTest]
        public IEnumerator Require_throws_when_part_is_missing() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var screen = new ProbeScreen("S", log);

                var task = screen.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("S:Enter(Opened)"), "入場");

                var exception = Assert.Throws<ScreenOperationException>(() =>
                    screen.Part<Canvas>()
                );
                StringAssert.Contains(
                    "Canvas",
                    exception.Message,
                    "何が見つからなかったかを伝える"
                );

                screen.Finish("done");
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator View_token_is_canceled_when_view_is_unloaded() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var upper = new ProbeScreen("U", log) { AloneMode = BelowMode.Unload };
                var release = new UniTaskCompletionSource();
                var task = Run(context, async (session, cancellationToken) =>
                {
                    await session.NewLayer().ShowAsync(a, "a");
                    await release.Task.AttachExternalCancellation(cancellationToken);
                });
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "A の表示");
                var firstViewToken = a.PrefabInstanceToken;
                var lifetimeToken = a.LifetimeToken;
                Assert.IsFalse(firstViewToken.IsCancellationRequested);

                var upperTask = upper.CallAsync(a, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");
                Assert.IsTrue(
                    firstViewToken.IsCancellationRequested,
                    "インスタンスがアンロードされると、インスタンスのトークンはキャンセルされる"
                );
                Assert.IsFalse(
                    lifetimeToken.IsCancellationRequested,
                    "Screen の寿命のトークンは、キャンセルされない"
                );

                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");
                Assert.IsFalse(
                    a.PrefabInstanceToken.IsCancellationRequested,
                    "再生成したインスタンスには、新しいトークンが付く"
                );

                release.TrySetResult();
                await TestAsync.Result(task, "結果");
                Assert.IsTrue(
                    lifetimeToken.IsCancellationRequested,
                    "破棄されると、寿命のトークンがキャンセルされる"
                );
                Assert.IsTrue(
                    a.LifetimeToken.IsCancellationRequested,
                    "破棄した後に取っても、キャンセル済みのトークンが返る"
                );
            });
    }
}
