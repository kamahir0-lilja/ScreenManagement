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
            const System.Reflection.BindingFlags all =
                System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.Static
                | System.Reflection.BindingFlags.Public
                | System.Reflection.BindingFlags.NonPublic;
            var operations = new[] { "ShowAsync", "ShowAndWaitAsync", "CloseAsync", "CallAsync", "AddLayer" };

            // Layer の値には、Screen を動かす口が無い
            foreach (var method in typeof(SessionLayer).GetMethods(all))
            {
                if (method.IsPublic)
                {
                    CollectionAssert.DoesNotContain(operations, method.Name, "Layer の値から、Screen を動かせてはいけない");
                }
            }

            // Session の、Screen を動かす口は、外から呼べない
            var found = 0;
            foreach (var method in typeof(SessionBase).GetMethods(all))
            {
                if (Array.IndexOf(operations, method.Name) < 0)
                {
                    continue;
                }
                found++;
                Assert.IsTrue(method.IsFamily, $"{method.Name} は、Session の中からだけ呼べるようにする");
            }
            Assert.AreEqual(5, found, "出す（2つ）、出して待つ、閉じる、Layer を足す、の5つを見ている");
        }

        [UnityTest]
        public IEnumerator Layer_values_are_equal_when_they_point_to_same_layer() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = SessionContext.Create();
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

                        Assert.IsNull(back.Current);
                        await back.ShowAsync(screen, "a");
                        Assert.AreSame(screen, back.Current, "値から、今載っている Screen を読める");
                        Assert.AreEqual(back, screen.Layer, "Screen からも、載っている Layer を同じ値で読める");
                    }
                );
                await TestAsync.Result(task, "結果");

                Assert.IsNull(screen.Layer, "出ていない間は、Layer は無い");
            });

        [UnityTest]
        public IEnumerator Default_layer_value_is_rejected() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = SessionContext.Create();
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
                var context = SessionContext.Create();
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
                var context = SessionContext.Create();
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
                var context = SessionContext.Create();
                var screen = new ProbeScreen("S", log);

                var task = screen.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("S:Enter(Opened)"), "入場");
                screen.Finish("done");
                await TestAsync.Result(task, "結果");

                CollectionAssert.AreEqual(
                    new[]
                    {
                        "S:Initialize(a)",
                        "S:ViewLoading",
                        "S:ViewLoaded",
                        "S:Enter(Opened)",
                        "S:Exit(Closed)",
                        "S:ViewUnload",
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
                var context = SessionContext.Create();
                var screen = new ProbeScreen("S", log, ProbeScreen.NoView);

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
        public IEnumerator Layers_are_drawn_in_added_order() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = SessionContext.Create();
                var backHandle = new CanvasViewHandle(2);
                var frontHandle = new CanvasViewHandle(1);
                var upperHandle = new CanvasViewHandle(1);
                var back = new ProbeScreen("Back", log, backHandle);
                var front = new ProbeScreen("Front", log, frontHandle);
                var upper = new ProbeScreen("Upper", log, upperHandle) { AloneMode = BelowMode.KeepActive };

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
                            backHandle.Canvases[0].sortingOrder,
                            backHandle.Canvases[1].sortingOrder,
                            "1つのビューの中の順は保たれる"
                        );
                        Assert.Less(
                            backHandle.Canvases[1].sortingOrder,
                            frontHandle.Canvases[0].sortingOrder,
                            "後から足した Layer が手前になる"
                        );

                        var upperTask = upper.CallAsync(session, "u", cancellationToken);
                        await TestAsync.Until(() => log.Contains("Upper:Enter(Opened)"), "上の表示");
                        Assert.Less(
                            frontHandle.Canvases[0].sortingOrder,
                            upperHandle.Canvases[0].sortingOrder,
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
                var context = SessionContext.Create();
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
                    "A:ViewUnload",
                    "A:Dispose",
                    "B:Initialize(b)",
                    "B:ViewLoaded",
                    "B:Enter(Opened)"
                );
            });

        [UnityTest]
        public IEnumerator Closed_screen_can_be_kept_and_shown_again() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = SessionContext.Create();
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
                        Assert.IsFalse(a.IsViewLoaded, "ビューは降ろされる");

                        // もう一度出す
                        await layer.ShowAsync(a, "second");
                        Assert.AreSame(a, layer.Current);
                        Assert.IsTrue(a.IsViewLoaded);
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
                Assert.AreEqual(2, log.CountOf("A:ViewLoaded"));
                Assert.AreEqual(2, log.CountOf("A:Enter(Opened)"));
                Assert.IsTrue(a.IsDisposedProbe, "残してあった Screen も、Session が閉じると破棄される");
            });

        [UnityTest]
        public IEnumerator Replacing_content_keeps_other_layers() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = SessionContext.Create();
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
                        var backgroundRoot = background.Handle.RootObjects[0];
                        var headerRoot = header.Handle.RootObjects[0];

                        await contentLayer.ShowAsync(detail, "detail");

                        Assert.AreSame(detail, contentLayer.Current);
                        Assert.IsTrue(backgroundRoot != null && background.IsViewLoaded, "背景は出たまま");
                        Assert.IsTrue(headerRoot != null && header.IsViewLoaded, "ヘッダーは出たまま");
                        Assert.AreEqual(1, background.Handle.LoadCount);
                        Assert.AreEqual(1, header.Handle.LoadCount);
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
                var context = SessionContext.Create();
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
                var context = SessionContext.Create();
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
                var context = SessionContext.Create();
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
                var context = SessionContext.Create();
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
                var context = SessionContext.Create();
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
                var context = SessionContext.Create();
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
                var context = SessionContext.Create();
                var broken = new ProbeScreen(
                    "Broken",
                    log,
                    new PreloadFailingViewHandle(new InvalidOperationException("preload failed"))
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
                var context = SessionContext.Create();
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
                var context = SessionContext.Create();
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

                log.AssertOrder("A:ViewLoaded", "B:ViewLoaded", "A:Enter(Opened)", "B:Enter(Opened)");
                Assert.Less(log.IndexOf("A:ViewLoading"), log.IndexOf("B:ViewLoading"), "渡した順に関係なく、奥の Layer から読み込む");
            });

        [UnityTest]
        public IEnumerator Show_with_transition_covers_the_replacement() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = SessionContext.Create();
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
                    "A:ViewUnload",
                    "B:ViewLoaded",
                    "B:Enter(Opened)",
                    "Swap:In"
                );
            });

        [UnityTest]
        public IEnumerator Screen_can_call_session_and_continue_after_it() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = SessionContext.Create();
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
                Assert.IsFalse(a.IsViewLoaded, "呼んだ Screen のビューは降ろされている");
                upper.Finish("x");

                Assert.AreEqual("x", await TestAsync.Result(upperTask, "上の結果"), "結果は、呼んだ Screen の側で受け取れる");
                Assert.IsTrue(a.IsViewLoaded, "戻ると、呼んだ Screen のビューは作り直されている");

                release.TrySetResult();
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator View_loading_hook_wraps_the_load() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = SessionContext.Create();
                var screen = new ProbeScreen("S", log);
                var loadCountInsideScope = -1;
                var loadCountAfterScope = -1;
                screen.ViewLoading = () =>
                {
                    loadCountInsideScope = screen.Handle.LoadCount;
                    return new Scope(() =>
                    {
                        loadCountAfterScope = screen.Handle.LoadCount;
                        log.Add("S:ViewLoading:End");
                    });
                };

                var task = screen.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("S:Enter(Opened)"), "入場");
                screen.Finish("done");
                await TestAsync.Result(task, "結果");

                Assert.AreEqual(0, loadCountInsideScope, "フックは、読み込む前に呼ばれる");
                Assert.AreEqual(1, loadCountAfterScope, "返した物は、読み込んだ後に破棄される");
                log.AssertOrder("S:ViewLoading", "S:ViewLoading:End", "S:ViewLoaded");
            });

        [UnityTest]
        public IEnumerator Screen_receives_view_components_of_any_type() =>
            UniTask.ToCoroutine(async () =>
            {
                var context = SessionContext.Create();
                var screen = new AnyComponentScreen();

                var task = screen.CallAsync(context);
                await TestAsync.Until(() => screen.Entered, "入場");

                Assert.IsNotNull(screen.ReceivedCanvas, "Unity の部品を、型で受け取れる");
                Assert.IsNotNull(screen.ReceivedView, "自作の部品を、型で受け取れる");

                screen.Finish();
                await TestAsync.Result(task, "結果");
                Assert.IsNull(screen.ReceivedCanvas, "ビューが無くなると、参照は外れる");
            });

        [UnityTest]
        public IEnumerator View_token_is_canceled_when_view_is_unloaded() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = SessionContext.Create();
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
                var firstViewToken = a.ViewToken;
                var lifetimeToken = a.LifetimeToken;
                Assert.IsFalse(firstViewToken.IsCancellationRequested);

                var upperTask = upper.CallAsync(a, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");
                Assert.IsTrue(firstViewToken.IsCancellationRequested, "ビューが降ろされると、ビューのトークンはキャンセルされる");
                Assert.IsFalse(lifetimeToken.IsCancellationRequested, "Screen の寿命のトークンは、キャンセルされない");

                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");
                Assert.IsFalse(a.ViewToken.IsCancellationRequested, "作り直したビューには、新しいトークンが付く");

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

        /// <summary>
        /// ビューの部品を、種類の違う型で受け取る Screen。
        /// </summary>
        private sealed class AnyComponentScreen : Screen<ValueTuple, ValueTuple>
        {
            public bool Entered { get; private set; }

            public Canvas ReceivedCanvas => _canvas;

            public TestView ReceivedView => _view;

            public void Finish()
            {
                Complete(default);
            }

            protected override IViewHandle ViewHandle { get; } = new CanvasViewHandle(1);

            protected override UniTask EnterAsync(
                ScreenEnterContext context,
                CancellationToken cancellationToken
            )
            {
                Entered = true;
                return UniTask.CompletedTask;
            }

            [View]
            private Canvas _canvas;

            [View]
            private TestView _view;
        }
    }
}
