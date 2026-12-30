using System;
using System.Collections;
using System.Text.RegularExpressions;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Lilja.ScreenManagement.Tests
{
    /// <summary>
    /// 途中で失敗したときの動作のテスト。
    /// </summary>
    public sealed class SessionFailureTests : ScreenManagementTestBase
    {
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
        public IEnumerator View_load_failure_fails_show_and_disposes_screen() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = SessionContext.Create();
                var broken = new ProbeScreen("Broken", log);
                broken.Handle.LoadException = new InvalidOperationException("load failed");
                var next = new ProbeScreen("Next", log);
                Exception caught = null;

                var task = Run(
                    context,
                    async (session, _) =>
                    {
                        var layer = session.NewLayer();
                        try
                        {
                            await layer.ShowAsync(broken, "b");
                        }
                        catch (Exception exception)
                        {
                            caught = exception;
                        }

                        Assert.IsNull(layer.Current, "出せなかった Screen は、Layer に残らない");
                        Assert.IsFalse(context.IsOperating);

                        // Session は続けられる
                        await layer.ShowAsync(next, "n");
                        Assert.AreSame(next, layer.Current);
                    }
                );
                await TestAsync.Result(task, "結果");

                Assert.IsInstanceOf<InvalidOperationException>(caught);
                Assert.AreEqual("load failed", caught.Message, "原因が、そのまま届く");
                Assert.IsTrue(broken.IsDisposedProbe);
                Assert.IsFalse(log.Contains("Broken:ViewLoaded"));
                Assert.IsFalse(log.Contains("Broken:ViewUnload"), "読み込みの後のフックを呼んでいなければ、対のフックも呼ばない");
            });

        [UnityTest]
        public IEnumerator Preload_failure_disposes_screens_and_releases_preloaded_assets() =>
            UniTask.ToCoroutine(async () =>
            {
                var template = new GameObject("PrefabTemplate");
                template.AddComponent<TestView>();
                try
                {
                    var log = new EventLog();
                    var provider = new CountingPrefabProvider(template);
                    var context = SessionContext.Create(null, provider);
                    var previous = new ProbeScreen("Previous", log);
                    // 1つ目は先読みに成功し、2つ目は先読みで失敗する
                    var good = new ProbeScreen("Good", log, new PrefabViewHandle("Tests/Good"));
                    var broken = new ProbeScreen(
                        "Broken",
                        log,
                        new PreloadFailingViewHandle(new InvalidOperationException("preload failed"))
                    );
                    Exception caught = null;

                    var task = Run(
                        context,
                        async (session, _) =>
                        {
                            var back = session.NewLayer();
                            var front = session.NewLayer();
                            await back.ShowAsync(previous, "p");
                            try
                            {
                                await session.ShowAll(back.With(good, "g"), front.With(broken, "b"));
                            }
                            catch (Exception exception)
                            {
                                caught = exception;
                            }

                            Assert.AreSame(previous, back.Current, "先読みで失敗したら、載っていた Screen はそのまま");
                            Assert.IsNull(front.Current);
                            Assert.IsFalse(context.IsOperating);
                        }
                    );
                    await TestAsync.Result(task, "結果");

                    Assert.AreEqual("preload failed", caught?.Message, "原因が、そのまま届く");
                    Assert.IsTrue(good.IsDisposedProbe, "出そうとした Screen は、破棄される");
                    Assert.IsTrue(broken.IsDisposedProbe, "出そうとした Screen は、破棄される");
                    Assert.AreEqual(1, provider.LoadCount, "先読みで、プレハブを1回ロードした");
                    Assert.AreEqual(provider.LoadCount, provider.UnloadCount, "先読みしたプレハブは、解放される");
                }
                finally
                {
                    UnityEngine.Object.Destroy(template);
                }
            });

        [UnityTest]
        public IEnumerator Initialize_failure_releases_preloaded_assets() =>
            UniTask.ToCoroutine(async () =>
            {
                var template = new GameObject("PrefabTemplate");
                template.AddComponent<TestView>();
                try
                {
                    var log = new EventLog();
                    var provider = new CountingPrefabProvider(template);
                    var context = SessionContext.Create(null, provider);
                    // 先読みは成功し、その後の初期化で失敗する
                    var broken = new ProbeScreen("Broken", log, new PrefabViewHandle("Tests/Broken"))
                    {
                        InitializeException = new InvalidOperationException("initialize failed"),
                    };
                    Exception caught = null;

                    var task = Run(
                        context,
                        async (session, _) =>
                        {
                            try
                            {
                                await session.NewLayer().ShowAsync(broken, "b");
                            }
                            catch (Exception exception)
                            {
                                caught = exception;
                            }
                        }
                    );
                    await TestAsync.Result(task, "結果");

                    Assert.AreEqual("initialize failed", caught?.Message);
                    Assert.IsTrue(broken.IsDisposedProbe);
                    Assert.AreEqual(1, provider.LoadCount, "先読みで、プレハブを1回ロードした");
                    Assert.AreEqual(provider.LoadCount, provider.UnloadCount, "先読みしたプレハブは、解放される");
                }
                finally
                {
                    UnityEngine.Object.Destroy(template);
                }
            });

        [UnityTest]
        public IEnumerator Kept_screen_survives_failed_batch() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = SessionContext.Create();
                var kept = new ProbeScreen("Kept", log);
                var broken = new ProbeScreen(
                    "Broken",
                    log,
                    new PreloadFailingViewHandle(new InvalidOperationException("preload failed"))
                );

                var task = Run(
                    context,
                    async (session, _) =>
                    {
                        var back = session.NewLayer();
                        var front = session.NewLayer();
                        await back.ShowAsync(kept, "k");
                        // 閉じるだけで残す
                        await back.CloseAsync(dispose: false);

                        // 残してあった Screen を、失敗する Screen とまとめて出す
                        try
                        {
                            await session.ShowAll(back.With(kept), front.With(broken, "b"));
                        }
                        catch (InvalidOperationException) { }

                        Assert.IsFalse(kept.IsDisposedProbe, "残してあった Screen は、ほかの Screen の失敗で破棄されない");
                        Assert.IsTrue(broken.IsDisposedProbe, "この操作で初めて出そうとした Screen は、破棄される");

                        // 残してあった Screen は、もう一度出せる
                        await back.ShowAsync(kept);
                        Assert.AreSame(kept, back.Current);
                    }
                );
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Kept_screen_survives_view_load_failure_in_batch() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = SessionContext.Create();
                var kept = new ProbeScreen("Kept", log);
                var broken = new ProbeScreen("Broken", log);
                broken.Handle.LoadException = new InvalidOperationException("load failed");

                var task = Run(
                    context,
                    async (session, _) =>
                    {
                        var back = session.NewLayer();
                        var front = session.NewLayer();
                        await back.ShowAsync(kept, "k");
                        // 閉じるだけで残す
                        await back.CloseAsync(dispose: false);

                        // 残してあった Screen のビューを読み込んだ後で、もう1つの Screen のビューの読み込みが失敗する
                        try
                        {
                            await session.ShowAll(back.With(kept), front.With(broken, "b"));
                        }
                        catch (InvalidOperationException) { }

                        Assert.IsFalse(kept.IsDisposedProbe, "残してあった Screen は、読み込みの後の失敗でも破棄されない");
                        Assert.IsNull(back.Current, "残してあった Screen は、閉じた状態に戻る");
                        Assert.IsFalse(kept.IsViewLoaded, "ビューは降ろされる");
                        Assert.IsTrue(broken.IsDisposedProbe);

                        // 残してあった Screen は、もう一度出せる
                        await back.ShowAsync(kept);
                        Assert.AreSame(kept, back.Current);
                    }
                );
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Failed_show_with_transition_lifts_the_cover() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = SessionContext.Create();
                var swap = new RecordingTransition(log, "Swap");
                var a = new ProbeScreen("A", log);
                var broken = new ProbeScreen("Broken", log);
                broken.Handle.LoadException = new InvalidOperationException("load failed");

                var task = Run(
                    context,
                    async (session, _) =>
                    {
                        var layer = session.NewLayer();
                        await layer.ShowAsync(a, "a");
                        try
                        {
                            await layer.ShowAsync(broken, "b", transition: swap);
                        }
                        catch (InvalidOperationException) { }

                        Assert.IsFalse(swap.IsCovering, "出すのに失敗しても、この操作で覆った分は外れる");
                    }
                );
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Exception_in_lifetime_callback_does_not_leave_session_stacked() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = SessionContext.Create();
                var back = new ProbeScreen("Back", log);
                var front = new ProbeScreen("Front", log);
                var release = new UniTaskCompletionSource();

                var task = Run(
                    context,
                    async (session, cancellationToken) =>
                    {
                        var backLayer = session.NewLayer();
                        var frontLayer = session.NewLayer();
                        await session.ShowAll(backLayer.With(back, "b"), frontLayer.With(front, "f"));
                        await release.Task.AttachExternalCancellation(cancellationToken);
                    }
                );
                await TestAsync.Until(() => log.Contains("Front:Enter(Opened)"), "入場");
                // 手前の Screen の寿命のトークンに登録した処理が、例外を投げる
                front.LifetimeToken.Register(() => throw new InvalidOperationException("callback failed"));
                LogAssert.Expect(LogType.Exception, new Regex("callback failed"));
                release.TrySetResult();

                Assert.AreEqual("end", await TestAsync.Result(task, "結果"));
                Assert.AreEqual(0, context.Sessions.Count, "Session は、積まれたままにならない");
                Assert.IsTrue(back.IsDisposedProbe, "後に続く Screen の片付けも、最後まで進む");
            });

        [UnityTest]
        public IEnumerator Enter_failure_fails_show_and_closes_screen() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = SessionContext.Create();
                var broken = new ProbeScreen("Broken", log)
                {
                    EnterException = new InvalidOperationException("enter failed"),
                };
                Exception caught = null;

                var task = Run(
                    context,
                    async (session, _) =>
                    {
                        var layer = session.NewLayer();
                        try
                        {
                            await layer.ShowAsync(broken, "b");
                        }
                        catch (Exception exception)
                        {
                            caught = exception;
                        }
                        Assert.IsNull(layer.Current);
                    }
                );
                await TestAsync.Result(task, "結果");

                Assert.AreEqual("enter failed", caught?.Message);
                log.AssertOrder("Broken:ViewLoaded", "Broken:Enter(Opened)", "Broken:ViewUnload", "Broken:Dispose");
                Assert.IsFalse(log.Contains("Broken:Exit(Closed)"), "入場が終わっていない Screen に、退場は届かない");
            });

        [UnityTest]
        public IEnumerator Too_many_canvases_fails_show_without_view_hooks() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = SessionContext.Create();
                // 1つのビューに置ける数を超える Canvas を持つビュー
                var crowded = new ProbeScreen("Crowded", log, new CanvasViewHandle(41));
                Exception caught = null;

                var task = Run(
                    context,
                    async (session, _) =>
                    {
                        var layer = session.NewLayer();
                        try
                        {
                            await layer.ShowAsync(crowded, "c");
                        }
                        catch (Exception exception)
                        {
                            caught = exception;
                        }
                        Assert.IsNull(layer.Current);
                    }
                );
                await TestAsync.Result(task, "結果");

                Assert.IsInstanceOf<ScreenOperationException>(caught, "描画の順を付けられないビューは、出せない");
                Assert.IsTrue(crowded.IsDisposedProbe);
                Assert.IsFalse(log.Contains("Crowded:ViewLoaded"), "読み込んだ直後の通知は、届いていない");
                Assert.IsFalse(log.Contains("Crowded:ViewUnload"), "届いていない通知の、対になる通知は届かない");
            });

        [UnityTest]
        public IEnumerator Failure_in_batch_discards_all_screens_of_the_batch() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = SessionContext.Create();
                var good = new ProbeScreen("Good", log);
                var broken = new ProbeScreen("Broken", log);
                broken.Handle.LoadException = new InvalidOperationException("load failed");
                Exception caught = null;

                var task = Run(
                    context,
                    async (session, _) =>
                    {
                        var back = session.NewLayer();
                        var front = session.NewLayer();
                        try
                        {
                            await session.ShowAll(back.With(good, "g"), front.With(broken, "b"));
                        }
                        catch (Exception exception)
                        {
                            caught = exception;
                        }
                        Assert.IsNull(back.Current, "まとめて出す操作が失敗したら、その操作で出そうとした Screen は全部片付く");
                        Assert.IsNull(front.Current);
                    }
                );
                await TestAsync.Result(task, "結果");

                Assert.AreEqual("load failed", caught?.Message);
                Assert.IsTrue(good.IsDisposedProbe);
                Assert.IsTrue(broken.IsDisposedProbe);
                Assert.IsFalse(log.Contains("Good:Enter(Opened)"), "全部が揃うまで、入場は届かない");
            });

        [UnityTest]
        public IEnumerator Exception_in_exit_on_close_is_logged_and_close_continues() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = SessionContext.Create();
                var a = new ProbeScreen("A", log);
                var upper = new ProbeScreen("U", log)
                {
                    AloneMode = BelowMode.Unload,
                    ExitException = new InvalidOperationException("exit failed"),
                };
                var release = new UniTaskCompletionSource();
                var task = Run(
                    context,
                    async (session, cancellationToken) =>
                    {
                        await session.NewLayer().ShowAsync(a, "a");
                        await release.Task.AttachExternalCancellation(cancellationToken);
                    }
                );
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "下の表示");
                var upperTask = upper.CallAsync(a, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");

                LogAssert.Expect(LogType.Exception, new Regex("exit failed"));
                upper.Finish("x");

                Assert.AreEqual("x", await TestAsync.Result(upperTask, "上の結果"), "確定した結果は、そのまま返る");
                Assert.IsTrue(upper.IsDisposedProbe, "退場が失敗しても、破棄まで進む");
                Assert.IsTrue(a.IsViewLoaded, "下のビューは復元される");
                Assert.IsTrue(log.Contains("A:Enter(Resumed,reloaded)"), "呼んだ側は再開する");

                release.TrySetResult();
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Failed_restore_is_logged_and_session_continues() =>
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
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "下の表示");
                var upperTask = upper.CallAsync(a, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");

                // 下のビューが、作り直せなくなった
                a.Handle.LoadException = new InvalidOperationException("restore failed");
                LogAssert.Expect(LogType.Exception, new Regex("restore failed"));
                upper.Finish("x");

                Assert.AreEqual("x", await TestAsync.Result(upperTask, "上の結果"));
                Assert.IsFalse(a.IsViewLoaded);
                Assert.AreEqual(1, context.Sessions.Count, "下の Session は、積まれたまま");

                release.TrySetResult();
                Assert.AreEqual("end", await TestAsync.Result(task, "結果"), "下の Session は、最後まで動ける");
                Assert.IsTrue(a.IsDisposedProbe);
            });

        [UnityTest]
        public IEnumerator Load_failure_of_screen_called_alone_restores_lower_views() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = SessionContext.Create();
                var a = new ProbeScreen("A", log);
                // 下を降ろす Screen が、自分のビューを読み込めない
                var upper = new ProbeScreen("U", log) { AloneMode = BelowMode.Unload };
                upper.Handle.LoadException = new InvalidOperationException("load failed");
                var release = new UniTaskCompletionSource();
                var task = Run(
                    context,
                    async (session, cancellationToken) =>
                    {
                        await session.NewLayer().ShowAsync(a, "a");
                        await release.Task.AttachExternalCancellation(cancellationToken);
                    }
                );
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "下の表示");

                var exception = await TestAsync.Settle(upper.CallAsync(a, "u"), "上の呼び出し");

                Assert.AreEqual("load failed", exception?.Message, "原因が、そのまま届く");
                Assert.AreEqual(1, context.Sessions.Count, "開けなかった Session は、積まれたままにならない");
                Assert.AreEqual(1, a.Handle.UnloadCount, "下のビューは、いったん降ろされた");
                Assert.IsTrue(a.IsViewLoaded, "下のビューは復元される");
                Assert.IsTrue(log.Contains("A:Enter(Resumed,reloaded)"), "呼んだ側は再開する");

                release.TrySetResult();
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Screen_closed_while_unloaded_gets_view_unload_only_once() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = SessionContext.Create();
                var a = new ProbeScreen("A", log);
                var upper = new ProbeScreen("U", log) { AloneMode = BelowMode.Unload };
                using var cancellation = new CancellationTokenSource();
                var session = new ScriptSession(
                    async (s, _, cancellationToken) =>
                    {
                        await s.NewLayer().ShowAsync(a, "a");
                        return await upper.CallAsync(s, "u", cancellationToken);
                    }
                );
                var task = session.CallAsync(context, "l", cancellation.Token);
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");
                Assert.AreEqual(1, log.CountOf("A:ViewUnload"), "下のビューは降ろされている");

                // 下のビューが降ろされたまま、まとめて閉じる
                cancellation.Cancel();
                await TestAsync.Settle(task, "終了");

                Assert.AreEqual(0, context.Sessions.Count);
                Assert.IsTrue(a.IsDisposedProbe);
                Assert.AreEqual(1, log.CountOf("A:ViewUnload"), "降ろす直前の通知は、重ねて届かない");
                Assert.AreEqual(log.CountOf("A:ViewLoaded"), log.CountOf("A:ViewUnload"), "読み込んだ直後と、降ろす直前の通知は、対で届く");
            });

        [UnityTest]
        public IEnumerator Screen_failure_reaches_the_waiter() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = SessionContext.Create();
                var screen = new ProbeScreen("S", log);

                var task = screen.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("S:Enter(Opened)"), "入場");
                screen.FailWith(new InvalidOperationException("screen failed"));

                var exception = await TestAsync.Settle(task, "結果");
                Assert.IsInstanceOf<InvalidOperationException>(exception);
                Assert.AreEqual("screen failed", exception.Message);
                Assert.IsTrue(screen.IsDisposedProbe);
                Assert.AreEqual(0, context.Sessions.Count);
            });

        [UnityTest]
        public IEnumerator Exception_in_dispose_is_logged_and_does_not_stop_closing() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = SessionContext.Create();
                var screen = new ProbeScreen("S", log)
                {
                    DisposeException = new InvalidOperationException("dispose failed"),
                };

                var task = screen.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("S:Enter(Opened)"), "入場");
                LogAssert.Expect(LogType.Exception, new Regex("dispose failed"));
                screen.Finish("done");

                Assert.AreEqual("done", await TestAsync.Result(task, "結果"));
                Assert.AreEqual(0, context.Sessions.Count);
            });
    }
}
