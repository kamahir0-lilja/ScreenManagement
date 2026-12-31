using System;
using System.Collections;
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

        [Test]
        public void Layer_value_exposes_no_operations()
        {
            const System.Reflection.BindingFlags declared =
                System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.Static
                | System.Reflection.BindingFlags.Public
                | System.Reflection.BindingFlags.NonPublic
                | System.Reflection.BindingFlags.DeclaredOnly;

            static bool IsAsync(System.Reflection.MethodInfo method)
            {
                var type = method.ReturnType;
                return type == typeof(UniTask)
                    || type.IsGenericType && type.GetGenericTypeDefinition() == typeof(UniTask<>);
            }

            // Layer の値と、読むための口には、待つ操作（Screen を動かす口）が1つも無い
            foreach (var type in new[] { typeof(SessionLayer), typeof(ISession), typeof(IScreen), typeof(ScreenAssignment) })
            {
                foreach (var method in type.GetMethods(declared))
                {
                    Assert.IsFalse(
                        method.IsPublic && IsAsync(method),
                        $"{type.Name}.{method.Name}: 読むための型から、Screen を動かせてはいけない"
                    );
                }
            }

            // Session の、外から呼べる待つ操作は、Session を呼ぶ口だけ。Screen を動かす口は、Session の中からだけ呼べる
            var operations = 0;
            foreach (
                var type in new[]
                {
                    typeof(SessionBase),
                    typeof(SessionBase<,>),
                    typeof(Session<,>),
                    typeof(Session<>),
                }
            )
            {
                foreach (var method in type.GetMethods(declared))
                {
                    if (method.Name == "AddLayer" || IsAsync(method) && method.Name != "CallAsync")
                    {
                        if (method.IsFamily)
                        {
                            operations++;
                        }
                        Assert.IsFalse(
                            method.IsPublic,
                            $"{type.Name}.{method.Name}: Screen を動かす口は、Session の中からだけ呼べるようにする"
                        );
                    }
                }
            }
            Assert.GreaterOrEqual(operations, 5, "出す（2つ）、出して待つ、閉じる、Layer を足す、を見ている");
        }

        [UnityTest]
        public IEnumerator Layer_values_are_equal_when_they_point_to_same_layer() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var screen = new ProbeScreen("S", log);

                var task = Run(
                    context,
                    async (session, _) =>
                    {
                        var back = session.NewLayer();
                        var front = session.NewLayer();

                        Assert.AreEqual(0, back.Index);
                        Assert.AreEqual(1, front.Index);
                        Assert.AreSame(session, back.Session);
                        Assert.IsTrue(back == session.Layers[0], "同じ Layer を指す値は、等しい");
                        Assert.IsTrue(back.Equals((object)session.Layers[0]));
                        Assert.AreEqual(back.GetHashCode(), session.Layers[0].GetHashCode());
                        Assert.IsTrue(back != front, "別の Layer を指す値は、等しくない");

                        // 番号が同じでも、持ち主が違えば、等しくない
                        var other = new ScriptSession(
                            (otherSession, _, _) =>
                            {
                                var otherBack = otherSession.NewLayer();
                                Assert.AreEqual(back.Index, otherBack.Index);
                                Assert.IsTrue(back != otherBack, "別の Session の Layer を指す値は、等しくない");
                                Assert.IsFalse(back.Equals((object)otherBack));
                                return UniTask.FromResult("end");
                            },
                            BelowMode.KeepActive
                        );
                        await other.CallAsync(session, "args");

                        Assert.IsNull(back.Current);
                        Assert.IsNull(screen.Layer, "出す前は、Layer は無い");
                        await back.ShowAsync(screen, "a");
                        Assert.AreSame(screen, back.Current, "値から、今載っている Screen を読める");
                        Assert.AreEqual(back, screen.Layer, "Screen からも、載っている Layer を同じ値で読める");

                        await back.CloseAsync(dispose: false);
                        Assert.IsNull(back.Current);
                        Assert.IsNull(screen.Layer, "閉じるだけで残した Screen にも、Layer は無い");
                        await back.ShowAsync(screen, "a");
                    }
                );
                await TestAsync.Result(task, "結果");

                Assert.IsNull(screen.Layer, "出ていない間は、Layer は無い");
            });

        [UnityTest]
        public IEnumerator Layer_value_becomes_invalid_when_session_closes() =>
            UniTask.ToCoroutine(async () =>
            {
                var context = TestContext.Create();
                var kept = default(SessionLayer);

                var task = Run(
                    context,
                    (session, _) =>
                    {
                        kept = session.NewLayer();
                        Assert.IsTrue(kept.IsValid, "Session が動いている間は、Layer を指している");
                        return UniTask.CompletedTask;
                    }
                );
                await TestAsync.Result(task, "結果");

                Assert.IsFalse(kept.IsValid, "持ち主の Session が閉じたら、どの Layer も指さない");
                Assert.IsNull(kept.Current);
            });

        [UnityTest]
        public IEnumerator Covered_session_cannot_close_layer_of_upper_session() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var upperScreen = new ProbeScreen("Upper", log);
                Exception onClose = null;

                var task = Run(
                    context,
                    async (lower, cancellationToken) =>
                    {
                        // 上の Session は、自分の Layer に Screen を出して、結果を待つ
                        var upper = new ScriptSession(
                            async (session, _, upperToken) =>
                            {
                                var layer = session.NewLayer();
                                return await layer.CallAsync(upperScreen, "u", upperToken);
                            },
                            BelowMode.KeepActive
                        );
                        var upperTask = upper.CallAsync(lower, "args", cancellationToken);
                        await TestAsync.Until(() => log.Contains("Upper:Enter(Opened)"), "上の表示");

                        // 覆われている下の Session が、上の Session の Layer を閉じようとする
                        onClose = await TestAsync.Settle(lower.Close(upper.Layers[0]), "閉じる");

                        Assert.AreSame(upperScreen, upper.Layers[0].Current, "上の Session の Screen は、載ったまま");
                        Assert.IsFalse(upperScreen.IsDisposedProbe);
                        upperScreen.Finish("x");
                        await upperTask;
                    }
                );
                await TestAsync.Result(task, "結果");

                Assert.IsInstanceOf<ScreenOperationException>(onClose, "自分が足した Layer しか、動かせない");
            });

        [UnityTest]
        public IEnumerator Default_layer_value_is_rejected() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var none = default(SessionLayer);

                Assert.IsFalse(none.IsValid);
                Assert.IsNull(none.Session);
                Assert.IsNull(none.Current);
                Assert.Throws<ScreenOperationException>(() => none.With(new ProbeScreen("S", log)));

                Exception onClose = null;
                var task = Run(
                    context,
                    async (session, _) =>
                    {
                        Assert.IsTrue(session.NewLayer().IsValid);
                        onClose = await TestAsync.Settle(session.Close(none), "閉じる");
                    }
                );
                await TestAsync.Result(task, "結果");

                Assert.IsInstanceOf<ScreenOperationException>(onClose, "どの Layer も指していない値は、操作に使えない");
            });

        [UnityTest]
        public IEnumerator Layer_of_other_session_is_rejected() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var kept = new ProbeScreen("Kept", log);
                var intruder = new ProbeScreen("Intruder", log);
                Exception onClose = null;
                Exception onShow = null;
                Exception onWait = null;

                var task = Run(
                    context,
                    async (lower, cancellationToken) =>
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
                            },
                            BelowMode.KeepActive
                        );
                        await upper.CallAsync(lower, "args", cancellationToken);

                        Assert.AreSame(kept, lowerLayer.Current, "持ち主の Screen は、載ったまま");
                        Assert.IsFalse(kept.IsDisposedProbe);
                    }
                );
                await TestAsync.Result(task, "結果");

                Assert.IsInstanceOf<ScreenOperationException>(onClose);
                Assert.IsInstanceOf<ScreenOperationException>(onShow);
                Assert.IsInstanceOf<ScreenOperationException>(onWait);
                Assert.IsFalse(log.Contains("Intruder:Initialize(b)"), "別の Session の Layer には、何も出ない");
            });

        /// <summary>
        /// 結果を持たない Screen。
        /// </summary>
        private sealed class NoResultScreen : Screen<string>
        {
            public string Args { get; private set; }

            public void Finish()
            {
                Complete();
            }

            protected override UniTask InitializeAsync(string args, CancellationToken cancellationToken)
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

                Assert.AreEqual(0, context.Sessions.Count, "終わりを知らせると、待っている側が再開して、閉じる");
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
                        "S:PrefabLoading",
                        "S:PrefabLoaded",
                        "S:Enter(Opened)",
                        "S:Exit(Closed)",
                        "S:PrefabUnload",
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
                    "ビューが無ければ、ビューのフックは呼ばれない"
                );
            });

        [UnityTest]
        public IEnumerator Canvas_order_follows_layer_serial_across_sessions() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var back = new ProbeScreen("Back", log, TestPrefabs.Canvases(2));
                var front = new ProbeScreen("Front", log, TestPrefabs.Canvases(1));
                var upper = new ProbeScreen("Upper", log, TestPrefabs.Canvases(1)) { AloneMode = BelowMode.KeepActive };

                var task = Run(
                    context,
                    async (session, cancellationToken) =>
                    {
                        // 通し番号：この Session のシーンが 0、足した Layer が 1 と 2
                        var backLayer = session.NewLayer();
                        var frontLayer = session.NewLayer();
                        await backLayer.ShowAsync(back, "b");
                        await frontLayer.ShowAsync(front, "f");
                        Assert.AreEqual(0, backLayer.Index, "Layer の番号は、Session の中の番号のまま");
                        Assert.AreEqual(1, frontLayer.Index);
                        Assert.AreEqual(100, back.Canvases[0].sortingOrder, "通し番号 1 の Layer は、100 から");
                        Assert.AreEqual(101, back.Canvases[1].sortingOrder);
                        Assert.AreEqual(200, front.Canvases[0].sortingOrder, "通し番号 2 の Layer は、200 から");

                        // 上に呼んだ Session は、続きの番号を使う。シーンが 3、Layer が 4
                        var upperTask = upper.CallAsync(session, "u", cancellationToken);
                        await TestAsync.Until(() => log.Contains("Upper:Enter(Opened)"), "上の表示");
                        Assert.AreEqual(400, upper.Canvases[0].sortingOrder);
                        upper.Finish("x");
                        await upperTask;

                        // 上が閉じたら、その番号は空く。次に足した Layer は、通し番号 3
                        var third = new ProbeScreen("Third", log, TestPrefabs.Canvases(1));
                        await session.NewLayer().ShowAsync(third, "t");
                        Assert.AreEqual(300, third.Canvases[0].sortingOrder);
                    }
                );

                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Session_can_add_layers_up_to_the_total_limit() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var last = new ProbeScreen("Last", log, TestPrefabs.Canvases(1));
                Exception tooMany = null;

                var task = Run(
                    context,
                    async (session, _) =>
                    {
                        // シーンが通し番号 0 を使うので、足せる Layer は 326 枚（通し番号 1 から 326）
                        var layer = default(SessionLayer);
                        for (var i = 0; i < 326; i++)
                        {
                            layer = session.NewLayer();
                        }
                        await layer.ShowAsync(last, "l");
                        Assert.AreEqual(32600, last.Canvases[0].sortingOrder);

                        try
                        {
                            session.NewLayer();
                        }
                        catch (Exception exception)
                        {
                            tooMany = exception;
                        }
                    }
                );

                await TestAsync.Result(task, "結果");
                Assert.IsInstanceOf<ScreenOperationException>(tooMany, "Canvas の順の数値に収まらない Layer は、足せない");
            });

        [UnityTest]
        public IEnumerator Session_cannot_be_called_when_no_layer_serial_is_left() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                Exception caught = null;
                var stacked = -1;

                var outer = new ScriptSession(
                    async (session, _, cancellationToken) =>
                    {
                        for (var i = 0; i < 326; i++)
                        {
                            session.NewLayer();
                        }

                        // 通し番号を使い切っている。上に呼ぶ Session のシーンに、番号を割り当てられない。
                        // 上の Session は、Layer を足さない（足す所の検査ではなく、呼ぶ所の検査で止まることを見る）
                        var upper = new ScriptSession((_, _, _) => UniTask.FromResult("end"));
                        caught = await TestAsync.Settle(upper.CallAsync(session, "u", cancellationToken), "上の呼び出し");
                        stacked = context.Sessions.Count;
                        // 断るのは、下を止めたり、覆ったりする前。下の Session には、何も届いていない
                        Assert.IsFalse(log.Contains("Outer:Covered"));
                        return "end";
                    },
                    log: log,
                    name: "Outer"
                );

                await TestAsync.Result(outer.CallAsync(context, "args"), "結果");
                Assert.IsInstanceOf<ScreenOperationException>(caught);
                Assert.AreEqual(1, stacked, "呼んだ Session は、積まれていない");
            });

        [UnityTest]
        public IEnumerator Layers_are_drawn_in_added_order() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var back = new ProbeScreen("Back", log, TestPrefabs.Canvases(2));
                var front = new ProbeScreen("Front", log, TestPrefabs.Canvases(1));
                var upper = new ProbeScreen("Upper", log, TestPrefabs.Canvases(1)) { AloneMode = BelowMode.KeepActive };

                var task = Run(
                    context,
                    async (session, cancellationToken) =>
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
                            "後から足した Layer が手前になる"
                        );

                        var upperTask = upper.CallAsync(session, "u", cancellationToken);
                        await TestAsync.Until(() => log.Contains("Upper:Enter(Opened)"), "上の表示");
                        Assert.Less(
                            front.Canvases[0].sortingOrder,
                            upper.Canvases[0].sortingOrder,
                            "上に呼んだ Session は、下の全 Layer より手前になる"
                        );
                        upper.Finish("x");
                        await upperTask;
                    }
                );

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

                var task = Run(
                    context,
                    async (session, _) =>
                    {
                        var layer = session.NewLayer();
                        await layer.ShowAsync(a, "a");
                        await layer.ShowAsync(b, "b");

                        Assert.AreSame(b, layer.Current);
                        Assert.IsTrue(a.IsDisposedProbe, "入れ替えで出ていった Screen は、既定では破棄される");
                        Assert.IsNull(a.Layer);
                    }
                );
                await TestAsync.Result(task, "結果");

                log.AssertOrder(
                    "A:Exit(Closed)",
                    "A:PrefabUnload",
                    "A:Dispose",
                    "B:Initialize(b)",
                    "B:PrefabLoaded",
                    "B:Enter(Opened)"
                );
            });

        [UnityTest]
        public IEnumerator Closed_screen_can_be_kept_and_shown_again() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var b = new ProbeScreen("B", log);

                var task = Run(
                    context,
                    async (session, _) =>
                    {
                        var layer = session.NewLayer();
                        await layer.ShowAsync(a, "first");

                        // 破棄せずに入れ替える
                        await layer.ShowAsync(b, "b", disposePrevious: false);
                        Assert.IsFalse(a.IsDisposedProbe, "残すと選んだ Screen は破棄されない");
                        Assert.IsFalse(a.IsPrefabLoaded, "ビューは降ろされる");

                        // もう一度出す
                        await layer.ShowAsync(a, "second");
                        Assert.AreSame(a, layer.Current);
                        Assert.IsTrue(a.IsPrefabLoaded);
                        Assert.AreEqual("first", a.Args, "初期化は最初の1回だけ");
                        Assert.IsTrue(b.IsDisposedProbe);

                        // 閉じるだけで残す
                        await layer.CloseAsync(dispose: false);
                        Assert.IsNull(layer.Current);
                        Assert.IsFalse(a.IsDisposedProbe);
                    }
                );
                await TestAsync.Result(task, "結果");

                Assert.AreEqual(1, log.CountOf("A:Initialize(first)"));
                Assert.AreEqual(2, log.CountOf("A:PrefabLoaded"));
                Assert.AreEqual(2, log.CountOf("A:Enter(Opened)"));
                Assert.IsTrue(a.IsDisposedProbe, "残してあった Screen も、Session が閉じると破棄される");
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

                var task = Run(
                    context,
                    async (session, _) =>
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
                        Assert.IsTrue(backgroundRoot != null && background.IsPrefabLoaded, "背景は出たまま");
                        Assert.IsTrue(headerRoot != null && header.IsPrefabLoaded, "ヘッダーは出たまま");
                        Assert.AreEqual(1, log.CountOf("Background:PrefabLoaded"), "背景は作り直されない");
                        Assert.AreEqual(1, log.CountOf("Header:PrefabLoaded"), "ヘッダーは作り直されない");
                        Assert.IsFalse(log.Contains("Header:Exit(Closed)"));
                        Assert.IsFalse(log.Contains("Header:Exit(Paused)"), "中身の入れ替えは、ほかの Layer に届かない");
                        Assert.IsFalse(log.Contains("Background:Exit(Paused)"));
                    }
                );
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Layer_call_returns_screen_result_and_disposes_screen() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var screen = new ProbeScreen("S", log);
                string received = null;
                SessionLayer layer = default;

                var task = Run(
                    context,
                    async (session, cancellationToken) =>
                    {
                        layer = session.NewLayer();
                        received = await layer.CallAsync(screen, "a", cancellationToken);
                        Assert.IsNull(layer.Current, "結果を受け取ったら、Layer は空く");
                        Assert.IsTrue(screen.IsDisposedProbe);
                    }
                );
                await TestAsync.Until(() => log.Contains("S:Enter(Opened)"), "入場");
                screen.Finish("picked");
                await TestAsync.Result(task, "結果");

                Assert.AreEqual("picked", received, "Screen の結果を、Session が受け取る");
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
                ScriptSession lower = null;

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

                await TestAsync.Until(() => log.Contains("B:Enter(Opened)"), "待っていた側の続きが、次の Screen を出す");

                release.TrySetResult();
                Assert.AreEqual("from hook", await TestAsync.Result(lowerTask, "下の結果"));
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
                ScriptSession lower = null;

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

                await TestAsync.Until(() => log.Contains("B:Enter(Opened)"), "待っていた側の続きが、次の Screen を出す");

                release.TrySetResult();
                Assert.AreEqual("end", await TestAsync.Result(lowerTask, "下の結果"));
            });

        [UnityTest]
        public IEnumerator Waiting_for_result_inside_hook_does_not_hang() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var done = new ProbeScreen("Done", log);
                var waiter = new ProbeScreen("Waiter", log);
                string received = null;
                // 入場のフックの中で、ほかの Screen の結果を待つ
                waiter.OnEnter = async () => received = await done.WaitForResultAsync();

                var task = Run(
                    context,
                    async (session, _) =>
                    {
                        var back = session.NewLayer();
                        var front = session.NewLayer();
                        await back.ShowAsync(done, "d");
                        done.Finish("ready");
                        await front.ShowAsync(waiter, "w");
                    }
                );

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
                ScriptSession lower = null;
                SessionLayer nextLayer = default;
                Exception watchFailure = null;

                // 入場のフックの中から、待たずに、別の Screen の結果を見張り始める
                starter.OnEnter = () =>
                {
                    UniTask.Void(async () =>
                    {
                        try
                        {
                            await a.WaitForResultAsync();
                            await nextLayer.ShowAsync(next, "n");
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
                await TestAsync.Result(lowerTask, "下の結果");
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
                Exception watchFailure = null;
                var watched = false;

                var task = Run(
                    context,
                    async (session, _) =>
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
                    }
                );
                await TestAsync.Result(task, "結果");

                Assert.IsNull(watchFailure, "待っていた側の続きは、入れ替えの操作が終わってから走る");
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
                Exception watchFailure = null;
                var watched = false;

                var task = Run(
                    context,
                    async (session, _) =>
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
                    }
                );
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
                var mainThread = Thread.CurrentThread.ManagedThreadId;
                var a = new ProbeScreen("A", log);
                using var stopWaiting = new CancellationTokenSource();
                var resumedThread = -1;
                var release = new UniTaskCompletionSource();

                var task = Run(
                    context,
                    async (session, cancellationToken) =>
                    {
                        await session.NewLayer().ShowAsync(a, "a");
                        try
                        {
                            await a.WaitForResultAsync(stopWaiting.Token);
                        }
                        catch (OperationCanceledException)
                        {
                            resumedThread = Thread.CurrentThread.ManagedThreadId;
                        }
                        await release.Task.AttachExternalCancellation(cancellationToken);
                    }
                );
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "表示");

                // メインスレッドではないスレッドで、待つのをやめさせる
                await UniTask.RunOnThreadPool(() => stopWaiting.Cancel());
                await TestAsync.Until(() => resumedThread >= 0, "待っていた側の続き");

                Assert.AreEqual(mainThread, resumedThread, "待っていた側の続きは、メインスレッドで走る");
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

                var task = Run(
                    context,
                    async (session, _) =>
                    {
                        var back = session.NewLayer();
                        var front = session.NewLayer();
                        // 手前の Layer を先に渡す
                        await session.ShowAll(front.With(b, "b"), back.With(a, "a"));
                    }
                );
                await TestAsync.Result(task, "結果");

                log.AssertOrder("A:PrefabLoaded", "B:PrefabLoaded", "A:Enter(Opened)", "B:Enter(Opened)");
                Assert.Less(log.IndexOf("A:PrefabLoading"), log.IndexOf("B:PrefabLoading"), "渡した順に関係なく、奥の Layer から読み込む");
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

                var task = Run(
                    context,
                    async (session, _) =>
                    {
                        var layer = session.NewLayer();
                        await layer.ShowAsync(a, "a");
                        await layer.ShowAsync(b, "b", transition: swap);
                        Assert.IsFalse(swap.IsCovering, "出し終えたら、覆いは外れている");
                    }
                );
                await TestAsync.Result(task, "結果");

                // 出ていく Screen に退場を届けてから覆い、覆っている間に入れ替えて、最後に覆いを外す
                log.AssertOrder(
                    "A:Exit(Closed)",
                    "Swap:Out",
                    "A:PrefabUnload",
                    "B:PrefabLoaded",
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

                var task = Run(
                    context,
                    async (session, cancellationToken) =>
                    {
                        await session.NewLayer().ShowAsync(a, "a");
                        await release.Task.AttachExternalCancellation(cancellationToken);
                    }
                );
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "A の表示");

                // Screen が、自分を呼ぶ側として Session を呼ぶ
                var upperTask = upper.CallAsync(a, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");
                Assert.IsFalse(a.IsPrefabLoaded, "呼んだ Screen のビューは降ろされている");
                upper.Finish("x");

                Assert.AreEqual("x", await TestAsync.Result(upperTask, "上の結果"), "結果は、呼んだ Screen の側で受け取れる");
                Assert.IsTrue(a.IsPrefabLoaded, "戻ると、呼んだ Screen のビューは作り直されている");

                release.TrySetResult();
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator View_loading_hook_wraps_the_load() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var screen = new ProbeScreen("S", log);
                bool? existsInsideScope = null;
                bool? existsAfterScope = null;
                screen.PrefabLoading = () =>
                {
                    existsInsideScope = screen.Root != null;
                    return new Scope(() =>
                    {
                        existsAfterScope = screen.Root != null;
                        log.Add("S:PrefabLoading:End");
                    });
                };

                var task = screen.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("S:Enter(Opened)"), "入場");
                screen.Finish("done");
                await TestAsync.Result(task, "結果");

                Assert.AreEqual(false, existsInsideScope, "フックは、生成する前に呼ばれる");
                Assert.AreEqual(true, existsAfterScope, "返した物は、生成した後に破棄される");
                log.AssertOrder("S:PrefabLoading", "S:PrefabLoading:End", "S:PrefabLoaded");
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

                Assert.IsNotNull(screen.Part<Canvas>(), "Unity の部品を、子からも、型で受け取れる");
                Assert.IsNotNull(screen.Part<TestView>(), "自作の部品を、型で受け取れる");
                Assert.AreSame(screen.Root, screen.Part<TestView>().gameObject, "受け取るのは、自分のプレハブから生成した物の部品");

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

                var exception = Assert.Throws<ScreenOperationException>(() => screen.Part<Canvas>());
                StringAssert.Contains("Canvas", exception.Message, "何が見つからなかったかを伝える");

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
                var task = Run(
                    context,
                    async (session, cancellationToken) =>
                    {
                        await session.NewLayer().ShowAsync(a, "a");
                        await release.Task.AttachExternalCancellation(cancellationToken);
                    }
                );
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "A の表示");
                var firstViewToken = a.PrefabToken;
                var lifetimeToken = a.LifetimeToken;
                Assert.IsFalse(firstViewToken.IsCancellationRequested);

                var upperTask = upper.CallAsync(a, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");
                Assert.IsTrue(firstViewToken.IsCancellationRequested, "ビューが降ろされると、ビューのトークンはキャンセルされる");
                Assert.IsFalse(lifetimeToken.IsCancellationRequested, "Screen の寿命のトークンは、キャンセルされない");

                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");
                Assert.IsFalse(a.PrefabToken.IsCancellationRequested, "作り直したビューには、新しいトークンが付く");

                release.TrySetResult();
                await TestAsync.Result(task, "結果");
                Assert.IsTrue(lifetimeToken.IsCancellationRequested, "破棄されると、寿命のトークンがキャンセルされる");
                Assert.IsTrue(a.LifetimeToken.IsCancellationRequested, "破棄した後に取っても、キャンセル済みのトークンが返る");
            });

        private sealed class Scope : IDisposable
        {
            public Scope(Action onDispose)
            {
                _onDispose = onDispose;
            }

            public void Dispose()
            {
                _onDispose();
            }

            private readonly Action _onDispose;
        }
    }
}
