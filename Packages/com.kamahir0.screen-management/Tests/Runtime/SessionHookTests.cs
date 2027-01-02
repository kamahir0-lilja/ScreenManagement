#nullable enable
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
    /// Session の始まり（InitializeAsync、StartAsync）と終わり（Complete、Fail、DisposeCore）のテスト。
    /// </summary>
    public sealed class SessionHookTests : ScreenManagementTestBase
    {
        /// <summary> StartAsync より前の、用意の段階 </summary>
        public enum Preparation
        {
            Initialize,
            SceneLoaded,
            Enter,
        }

        private static readonly Preparation[] _allPreparations =
        {
            Preparation.Initialize,
            Preparation.SceneLoaded,
            Preparation.Enter,
        };

        /// <summary> 見せる物のあるシーン（World）を登録する </summary>
        private static void RegisterWorld(SessionContext context)
        {
            context
                .Scenes()
                .Register("World", scene => TestSceneLoader.AddRoot(scene, "WorldRoot"));
        }

        /// <summary> 用意の途中で、渡した処理を呼ぶ Session。StartAsync は、すぐ終わる </summary>
        private static ScriptSession ActingAt(
            Preparation step,
            Action<ScriptSession> act,
            EventLog log
        )
        {
            var session = new ScriptSession(
                (_, _) => UniTask.CompletedTask,
                scene: "World",
                log: log,
                name: "W"
            );
            UniTask Act()
            {
                act(session);
                return UniTask.CompletedTask;
            }
            switch (step)
            {
                case Preparation.Initialize:
                    session.OnInitialize = Act;
                    break;
                case Preparation.SceneLoaded:
                    session.OnLoaded = () => act(session);
                    break;
                case Preparation.Enter:
                    session.OnEnter = _ => Act();
                    break;
            }

            return session;
        }

        /// <summary> 別のスレッドへ移ったまま終わる </summary>
        private static async UniTask EndOnAnotherThreadAsync()
        {
            await UniTask.SwitchToThreadPool();
            // 呼んだ側が待ち始めるより先に終わると、続きがメインスレッドで走る。それでは確かめられないので、遅らせる
            Thread.Sleep(50);
        }

        private static async UniTask WaitFrames(int count)
        {
            for (var i = 0; i < count; i++)
            {
                await UniTask.Yield();
            }
        }

        [UnityTest]
        public IEnumerator Session_stays_open_after_start_until_complete() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var screen = new ProbeScreen("S", log);
                var session = new ScriptSession((s, _) => s.Show(s.ReadNextLayer(), screen, "s"));

                var task = session.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("S:Enter(Opened)"), "表示");
                await WaitFrames(5);
                Assert.IsFalse(task.Status.IsCompleted(), "StartAsync が終わっても、閉じない");
                Assert.IsFalse(session.LifetimeToken.IsCancellationRequested);

                session.Finish("first");
                Assert.IsTrue(session.LifetimeToken.IsCancellationRequested, "その場で閉じ始める");
                session.Finish("second");
                session.FinishWith(new InvalidOperationException("late"));
                Assert.AreEqual(
                    "first",
                    await TestAsync.Result(task, "結果"),
                    "最初の1回だけが有効"
                );
                Assert.IsTrue(screen.IsDisposedProbe);
            });

        [UnityTest]
        public IEnumerator Fail_closes_session_and_reaches_the_caller() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var screen = new ProbeScreen("S", log);
                var session = new ScriptSession((s, _) => s.Show(s.ReadNextLayer(), screen, "s"));
                var task = session.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("S:Enter(Opened)"), "表示");

                var cause = new InvalidOperationException("broken");
                session.FinishWith(cause);
                session.Finish("late");

                Assert.AreSame(cause, await TestAsync.Settle(task, "終了"));
                log.AssertOrder("S:Exit(Closed)", "S:Dispose");
                Assert.AreEqual(0, context.Sessions.Count);
            });

        [UnityTest]
        public IEnumerator Completing_before_start_closes_without_showing() =>
            UniTask.ToCoroutine(async () =>
            {
                foreach (var step in _allPreparations)
                {
                    var log = new EventLog();
                    var context = TestContext.Create(new RecordingTransition(log));
                    RegisterWorld(context);
                    var session = ActingAt(step, s => s.Finish("early"), log);

                    Assert.AreEqual(
                        "early",
                        await TestAsync.Result(session.CallAsync(context, "a"), $"{step} の結果")
                    );

                    Assert.IsFalse(log.Contains("W:Start"), $"{step}: 始めない");
                    Assert.AreEqual(
                        step == Preparation.Initialize ? 0 : 1,
                        context.Scenes().LoadCountOf("World"),
                        $"{step}: 閉じると決まったら、シーンを読み込まない"
                    );
                    // 入場が届いた物にだけ、退場が届く
                    Assert.AreEqual(
                        step == Preparation.Enter,
                        log.Contains("W:Enter(Opened)"),
                        $"{step}: {log}"
                    );
                    Assert.AreEqual(
                        step == Preparation.Enter,
                        log.Contains("W:Exit(Closed)"),
                        $"{step}: {log}"
                    );
                    Assert.AreEqual(1, log.CountOf("W:Dispose"), $"{step}: 必ず1回、破棄する");
                    Assert.AreEqual(1, log.CountOf("Transition:In"), $"{step}: 一瞬でも見せない");
                    log.AssertOrder("W:Dispose", "Transition:In");
                }
            });

        [UnityTest]
        public IEnumerator Failed_preparation_fails_the_call_and_disposes_session() =>
            UniTask.ToCoroutine(async () =>
            {
                foreach (var step in _allPreparations)
                {
                    var log = new EventLog();
                    var context = TestContext.Create();
                    RegisterWorld(context);
                    var a = new ProbeScreen("A", log);
                    var lower = new ScriptSession((s, _) => s.Show(s.ReadNextLayer(), a, "a"));
                    var lowerTask = lower.CallAsync(context, "l");
                    await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "下の表示");

                    var cause = new InvalidOperationException("broken");
                    var session = ActingAt(step, _ => throw cause, log);
                    Assert.AreSame(
                        cause,
                        await TestAsync.Settle(session.CallAsync(lower, "x"), $"{step} の終了"),
                        "原因が、そのまま届く"
                    );

                    Assert.IsFalse(log.Contains("W:Start"), $"{step}: 始めない");
                    Assert.IsFalse(log.Contains("W:Exit(Closed)"), $"{step}: 入場が済んでいない");
                    Assert.AreEqual(1, log.CountOf("W:Dispose"), $"{step}: 必ず1回、破棄する");
                    Assert.IsTrue(session.LifetimeToken.IsCancellationRequested);
                    Assert.IsTrue(lower.IsTop, "呼んだ側へ戻る");
                    log.AssertOrder("A:Exit(Paused)", "W:Dispose", "A:Enter(Resumed)");

                    lower.Finish("end");
                    await TestAsync.Result(lowerTask, "下の結果");
                }
            });

        [UnityTest]
        public IEnumerator Cover_is_not_lifted_when_session_completes_while_showing() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create(new RecordingTransition(log));
                ScriptSession? session = null;
                // 最初の Screen を出す操作の途中に、結果を返す
                var screen = new ProbeScreen("S", log)
                {
                    OnEnter = async () =>
                    {
                        session!.Finish("end");
                        await UniTask.Yield();
                    },
                };
                session = new ScriptSession((s, _) => s.Show(s.ReadNextLayer(), screen, "s"));

                Assert.AreEqual(
                    "end",
                    await TestAsync.Result(session.CallAsync(context, "a"), "結果")
                );

                log.AssertOrder("S:Enter(Opened)", "S:Exit(Closed)", "S:Dispose", "Transition:In");
                Assert.AreEqual(
                    1,
                    log.CountOf("Transition:In"),
                    "すぐ閉じるのに、見せて、隠し直すことはしない"
                );
            });

        [UnityTest]
        public IEnumerator Cover_is_lifted_when_show_left_running_by_start_fails() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var transition = new RecordingTransition(log);
                var context = TestContext.Create(transition);
                RegisterWorld(context);
                var gate = new UniTaskCompletionSource();
                var key = TestPrefabs.FailingAfter(
                    gate,
                    new InvalidOperationException("load failed")
                );
                var screen = new ProbeScreen("S", log, key);
                Exception? caught = null;
                // 出すのを待たずに、StartAsync を終える
                var session = new ScriptSession(
                    (s, _) =>
                    {
                        ShowAsync(s).Forget();
                        return UniTask.CompletedTask;
                    },
                    scene: "World"
                );
                async UniTaskVoid ShowAsync(ScriptSession s)
                {
                    caught = await TestAsync.Settle(s.Show(s.ReadNextLayer(), screen, "s"), "出す");
                }

                var task = session.CallAsync(context, "a");
                await TestAsync.Until(() => session.IsTop && context.IsOperating, "開始");
                await WaitFrames(3);
                Assert.IsTrue(transition.IsCovering, "出している途中は、画面は隠れたまま");

                gate.TrySetResult();
                await TestAsync.Until(() => caught != null, "失敗");
                Assert.IsFalse(transition.IsCovering, "シーンがあるので、出せなくても、見せる");

                session.Finish("end");
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Cover_stays_when_session_calls_another_before_its_first_show() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var transition = new RecordingTransition(log);
                var context = TestContext.Create(transition);
                RegisterWorld(context);
                var upper = new ProbeScreen("U", log);
                var again = new ProbeScreen("V", log);
                var screen = new ProbeScreen("S", log);
                var next = new UniTaskCompletionSource();
                var session = new ScriptSession(
                    async (s, token) =>
                    {
                        // 自分の画面を出す前に、別の Session を呼ぶ
                        await upper.CallAsync(s, "u", token);
                        await next.Task;
                        await s.Show(s.ReadNextLayer(), screen, "s");
                    },
                    scene: "World",
                    log: log,
                    name: "W"
                );

                var task = session.CallAsync(context, "a");
                await TestAsync.Until(
                    () => log.Contains("U:Enter(Opened)") && !transition.IsCovering,
                    "上の表示"
                );
                upper.Finish("x");
                await TestAsync.Until(() => log.Contains("W:Enter(Resumed)"), "戻る");
                await WaitFrames(5);
                Assert.IsTrue(
                    transition.IsCovering,
                    "シーンはあるが、まだ何も出していないので、見せない"
                );

                next.TrySetResult();
                await TestAsync.Until(() => !transition.IsCovering, "出したら、見える");
                Assert.IsTrue(log.Contains("S:Enter(Opened)"));

                // 一度見せた後は、上が閉じて戻れば、見える
                var second = again.CallAsync(session, "v");
                await TestAsync.Until(() => log.Contains("V:Enter(Opened)"), "2回目の表示");
                again.Finish("y");
                await TestAsync.Result(second, "2回目の結果");
                Assert.IsFalse(transition.IsCovering);

                session.Finish("end");
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Exception_in_start_after_complete_is_logged() =>
            UniTask.ToCoroutine(async () =>
            {
                var context = TestContext.Create();
                var canceled = false;
                var session = new ScriptSession(
                    async (s, token) =>
                    {
                        await UniTask.Yield();
                        s.Finish("end");
                        // 閉じ始めたことは、渡されたトークンで分かる
                        canceled = token.IsCancellationRequested;
                        throw new InvalidOperationException("late");
                    }
                );
                LogAssert.Expect(LogType.Exception, new Regex("late"));
                Assert.AreEqual(
                    "end",
                    await TestAsync.Result(session.CallAsync(context, "a"), "結果")
                );
                Assert.IsTrue(canceled);

                // 閉じたことによるキャンセルは、失敗ではないので、ログに出さない
                var canceling = new ScriptSession(
                    async (s, token) =>
                    {
                        await UniTask.Yield();
                        s.Finish("end");
                        token.ThrowIfCancellationRequested();
                    }
                );
                await TestAsync.Result(canceling.CallAsync(context, "b"), "結果");
                LogAssert.NoUnexpectedReceived();
            });

        [UnityTest]
        public IEnumerator Call_from_closing_session_with_its_token_is_canceled() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var first = new ProbeScreen("A", log);
                var second = new ProbeScreen("B", log);
                using var cancellation = new CancellationTokenSource();
                // 2つの Session を、順に呼ぶ
                var session = new ScriptSession(
                    async (s, token) =>
                    {
                        await first.CallAsync(s, "a", token);
                        await second.CallAsync(s, "b", token);
                    }
                );
                var task = session.CallAsync(context, "s", cancellation.Token);
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "1つ目の表示");

                // 1つ目が結果を返して閉じる途中に、呼んだ側がキャンセルされる
                using var registration = first.LifetimeToken.Register(cancellation.Cancel);
                first.Finish("x");

                Assert.IsInstanceOf<OperationCanceledException>(
                    await TestAsync.Settle(task, "終了")
                );
                Assert.IsFalse(log.Contains("B:Initialize(b)"), "2つ目は、始まらない");
                // ふつうに起きることなので、失敗としてログに出さない
                LogAssert.NoUnexpectedReceived();
            });

        [UnityTest]
        public IEnumerator First_of_complete_and_cancel_decides_the_end() =>
            UniTask.ToCoroutine(async () =>
            {
                var context = TestContext.Create();

                // 結果が先。シーンの読み込みの前に結果が決まり、その後にキャンセルされる
                using var late = new CancellationTokenSource();
                var completed = new ScriptSession((_, _) => UniTask.CompletedTask);
                completed.OnInitialize = () =>
                {
                    completed.Finish("end");
                    late.Cancel();
                    return UniTask.CompletedTask;
                };
                Assert.AreEqual(
                    "end",
                    await TestAsync.Result(completed.CallAsync(context, "a", late.Token), "結果")
                );

                // キャンセルが先
                using var early = new CancellationTokenSource();
                var canceled = new ScriptSession((_, _) => UniTask.CompletedTask);
                var task = canceled.CallAsync(context, "b", early.Token);
                await TestAsync.Until(() => canceled.IsTop && !context.IsOperating, "開始");
                early.Cancel();
                canceled.Finish("end");
                Assert.IsInstanceOf<OperationCanceledException>(
                    await TestAsync.Settle(task, "終了")
                );
                Assert.AreEqual(0, context.Sessions.Count);

                // キャンセルを受けて走った後始末が、結果を返そうとする
                using var cleanup = new CancellationTokenSource();
                var finishing = new ScriptSession(
                    async (s, token) =>
                    {
                        try
                        {
                            await UniTask.Never(token);
                        }
                        finally
                        {
                            s.Finish("end");
                        }
                    }
                );
                var finishingTask = finishing.CallAsync(context, "c", cleanup.Token);
                await TestAsync.Until(() => finishing.IsTop && !context.IsOperating, "開始");
                cleanup.Cancel();
                Assert.IsInstanceOf<OperationCanceledException>(
                    await TestAsync.Settle(finishingTask, "後始末のある Session の終了"),
                    "先に起きたのは、キャンセル"
                );
            });

        [UnityTest]
        public IEnumerator Lifetime_is_canceled_before_code_waiting_for_the_operation_continues() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();

                // Screen を出している途中に、結果を返す
                var gate = new UniTaskCompletionSource();
                var screen = new ProbeScreen("S", log) { EnterGate = gate };
                bool? isCanceled = null;
                var showing = new ScriptSession(
                    async (s, token) =>
                    {
                        await s.Show(s.ReadNextLayer(), screen, "s");
                        isCanceled = token.IsCancellationRequested;
                    }
                );
                var task = showing.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("S:Enter(Opened)"), "入場の途中");
                var waiting = ShowWhenReadyAsync(showing, new ProbeScreen("W", log));
                showing.Finish("end");
                gate.TrySetResult();
                Assert.AreEqual("end", await TestAsync.Result(task, "結果"));
                Assert.AreEqual(true, isCanceled, "出すのを待っていた続きが走るときには、分かる");
                Assert.IsInstanceOf<OperationCanceledException>(
                    await TestAsync.Settle(waiting, "操作の終わりを待っていた流れ")
                );

                // 別の Session を呼んでいる間に、結果を返す
                var first = new ProbeScreen("A", log);
                var second = new ProbeScreen("B", log);
                var calling = new ScriptSession(
                    async (s, token) =>
                    {
                        await first.CallAsync(s, "a", token);
                        await second.CallAsync(s, "b", token);
                    }
                );
                var callingTask = calling.CallAsync(context, "b");
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "上の表示");
                calling.Finish("end");
                Assert.IsFalse(calling.LifetimeToken.IsCancellationRequested, "上は、閉じさせない");
                first.Finish("x");
                Assert.AreEqual("end", await TestAsync.Result(callingTask, "結果"));
                Assert.IsFalse(log.Contains("B:Initialize(b)"), "次は、始まらない");
                LogAssert.NoUnexpectedReceived();

                static async UniTask ShowWhenReadyAsync(ScriptSession session, ProbeScreen screen)
                {
                    await UniTask.WaitUntil(
                        () => session.IsTop && session.Context is { IsOperating: false },
                        cancellationToken: session.LifetimeToken
                    );
                    await session.Show(session.ReadNextLayer(), screen, "w");
                }
            });

        [UnityTest]
        public IEnumerator Initialize_ending_on_another_thread_continues_on_main_thread() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                RegisterWorld(context);
                var mainThread = Environment.CurrentManagedThreadId;
                var loadedThread = 0;
                var session = new ScriptSession(
                    (s, _, _) => UniTask.FromResult("end"),
                    scene: "World"
                )
                {
                    OnInitialize = EndOnAnotherThreadAsync,
                    OnLoaded = () => loadedThread = Environment.CurrentManagedThreadId,
                };
                Assert.AreEqual(
                    "end",
                    await TestAsync.Result(session.CallAsync(context, "a"), "結果")
                );
                Assert.AreEqual(mainThread, loadedThread);
            });

        [UnityTest]
        public IEnumerator Failure_on_another_thread_is_cleaned_up_on_main_thread() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var lower = new ScriptSession((s, _) => s.Show(s.ReadNextLayer(), a, "a"));
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "下の表示");

                var cause = new InvalidOperationException("broken");
                var session = new ScriptSession(
                    (_, _) => UniTask.CompletedTask,
                    BelowMode.Unload,
                    log: log,
                    name: "W"
                )
                {
                    OnInitialize = async () =>
                    {
                        await EndOnAnotherThreadAsync();
                        throw cause;
                    },
                };
                Assert.AreSame(
                    cause,
                    await TestAsync.Settle(session.CallAsync(lower, "x"), "終了")
                );
                Assert.AreEqual(1, log.CountOf("W:Dispose"));
                log.AssertOrder("W:Dispose", "A:Instantiated", "A:Enter(Resumed,reloaded)");

                lower.Finish("end");
                await TestAsync.Result(lowerTask, "下の結果");
            });

        [UnityTest]
        public IEnumerator Session_can_be_canceled_from_another_thread_while_initializing() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create(new RecordingTransition(log));
                var a = new ProbeScreen("A", log);
                var lower = new ScriptSession((s, _) => s.Show(s.ReadNextLayer(), a, "a"));
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "下の表示");

                // 渡されたトークンを見ずに、待ち続ける
                using var cancellation = new CancellationTokenSource();
                var session = new ScriptSession(
                    (_, _) => UniTask.CompletedTask,
                    log: log,
                    name: "W"
                )
                {
                    OnInitialize = () => UniTask.Never(CancellationToken.None),
                };
                var task = session.CallAsync(lower, "x", cancellation.Token);
                await TestAsync.Until(() => log.Contains("W:Initialize(x)"), "初期化の途中");
                await UniTask.RunOnThreadPool(cancellation.Cancel);

                Assert.IsInstanceOf<OperationCanceledException>(
                    await TestAsync.Settle(task, "終了")
                );
                Assert.AreEqual(1, log.CountOf("W:Dispose"));
                Assert.IsTrue(lower.IsTop, "呼んだ側へ戻る");
                log.AssertOrder("W:Dispose", "A:Enter(Resumed)");

                lower.Finish("end");
                await TestAsync.Result(lowerTask, "下の結果");
            });

        [UnityTest]
        public IEnumerator Completing_during_operation_closes_after_it() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var gate = new UniTaskCompletionSource();
                var a = new ProbeScreen("A", log);
                var b = new ProbeScreen("B", log) { EnterGate = gate };
                var session = new ScriptSession((s, _) => s.Show(s.ReadNextLayer(), a, "a"));
                var task = session.CallAsync(context, "s");
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "表示");
                await WaitFrames(1);

                var showing = session.Show(session.ReadNextLayer(), b, "b");
                await TestAsync.Until(() => log.Contains("B:Enter(Opened)"), "入場の途中");
                session.Finish("end");
                await WaitFrames(3);
                Assert.IsTrue(session.IsTop, "操作が終わるまでは、閉じない");
                Assert.IsFalse(b.IsDisposedProbe);

                gate.TrySetResult();
                await TestAsync.Done(showing, "出す");
                Assert.AreEqual("end", await TestAsync.Result(task, "結果"));
                log.AssertOrder("B:Exit(Closed)", "A:Exit(Closed)", "B:Dispose", "A:Dispose");
            });

        [UnityTest]
        public IEnumerator Session_closed_while_covered_gets_no_exit_but_is_disposed() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var upper = new ProbeScreen("U", log);
                var session = new ScriptSession(
                    (_, _) => UniTask.CompletedTask,
                    log: log,
                    name: "L"
                );
                using var cancellation = new CancellationTokenSource();
                var task = session.CallAsync(context, "l", cancellation.Token);
                await TestAsync.Until(() => session.IsTop && !context.IsOperating, "開始");
                var upperTask = upper.CallAsync(session, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");

                cancellation.Cancel();
                await TestAsync.Settle(upperTask, "上の終了");
                await TestAsync.Settle(task, "終了");

                log.AssertOrder("L:Exit(Paused)", "U:Dispose", "L:SceneUnload", "L:Dispose");
                Assert.IsFalse(log.Contains("L:Enter(Resumed)"));
                Assert.IsFalse(log.Contains("L:Exit(Closed)"), "退場は、もう届いている");
                Assert.AreEqual(1, log.CountOf("L:Dispose"));
            });

        [UnityTest]
        public IEnumerator Exception_in_session_dispose_is_logged_and_result_is_returned() =>
            UniTask.ToCoroutine(async () =>
            {
                var context = TestContext.Create();
                var session = new ScriptSession((_, _, _) => UniTask.FromResult("end"))
                {
                    DisposeException = new InvalidOperationException("dispose failed"),
                };
                LogAssert.Expect(LogType.Exception, new Regex("dispose failed"));
                Assert.AreEqual(
                    "end",
                    await TestAsync.Result(session.CallAsync(context, "a"), "結果")
                );
                Assert.AreEqual(0, context.Sessions.Count);
            });
    }
}
