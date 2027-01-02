#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Lilja.ScreenManagement.Tests
{
    /// <summary>
    /// Session を呼ぶ、待つ、背後に回す、閉じる、の動作のテスト。
    /// </summary>
    public sealed class SessionTests : ScreenManagementTestBase
    {
        /// <summary>
        /// 背後の Session を開いて、Screen を1つ出した状態にする。release に結果を入れると閉じる。
        /// </summary>
        private static ScriptSession OpenLower(
            ProbeScreen screen,
            UniTaskCompletionSource<string> release,
            Action<TestLayer>? onLayer = null
        )
        {
            return new ScriptSession(
                async (session, _, cancellationToken) =>
                {
                    var layer = session.NewLayer();
                    onLayer?.Invoke(layer);
                    await layer.ShowAsync(screen, "a");
                    return await release.Task.AttachExternalCancellation(cancellationToken);
                }
            );
        }

        /// <summary>
        /// 背後をアンロードする Session を呼び、Screen「U」を出す。上の Session のシーンは、アンロードの終わりを待たないローダーでアンロードする。
        /// アンロードの終わりを待つと、その間に、キャンセルされた背後の Session が閉じ始める。
        /// 閉じ始めた後では、「これから閉じるか」をトークンで見る守りが無くても、再開されないので、守りを確かめられない。
        /// </summary>
        private static UniTask<string> CallUnloadingUpper(
            SessionContext context,
            SessionBase caller,
            EventLog log,
            CancellationToken cancellationToken = default
        )
        {
            context.Scenes().InstantUnload = true;
            var u = new ProbeScreen("U", log);
            var upper = new ScriptSession(
                async (session, _, token) =>
                {
                    await session.NewLayer().ShowAsync(u, "u");
                    return await u.Finished.AttachExternalCancellation(token);
                },
                BelowMode.Unload,
                scene: "Upper"
            );
            return upper.CallAsync(caller, "u", cancellationToken);
        }

        /// <summary>
        /// 画面の中央でレイキャストし、当たった物の名前を、手前から順に返す。
        /// </summary>
        private static async UniTask<List<string>> RaycastCenterAsync()
        {
            await UniTask.Yield();
            Canvas.ForceUpdateCanvases();
            var hits = new List<RaycastResult>();
            var pointer = new PointerEventData(EventSystem.current)
            {
                position = new Vector2(Screen.width / 2f, Screen.height / 2f),
            };
            EventSystem.current.RaycastAll(pointer, hits);
            return hits.ConvertAll(hit => hit.gameObject.name);
        }

        /// <summary>
        /// 結果を返さない Session。
        /// </summary>
        private sealed class NoResultSession : Session<string>
        {
            public string? Args { get; private set; }

            public bool Finished { get; private set; }

            protected override UniTask InitializeAsync(
                string args,
                CancellationToken cancellationToken
            )
            {
                Args = args;
                return UniTask.CompletedTask;
            }

            protected override async UniTask StartAsync(CancellationToken cancellationToken)
            {
                await UniTask.Yield(cancellationToken);
                Finished = true;
                Complete();
            }
        }

        [UnityTest]
        public IEnumerator Session_without_result_can_be_called() =>
            UniTask.ToCoroutine(async () =>
            {
                var context = TestContext.Create();
                var session = new NoResultSession();

                await TestAsync.Done(session.CallAsync(context, "x"), "終わり");

                Assert.AreEqual("x", session.Args, "引数が届く");
                Assert.IsTrue(session.Finished, "閉じるまで待つ");
                Assert.AreEqual(0, context.Sessions.Count, "Complete を呼ぶと、閉じる");
            });

        [UnityTest]
        public IEnumerator Call_returns_result_of_session() =>
            UniTask.ToCoroutine(async () =>
            {
                var context = TestContext.Create();
                var session = new ScriptSession(
                    async (_, args, _) =>
                    {
                        await UniTask.Yield();
                        return "result:" + args;
                    }
                );

                var result = await TestAsync.Result(
                    session.CallAsync(context, "args"),
                    "Session の結果"
                );

                Assert.AreEqual("result:args", result);
                Assert.AreEqual(0, context.Sessions.Count, "閉じた Session は、スタックに残らない");
            });

        [UnityTest]
        public IEnumerator Session_cannot_be_called_twice() =>
            UniTask.ToCoroutine(async () =>
            {
                var context = TestContext.Create();
                var session = new ScriptSession((_, _, _) => UniTask.FromResult("r"));
                await TestAsync.Result(session.CallAsync(context, "1"), "1回目");

                var exception = await TestAsync.Settle(session.CallAsync(context, "2"), "2回目");

                Assert.IsInstanceOf<ScreenOperationException>(exception);
            });

        [UnityTest]
        public IEnumerator Covered_session_pauses_and_resumes_all_screens() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var b = new ProbeScreen("B", log);
                var c = new ProbeScreen("C", log);
                var release = new UniTaskCompletionSource<string>();
                var lower = new ScriptSession(
                    async (session, _, cancellationToken) =>
                    {
                        var back = session.NewLayer();
                        var middle = session.NewLayer();
                        var front = session.NewLayer();
                        await session.ShowAll(
                            back.With(a, "a"),
                            middle.With(b, "b"),
                            front.With(c, "c")
                        );
                        return await release.Task.AttachExternalCancellation(cancellationToken);
                    }
                );
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(
                    () => log.Contains("C:Enter(Opened)"),
                    "背後の Session の表示"
                );

                var upper = new ProbeScreen("U", log);
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の Session の表示");

                // 背後に回るときは、手前の Layer から全部に届く
                log.AssertOrder(
                    "C:Exit(Paused)",
                    "B:Exit(Paused)",
                    "A:Exit(Paused)",
                    "U:Initialize(u)"
                );

                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の Session の結果");

                // 戻るときは、奥の Layer から全部に届く
                log.AssertOrder(
                    "U:Dispose",
                    "A:Enter(Resumed)",
                    "B:Enter(Resumed)",
                    "C:Enter(Resumed)"
                );

                release.TrySetResult("end");
                await TestAsync.Result(lowerTask, "背後の Session の結果");
            });

        [UnityTest]
        public IEnumerator Below_is_deactivated_by_default() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var release = new UniTaskCompletionSource<string>();
                var lower = OpenLower(a, release);
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "背後の表示");
                var root = a.Root!;

                var upper = new ProbeScreen("U", log);
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");

                Assert.IsFalse(root.activeSelf, "背後のインスタンスは非アクティブになる");
                Assert.IsTrue(a.HasPrefabInstance, "アンロードされてはいない");

                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");

                Assert.IsTrue(root.activeSelf, "戻ったら動く");
                Assert.AreEqual(1, log.CountOf("A:Instantiated"), "再生成していない");
                Assert.IsTrue(log.Contains("A:Enter(Resumed)"));

                release.TrySetResult("end");
                await TestAsync.Result(lowerTask, "背後の結果");
            });

        [UnityTest]
        public IEnumerator Unload_below_unloads_and_restores_lower_views() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var upper = new ProbeScreen("U", log) { BelowMode = BelowMode.Unload };
                var lower = new ScriptSession(
                    async (session, _, cancellationToken) =>
                    {
                        await session.NewLayer().ShowAsync(a, "a");
                        var kept = "kept";
                        // 待っている間、背後のインスタンスはアンロードされる。本体は残り、続きから再開する
                        var result = await upper.CallAsync(session, "u", cancellationToken);
                        return kept + ":" + result;
                    }
                );
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");

                Assert.IsFalse(a.HasPrefabInstance, "背後のインスタンスはアンロードされている");
                Assert.AreEqual(1, log.CountOf("A:InstanceDestroy"));
                Assert.IsNull(a.View, "受け取っていたインスタンスの参照は外れる");

                upper.Finish("x");

                Assert.AreEqual("kept:x", await TestAsync.Result(lowerTask, "背後の結果"));
                Assert.AreEqual(2, log.CountOf("A:Instantiated"), "戻るときに再生成する");
                Assert.AreEqual(2, log.CountOf("A:Instantiated"));
                Assert.IsTrue(
                    log.Contains("A:Enter(Resumed,reloaded)"),
                    "再生成したことが、入場で分かる"
                );
            });

        [UnityTest]
        public IEnumerator Unload_and_restore_follow_layer_order() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var b = new ProbeScreen("B", log);
                var release = new UniTaskCompletionSource<string>();
                var lower = new ScriptSession(
                    async (session, _, cancellationToken) =>
                    {
                        var back = session.NewLayer();
                        var front = session.NewLayer();
                        await session.ShowAll(back.With(a, "a"), front.With(b, "b"));
                        return await release.Task.AttachExternalCancellation(cancellationToken);
                    }
                );
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("B:Enter(Opened)"), "背後の表示");

                var upper = new ProbeScreen("U", log) { BelowMode = BelowMode.Unload };
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");

                // アンロードするのは手前から
                log.AssertOrder("B:InstanceDestroy", "A:InstanceDestroy", "U:Instantiated");

                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");

                // 再生成するのは奥から。全部が揃ってから、再開が届く
                log.AssertOrder(
                    "U:Dispose",
                    "A:Instantiated",
                    "B:Instantiated",
                    "A:Enter(Resumed,reloaded)",
                    "B:Enter(Resumed,reloaded)"
                );

                release.TrySetResult("end");
                await TestAsync.Result(lowerTask, "背後の結果");
            });

        [UnityTest]
        public IEnumerator Deactivation_keeps_initially_inactive_objects_inactive() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var release = new UniTaskCompletionSource<string>();
                var lower = OpenLower(a, release);
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "背後の表示");
                // 背後の Session のシーンに、利用者が隠してあるルートを足す
                var main = a.Root!;
                var hidden = TestSceneLoader.AddRoot(lower.Scene, "Hidden");
                hidden.SetActive(false);
                Assert.IsTrue(main.activeSelf);
                Assert.IsFalse(hidden.activeSelf, "利用者が隠しているルート");

                var upper = new ProbeScreen("U", log);
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");
                Assert.IsFalse(main.activeSelf, "背後のインスタンスは非アクティブになる");

                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");

                Assert.IsTrue(main.activeSelf, "非アクティブにした物は、アクティブに戻る");
                Assert.IsFalse(hidden.activeSelf, "元から隠してあった物は、隠れたまま");

                release.TrySetResult("end");
                await TestAsync.Result(lowerTask, "背後の結果");
            });

        [UnityTest]
        public IEnumerator Sessions_are_unloaded_from_top_and_restored_when_they_return_to_top() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var release = new UniTaskCompletionSource<string>();
                var bottom = OpenLower(a, release);
                var bottomTask = bottom.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "一番下の表示");

                // もう1つ重ねる。一番下は、非アクティブになって残っている
                var b = new ProbeScreen("B", log);
                var middleTask = b.CallAsync(bottom, "b");
                await TestAsync.Until(() => log.Contains("B:Enter(Opened)"), "真ん中の表示");

                // さらに、背後をアンロードする Session を重ねる
                var upper = new ProbeScreen("U", log) { BelowMode = BelowMode.Unload };
                var upperTask = upper.CallAsync(b, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "一番上の表示");

                // アンロードは、上の Session から
                log.AssertOrder("B:InstanceDestroy", "A:InstanceDestroy", "U:Instantiated");

                upper.Finish("x");
                await TestAsync.Result(upperTask, "一番上の結果");

                // 再生成するのは、最前面に戻った Session だけ
                log.AssertOrder("U:Dispose", "B:Instantiated", "B:Enter(Resumed,reloaded)");
                Assert.IsFalse(a.HasPrefabInstance, "背後のままの Session は、再生成しない");

                b.Finish("y");
                await TestAsync.Result(middleTask, "真ん中の結果");
                log.AssertOrder("B:Dispose", "A:Instantiated", "A:Enter(Resumed,reloaded)");

                release.TrySetResult("end");
                await TestAsync.Result(bottomTask, "一番下の結果");
            });

        [UnityTest]
        public IEnumerator Cancel_closes_session_even_if_its_code_ignores_the_token() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var never = new UniTaskCompletionSource<string>();
                var session = new ScriptSession(
                    async (s, _, _) =>
                    {
                        await s.NewLayer().ShowAsync(a, "a");
                        // 渡されたトークンを見ずに、終わらない物を待つ
                        return await never.Task;
                    }
                );
                using var cancellation = new CancellationTokenSource();
                var task = session.CallAsync(context, "s", cancellation.Token);
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "表示");

                cancellation.Cancel();

                var exception = await TestAsync.Settle(task, "終了");
                Assert.IsInstanceOf<OperationCanceledException>(exception);
                Assert.AreEqual(
                    0,
                    context.Sessions.Count,
                    "StartAsync がトークンを見ていなくても、閉じる"
                );
                Assert.IsTrue(a.IsDisposedProbe);
            });

        [UnityTest]
        public IEnumerator Covered_session_rejects_operations() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var release = new UniTaskCompletionSource<string>();
                TestLayer? layer = null;
                var lower = OpenLower(a, release, l => layer = l);
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "背後の表示");

                var upper = new ProbeScreen("U", log);
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");

                Assert.DoesNotThrow(() => lower.ReadNextLayer(), "次の段を読むだけなら、できる");
                Assert.IsInstanceOf<ScreenOperationException>(
                    await TestAsync.Settle(
                        layer!.ShowAsync(new ProbeScreen("X", log), "x"),
                        "出す"
                    ),
                    "Screen を出せない"
                );
                Assert.IsInstanceOf<ScreenOperationException>(
                    await TestAsync.Settle(layer!.CloseAsync(), "閉じる"),
                    "Screen を閉じられない"
                );
                Assert.IsInstanceOf<ScreenOperationException>(
                    await TestAsync.Settle(new ProbeScreen("Y", log).CallAsync(lower, "y"), "呼ぶ"),
                    "背後の Session からは呼べない"
                );
                Assert.IsInstanceOf<ScreenOperationException>(
                    await TestAsync.Settle(new ProbeScreen("Z", log).CallAsync(a, "z"), "呼ぶ"),
                    "背後の Session の Screen からは呼べない"
                );
                Assert.AreSame(a, layer?.Current, "背後の顔ぶれは変わっていない");
                Assert.IsFalse(a.IsDisposedProbe);

                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");
                release.TrySetResult("end");
                await TestAsync.Result(lowerTask, "背後の結果");
            });

        [UnityTest]
        public IEnumerator Covered_session_finishes_after_upper_closes() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var upper = new ProbeScreen("U", log);
                UniTask<string> upperTask = default;
                var lower = new ScriptSession(
                    async (session, _, _) =>
                    {
                        await session.NewLayer().ShowAsync(a, "a");
                        // 上を呼んだまま待たずに、自分は終わる
                        upperTask = upper.CallAsync(session, "u");
                        await UniTask.WaitUntil(() => log.Contains("U:Enter(Opened)"));
                        return "lower";
                    }
                );
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");
                for (var i = 0; i < 5; i++)
                {
                    await UniTask.Yield();
                }

                Assert.AreEqual(2, context.Sessions.Count, "上が開いている間は、背後は閉じない");
                Assert.IsFalse(a.IsDisposedProbe);

                upper.Finish("x");

                Assert.AreEqual("lower", await TestAsync.Result(lowerTask, "背後の結果"));
                Assert.AreEqual("x", await TestAsync.Result(upperTask, "上の結果"));
                log.AssertOrder("U:Dispose", "A:Dispose");
                Assert.AreEqual(0, context.Sessions.Count);
            });

        [UnityTest]
        public IEnumerator Canceling_lower_session_closes_upper_sessions_first() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var upper = new ProbeScreen("U", log);
                var lower = new ScriptSession(
                    async (session, _, _) =>
                    {
                        await session.NewLayer().ShowAsync(a, "a");
                        // 上を呼ぶときに、トークンは渡していない
                        return await upper.CallAsync(session, "u");
                    }
                );
                using var cancellation = new CancellationTokenSource();
                var lowerTask = lower.CallAsync(context, "l", cancellation.Token);
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");

                cancellation.Cancel();

                var exception = await TestAsync.Settle(lowerTask, "背後の終了");
                Assert.IsInstanceOf<OperationCanceledException>(exception);
                Assert.AreEqual(0, context.Sessions.Count);
                // 上から順に閉じる
                log.AssertOrder("U:Exit(Closed)", "U:Dispose", "A:Dispose");
                Assert.IsTrue(a.IsDisposedProbe);
                Assert.IsFalse(
                    log.Contains("A:Enter(Resumed)"),
                    "すぐ閉じる背後の Screen に、再開は届かない"
                );
            });

        [UnityTest]
        public IEnumerator Cancel_does_not_resume_lower_session_when_upper_was_called_later() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var release = new UniTaskCompletionSource<string>();
                var lower = OpenLower(a, release);
                using var cancellation = new CancellationTokenSource();
                var lowerTask = lower.CallAsync(context, "l", cancellation.Token);
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "背後の表示");

                // 背後の StartAsync が待ちに入った後で、上を呼ぶ（ボタンの処理から呼ぶ場合に当たる）
                var upperTask = CallUnloadingUpper(context, lower, log);
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");

                cancellation.Cancel();
                await TestAsync.Settle(lowerTask, "背後の終了");
                await TestAsync.Settle(upperTask, "上の終了");

                Assert.AreEqual(0, context.Sessions.Count);
                log.AssertOrder("U:Dispose", "A:Dispose");
                Assert.AreEqual(
                    1,
                    log.CountOf("A:Instantiated"),
                    "すぐ閉じる背後のインスタンスは、再生成されない"
                );
                Assert.IsFalse(
                    log.Contains("A:Enter(Resumed)"),
                    "すぐ閉じる背後の Screen に、再開は届かない"
                );
                Assert.IsFalse(
                    log.Contains("A:Enter(Resumed,reloaded)"),
                    "すぐ閉じる背後の Screen に、再開は届かない"
                );
            });

        [UnityTest]
        public IEnumerator Cancel_with_shared_token_does_not_resume_lower_session() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var release = new UniTaskCompletionSource<string>();
                var lower = OpenLower(a, release);
                using var cancellation = new CancellationTokenSource();
                var lowerTask = lower.CallAsync(context, "l", cancellation.Token);
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "背後の表示");

                // 上にも、同じトークンを渡す
                var upperTask = CallUnloadingUpper(context, lower, log, cancellation.Token);
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");

                cancellation.Cancel();
                await TestAsync.Settle(lowerTask, "背後の終了");
                await TestAsync.Settle(upperTask, "上の終了");

                Assert.AreEqual(0, context.Sessions.Count);
                log.AssertOrder("U:Dispose", "A:Dispose");
                Assert.AreEqual(
                    1,
                    log.CountOf("A:Instantiated"),
                    "すぐ閉じる背後のインスタンスは、再生成されない"
                );
                Assert.IsFalse(
                    log.Contains("A:Enter(Resumed)"),
                    "すぐ閉じる背後の Screen に、再開は届かない"
                );
                Assert.IsFalse(
                    log.Contains("A:Enter(Resumed,reloaded)"),
                    "すぐ閉じる背後の Screen に、再開は届かない"
                );
            });

        [UnityTest]
        public IEnumerator Cancel_does_not_resume_middle_session_of_three() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var release = new UniTaskCompletionSource<string>();
                var bottom = OpenLower(a, release);
                using var cancellation = new CancellationTokenSource();
                var bottomTask = bottom.CallAsync(context, "l", cancellation.Token);
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "一番下の表示");

                // 真ん中と一番上は、後から、トークンを渡さずに呼ぶ
                var b = new ProbeScreen("B", log);
                var middleTask = b.CallAsync(bottom, "b");
                await TestAsync.Until(() => log.Contains("B:Enter(Opened)"), "真ん中の表示");
                var upperTask = CallUnloadingUpper(context, b.Session!, log);
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "一番上の表示");

                // 一番下のトークンだけをキャンセルする
                cancellation.Cancel();
                await TestAsync.Settle(bottomTask, "一番下の終了");
                await TestAsync.Settle(middleTask, "真ん中の終了");
                await TestAsync.Settle(upperTask, "一番上の終了");

                Assert.AreEqual(0, context.Sessions.Count);
                log.AssertOrder("U:Dispose", "B:Dispose", "A:Dispose");
                Assert.AreEqual(
                    1,
                    log.CountOf("B:Instantiated"),
                    "すぐ閉じる真ん中のインスタンスは、再生成されない"
                );
                Assert.AreEqual(
                    1,
                    log.CountOf("A:Instantiated"),
                    "すぐ閉じる一番下のインスタンスも、再生成されない"
                );
                foreach (var name in new[] { "A", "B" })
                {
                    Assert.IsFalse(
                        log.Contains($"{name}:Enter(Resumed)"),
                        $"すぐ閉じる {name} に、再開は届かない"
                    );
                    Assert.IsFalse(
                        log.Contains($"{name}:Enter(Resumed,reloaded)"),
                        $"すぐ閉じる {name} に、再開は届かない"
                    );
                }
            });

        [UnityTest]
        public IEnumerator Cancel_from_another_thread_closes_on_main_thread() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var mainThread = Environment.CurrentManagedThreadId;
                var a = new ProbeScreen("A", log);
                var release = new UniTaskCompletionSource<string>();
                var lower = OpenLower(a, release);
                using var cancellation = new CancellationTokenSource();
                var lowerTask = lower.CallAsync(context, "l", cancellation.Token);
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "背後の表示");

                // メインスレッドではないスレッドで、キャンセルする
                await UniTask.RunOnThreadPool(() => cancellation.Cancel());

                var exception = await TestAsync.Settle(lowerTask, "終了");
                Assert.IsInstanceOf<OperationCanceledException>(exception);
                Assert.AreEqual(0, context.Sessions.Count);
                Assert.AreEqual(
                    mainThread,
                    a.DisposeThreadId,
                    "閉じる手続きは、メインスレッドで行われる"
                );
            });

        [UnityTest]
        public IEnumerator Lower_view_stays_until_upper_session_shows_a_screen() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var release = new UniTaskCompletionSource<string>();
                var lower = OpenLower(a, release);
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "背後の表示");
                var root = a.Root!;

                // 上の Session は、Screen を出す前に待つ（アセットの読み込みなどに当たる）
                var gate = new UniTaskCompletionSource();
                var x = new ProbeScreen("X", log);
                var upperRelease = new UniTaskCompletionSource<string>();
                var upper = new ScriptSession(
                    async (session, _, cancellationToken) =>
                    {
                        await gate.Task;
                        await session.NewLayer().ShowAsync(x, "x");
                        return await upperRelease.Task.AttachExternalCancellation(
                            cancellationToken
                        );
                    }
                );
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(
                    () => context.Sessions.Count == 2,
                    "上の Session がスタックに入る"
                );

                Assert.IsTrue(log.Contains("A:Exit(Paused)"), "一時停止は、呼んだ時点で届く");
                Assert.IsTrue(root.activeSelf, "上がまだ何も出していない間は、背後は見えたまま");

                gate.TrySetResult();
                await TestAsync.Until(() => log.Contains("X:Enter(Opened)"), "上の表示");
                Assert.IsFalse(root.activeSelf, "上が出し終えたら、背後は非アクティブになる");

                upperRelease.TrySetResult("x");
                await TestAsync.Result(upperTask, "上の結果");
                Assert.IsTrue(root.activeSelf);
                release.TrySetResult("end");
                await TestAsync.Result(lowerTask, "背後の結果");
            });

        [UnityTest]
        public IEnumerator Input_reaches_all_layers_of_top_session_but_not_lower_session() =>
            UniTask.ToCoroutine(async () =>
            {
                var eventSystemObject = new GameObject("EventSystem", typeof(EventSystem));
                try
                {
                    var log = new EventLog();
                    var context = TestContext.Create();
                    var l = new ProbeScreen("L", log, TestPrefabs.Raycast("Lower"));
                    var release = new UniTaskCompletionSource<string>();
                    var lower = OpenLower(l, release);
                    var lowerTask = lower.CallAsync(context, "l");
                    await TestAsync.Until(() => log.Contains("L:Enter(Opened)"), "背後の表示");

                    // 背後をそのままにする Session。奥の Layer にレイキャスターがあり、手前の Layer には無い
                    var back = new ProbeScreen("B", log, TestPrefabs.Raycast("Back"));
                    var front = new ProbeScreen(
                        "F",
                        log,
                        TestPrefabs.Raycast("Front", raycastTarget: false)
                    );
                    var upperRelease = new UniTaskCompletionSource<string>();
                    var upper = new ScriptSession(
                        async (session, _, cancellationToken) =>
                        {
                            var backLayer = session.NewLayer();
                            var frontLayer = session.NewLayer();
                            await session.ShowAll(
                                backLayer.With(back, "b"),
                                frontLayer.With(front, "f")
                            );
                            return await upperRelease.Task.AttachExternalCancellation(
                                cancellationToken
                            );
                        }
                    );
                    var upperTask = upper.CallAsync(lower, "u");
                    await TestAsync.Until(() => log.Contains("F:Enter(Opened)"), "上の表示");

                    var names = await RaycastCenterAsync();
                    var report = string.Join(", ", names);

                    Assert.Greater(names.Count, 0, "レイキャストが1つも当たっていない");
                    Assert.AreEqual(
                        "Back",
                        names[0],
                        $"入力は、手前の Layer を抜けて、奥の Layer に届く。実際: {report}"
                    );
                    Assert.IsFalse(
                        names.Contains("Lower"),
                        $"背後の Session のインスタンスには、当たらない。実際: {report}"
                    );

                    upperRelease.TrySetResult("x");
                    await TestAsync.Result(upperTask, "上の結果");
                    release.TrySetResult("end");
                    await TestAsync.Result(lowerTask, "背後の結果");
                }
                finally
                {
                    Object.Destroy(eventSystemObject);
                }
            });

        [UnityTest]
        public IEnumerator Input_reaches_camera_space_view_of_upper_session() =>
            UniTask.ToCoroutine(async () =>
            {
                var eventSystemObject = new GameObject("EventSystem", typeof(EventSystem));
                var cameraObject = new GameObject("TestCamera", typeof(Camera));
                try
                {
                    var log = new EventLog();
                    var context = TestContext.Create();
                    var l = new ProbeScreen("L", log, TestPrefabs.Raycast("Lower"));
                    var release = new UniTaskCompletionSource<string>();
                    var lower = OpenLower(l, release);
                    var lowerTask = lower.CallAsync(context, "l");
                    await TestAsync.Until(() => log.Contains("L:Enter(Opened)"), "背後の表示");

                    // 上の Screen のインスタンスは、カメラに描く Canvas
                    var upper = new ProbeScreen(
                        "U",
                        log,
                        TestPrefabs.Raycast("Upper", camera: cameraObject.GetComponent<Camera>())
                    );
                    var upperTask = upper.CallAsync(lower, "u");
                    await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");

                    var names = await RaycastCenterAsync();
                    var report = string.Join(", ", names);
                    Assert.Greater(names.Count, 0, "レイキャストが1つも当たっていない");
                    Assert.AreEqual(
                        "Upper",
                        names[0],
                        $"上の Session のインスタンスに、入力が届く。実際: {report}"
                    );

                    upper.Finish("x");
                    await TestAsync.Result(upperTask, "上の結果");
                    release.TrySetResult("end");
                    await TestAsync.Result(lowerTask, "背後の結果");
                }
                finally
                {
                    Object.Destroy(eventSystemObject);
                    Object.Destroy(cameraObject);
                }
            });

        [UnityTest]
        public IEnumerator Lower_session_gets_no_input_from_the_moment_upper_is_called() =>
            UniTask.ToCoroutine(async () =>
            {
                var eventSystemObject = new GameObject("EventSystem", typeof(EventSystem));
                try
                {
                    var log = new EventLog();
                    var context = TestContext.Create();
                    var l = new ProbeScreen("L", log, TestPrefabs.Raycast("Lower"));
                    var release = new UniTaskCompletionSource<string>();
                    var lower = OpenLower(l, release);
                    var lowerTask = lower.CallAsync(context, "l");
                    await TestAsync.Until(() => log.Contains("L:Enter(Opened)"), "背後の表示");
                    var lowerTarget = l.Child("Lower");
                    CollectionAssert.Contains(
                        await RaycastCenterAsync(),
                        "Lower",
                        "呼ぶ前は、背後に入力が届く"
                    );
                    EventSystem.current.SetSelectedGameObject(lowerTarget);

                    // 上の Session は、Screen を出す前に待つ。背後のインスタンスは、まだ見えている
                    var gate = new UniTaskCompletionSource<string>();
                    var upper = new ScriptSession(
                        async (session, _, cancellationToken) =>
                            await gate.Task.AttachExternalCancellation(cancellationToken)
                    );
                    var upperTask = upper.CallAsync(lower, "u");
                    await TestAsync.Until(
                        () => context.Sessions.Count == 2,
                        "上の Session がスタックに入る"
                    );

                    var names = await RaycastCenterAsync();
                    Assert.IsTrue(lowerTarget.activeInHierarchy, "背後の物は、見えたまま");
                    Assert.IsFalse(
                        names.Contains("Lower"),
                        $"呼んだ時点から、背後に入力は届かない。実際: {string.Join(", ", names)}"
                    );
                    Assert.IsNull(
                        EventSystem.current.currentSelectedGameObject,
                        "背後の UI の選択は、外れる"
                    );

                    gate.TrySetResult("x");
                    await TestAsync.Result(upperTask, "上の結果");
                    CollectionAssert.Contains(
                        await RaycastCenterAsync(),
                        "Lower",
                        "戻ったら、背後に入力が届く"
                    );

                    release.TrySetResult("end");
                    await TestAsync.Result(lowerTask, "背後の結果");
                }
                finally
                {
                    Object.Destroy(eventSystemObject);
                }
            });

        [UnityTest]
        public IEnumerator Selection_does_not_stay_on_lower_session_while_upper_is_loading() =>
            UniTask.ToCoroutine(async () =>
            {
                var eventSystemObject = new GameObject("EventSystem", typeof(EventSystem));
                var outside = new GameObject("Outside", typeof(RectTransform), typeof(Button));
                try
                {
                    var log = new EventLog();
                    var context = TestContext.Create();
                    var l = new ProbeScreen("L", log, TestPrefabs.Raycast("Lower"));
                    var release = new UniTaskCompletionSource<string>();
                    var lower = OpenLower(l, release);
                    var lowerTask = lower.CallAsync(context, "l");
                    await TestAsync.Until(() => log.Contains("L:Enter(Opened)"), "背後の表示");
                    var lowerTarget = l.Child("Lower");
                    lowerTarget.AddComponent<Button>();

                    // 上の Session は、まだ何も出していない。背後の Session は、見えたまま
                    var gate = new UniTaskCompletionSource<string>();
                    var upper = new ScriptSession(
                        async (_, _, token) => await gate.Task.AttachExternalCancellation(token)
                    );
                    var upperTask = upper.CallAsync(lower, "u");
                    await TestAsync.Until(() => context.Sessions.Count == 2, "上の Session");
                    EventSystem.current.SetSelectedGameObject(outside);
                    await UniTask.Yield();
                    await UniTask.Yield();

                    // キーやパッドの移動は、レイキャスターが無効な物も選択する
                    EventSystem.current.SetSelectedGameObject(lowerTarget);
                    await UniTask.Yield();
                    await UniTask.Yield();
                    Assert.IsTrue(lowerTarget.activeInHierarchy, "背後の物は、見えたまま");
                    Assert.AreSame(
                        outside,
                        EventSystem.current.currentSelectedGameObject,
                        "背後の Session の物に移った選択は、元に戻る"
                    );

                    gate.TrySetResult("x");
                    await TestAsync.Result(upperTask, "上の結果");
                    release.TrySetResult("end");
                    await TestAsync.Result(lowerTask, "背後の結果");
                }
                finally
                {
                    Object.Destroy(outside);
                    Object.Destroy(eventSystemObject);
                }
            });

        [UnityTest]
        public IEnumerator Covering_disables_enabled_raycasters_and_restores_only_those() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var l = new ProbeScreen("L", log, TestPrefabs.Raycast("Lower"));
                var release = new UniTaskCompletionSource<string>();
                var lower = OpenLower(l, release);
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("L:Enter(Opened)"), "背後の表示");

                // 背後のインスタンスに、3D 用のレイキャスターと、利用者が切ってあるレイキャスターを足す
                var root = l.Root!;
                var graphic = root.GetComponent<GraphicRaycaster>();
                var cameraObject = new GameObject(
                    "ViewCamera",
                    typeof(Camera),
                    typeof(PhysicsRaycaster)
                );
                cameraObject.transform.SetParent(root.transform, false);
                var physics = cameraObject.GetComponent<PhysicsRaycaster>();
                var offObject = new GameObject(
                    "OffCanvas",
                    typeof(RectTransform),
                    typeof(Canvas),
                    typeof(GraphicRaycaster)
                );
                offObject.transform.SetParent(root.transform, false);
                var off = offObject.GetComponent<GraphicRaycaster>();
                off.enabled = false;

                var upper = new ProbeScreen("U", log);
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");

                Assert.IsFalse(graphic.enabled, "背後にいる間、UI のレイキャスターは切られる");
                Assert.IsFalse(physics.enabled, "背後にいる間、3D 用のレイキャスターも切られる");

                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");

                Assert.IsTrue(graphic.enabled, "戻ったら、UI のレイキャスターは戻る");
                Assert.IsTrue(physics.enabled, "戻ったら、3D 用のレイキャスターも戻る");
                Assert.IsFalse(off.enabled, "利用者が切ってあったレイキャスターは、切れたまま");

                release.TrySetResult("end");
                await TestAsync.Result(lowerTask, "背後の結果");
            });

        [UnityTest]
        public IEnumerator Lower_stays_active_when_first_screen_under_cover_has_no_view() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create(new RecordingTransition(log));
                var a = new ProbeScreen("A", log);
                var release = new UniTaskCompletionSource<string>();
                var lower = OpenLower(a, release);
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(
                    () => log.Contains("A:Enter(Opened)") && !context.IsOperating,
                    "背後の表示"
                );
                var root = a.Root!;

                // 画面を隠している間に、プレハブを持たない Screen を最初に出して、待つ
                var noView = new ProbeScreen("N", log, ProbeScreen.NoPrefab);
                bool? lowerActiveAtEnter = null;
                noView.OnEnter = () =>
                {
                    lowerActiveAtEnter = root.activeSelf;
                    return UniTask.CompletedTask;
                };
                var gate = new UniTaskCompletionSource<string>();
                var upper = new ScriptSession(
                    async (session, _, cancellationToken) =>
                    {
                        await session.NewLayer().ShowAsync(noView, "n");
                        return await gate.Task.AttachExternalCancellation(cancellationToken);
                    }
                );
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(
                    () => log.Contains("N:Enter(Opened)") && !context.IsOperating,
                    "上の表示"
                );

                Assert.AreEqual(
                    true,
                    lowerActiveAtEnter,
                    "プレハブを持つ Screen を出さないなら、先に非アクティブにすることもしない"
                );
                Assert.IsTrue(
                    root.activeSelf,
                    "上が見せる物を出していないので、背後は非アクティブにしない"
                );

                gate.TrySetResult("x");
                await TestAsync.Result(upperTask, "上の結果");
                release.TrySetResult("end");
                await TestAsync.Result(lowerTask, "背後の結果");
            });

        [UnityTest]
        public IEnumerator Lower_stays_hidden_between_screens_called_by_session_without_views() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var release = new UniTaskCompletionSource<string>();
                var lower = OpenLower(a, release);
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "背後の表示");
                var root = a.Root!;

                // Screen を出さない Session が、Screen を1つ出す Session を2つ、順に呼ぶ。間で待つ
                var first = new ProbeScreen("S1", log);
                var second = new ProbeScreen("S2", log) { BelowMode = BelowMode.Unload };
                var between = new UniTaskCompletionSource();
                var flow = new ScriptSession(
                    async (session, _, cancellationToken) =>
                    {
                        await first.CallAsync(session, "1", cancellationToken);
                        await between.Task;
                        await second.CallAsync(session, "2", cancellationToken);
                        return "flow";
                    }
                );
                var flowTask = flow.CallAsync(lower, "f");
                await TestAsync.Until(() => log.Contains("S1:Enter(Opened)"), "1つ目の表示");
                Assert.IsFalse(root.activeSelf, "1つ目が出たら、背後は非アクティブになる");

                first.Finish("x");
                await TestAsync.Until(
                    () => first.IsDisposedProbe && !context.IsOperating,
                    "1つ目が閉じる"
                );
                Assert.IsFalse(root.activeSelf, "1つ目と2つ目の間で、背後は見えない");

                between.TrySetResult();
                await TestAsync.Until(() => log.Contains("S2:Enter(Opened)"), "2つ目の表示");
                second.Finish("y");
                await TestAsync.Result(flowTask, "流れの結果");

                Assert.IsTrue(a.HasPrefabInstance, "全部閉じたら、背後は戻る");
                Assert.AreEqual(
                    2,
                    log.CountOf("A:Instantiated"),
                    "背後を再生成するのは、戻るときの1回だけ"
                );

                release.TrySetResult("end");
                await TestAsync.Result(lowerTask, "背後の結果");
            });

        [UnityTest]
        public IEnumerator Failed_first_show_under_cover_does_not_leave_lower_stopped() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var release = new UniTaskCompletionSource<string>();
                var lower = OpenLower(a, release);
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "背後の表示");
                var root = a.Root!;

                // 上の Session が、演出つきで最初の Screen を出そうとして、読み込みに失敗する。その後、何も出さずに待つ
                var broken = new ProbeScreen("Broken", log);
                broken.InstantiatedException = new InvalidOperationException("load failed");
                var failed = false;
                var gate = new UniTaskCompletionSource<string>();
                var upper = new ScriptSession(
                    async (session, _, cancellationToken) =>
                    {
                        try
                        {
                            await session
                                .NewLayer()
                                .ShowAsync(broken, "b", new RecordingTransition(log));
                        }
                        catch (InvalidOperationException)
                        {
                            failed = true;
                        }
                        return await gate.Task.AttachExternalCancellation(cancellationToken);
                    }
                );
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(() => failed && !context.IsOperating, "上の失敗");

                Assert.IsTrue(
                    root.activeSelf,
                    "上が何も出せなかったら、背後は非アクティブなままにしない"
                );

                gate.TrySetResult("x");
                await TestAsync.Result(upperTask, "上の結果");
                release.TrySetResult("end");
                await TestAsync.Result(lowerTask, "背後の結果");
            });

        [UnityTest]
        public IEnumerator Lower_is_stopped_before_upper_view_loads_when_covered() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var transition = new RecordingTransition(log);
                var context = TestContext.Create(transition);
                var a = new ProbeScreen("A", log);
                var release = new UniTaskCompletionSource<string>();
                var lower = OpenLower(a, release);
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "背後の表示");
                var root = a.Root!;

                bool? lowerActiveWhenUpperLoads = null;
                var upper = new ProbeScreen("U", log);
                upper.OnInstantiated = () => lowerActiveWhenUpperLoads = root.activeSelf;
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");

                Assert.AreEqual(
                    false,
                    lowerActiveWhenUpperLoads,
                    "画面を隠している間に出すときは、上のプレハブを読み込む前に、背後を非アクティブにする"
                );

                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");
                release.TrySetResult("end");
                await TestAsync.Result(lowerTask, "背後の結果");
            });

        [UnityTest]
        public IEnumerator Canceled_lower_session_is_not_shown_again_before_closing() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var release = new UniTaskCompletionSource<string>();
                var lower = OpenLower(a, release);
                using var cancellation = new CancellationTokenSource();
                var lowerTask = lower.CallAsync(context, "l", cancellation.Token);
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "背後の表示");

                // 背後を非アクティブにする（既定）Session を重ねる
                var upper = new ProbeScreen("U", log);
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");

                cancellation.Cancel();
                await TestAsync.Settle(lowerTask, "背後の終了");
                await TestAsync.Settle(upperTask, "上の終了");

                Assert.AreEqual(0, context.Sessions.Count);
                Assert.AreEqual(
                    false,
                    a.ActiveAtUnload,
                    "すぐ閉じる背後のインスタンスは、非アクティブなまま閉じる。閉じる前に、もう一度見せない"
                );
            });

        [UnityTest]
        public IEnumerator Prefab_asset_is_released_once_when_closed_while_unloaded() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var key = TestPrefabs.Custom("A");
                var a = new ProbeScreen("A", log, key);
                var release = new UniTaskCompletionSource<string>();
                var lower = OpenLower(a, release);
                using var cancellation = new CancellationTokenSource();
                var lowerTask = lower.CallAsync(context, "l", cancellation.Token);
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "背後の表示");

                // 背後をアンロードする Session を重ねてから、背後ごと閉じる。背後は、アンロードしたまま閉じる
                var upper = new ProbeScreen("U", log) { BelowMode = BelowMode.Unload };
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");
                Assert.AreEqual(
                    1,
                    context.Prefabs().UnloadCountOf(key),
                    "アンロードするときに、アセットを1回解放した"
                );

                cancellation.Cancel();
                await TestAsync.Settle(lowerTask, "背後の終了");
                await TestAsync.Settle(upperTask, "上の終了");

                Assert.IsTrue(a.IsDisposedProbe);
                Assert.AreEqual(1, context.Prefabs().LoadCountOf(key));
                Assert.AreEqual(
                    1,
                    context.Prefabs().UnloadCountOf(key),
                    "アンロードしてある間に閉じても、解放を重ねて頼まない"
                );
            });

        [UnityTest]
        public IEnumerator Canceled_token_before_call_throws_without_opening() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                using var cancellation = new CancellationTokenSource();
                cancellation.Cancel();
                var screen = new ProbeScreen("S", log);

                var exception = await TestAsync.Settle(
                    screen.CallAsync(context, "a", cancellation.Token),
                    "呼び出し"
                );

                Assert.IsInstanceOf<OperationCanceledException>(exception);
                Assert.AreEqual(0, log.Entries.Count, "何も始まっていない");
                Assert.AreEqual(0, context.Sessions.Count);
            });

        [UnityTest]
        public IEnumerator Exception_in_start_closes_session_and_restores_below() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var x = new ProbeScreen("X", log);
                var upper = new ScriptSession(
                    async (session, _, _) =>
                    {
                        await session.NewLayer().ShowAsync(x, "x");
                        throw new InvalidOperationException("boom");
                    },
                    BelowMode.Unload
                );
                var lower = new ScriptSession(
                    async (session, _, cancellationToken) =>
                    {
                        await session.NewLayer().ShowAsync(a, "a");
                        try
                        {
                            return await upper.CallAsync(session, "u", cancellationToken);
                        }
                        catch (InvalidOperationException exception)
                        {
                            return "caught:" + exception.Message;
                        }
                    }
                );

                var result = await TestAsync.Result(lower.CallAsync(context, "l"), "背後の結果");

                Assert.AreEqual("caught:boom", result, "原因が、呼んだ側に届く");
                Assert.IsTrue(x.IsDisposedProbe, "失敗した Session の Screen は片付く");
                Assert.AreEqual(
                    2,
                    log.CountOf("A:Instantiated"),
                    "アンロードした背後は再生成される"
                );
                Assert.IsTrue(log.Contains("A:Enter(Resumed,reloaded)"), "呼んだ側は再開する");
                Assert.AreEqual(0, context.Sessions.Count);
            });

        [UnityTest]
        public IEnumerator Operation_during_operation_is_rejected() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var gate = new UniTaskCompletionSource();
                var slow = new ProbeScreen("S", log) { EnterGate = gate };
                var release = new UniTaskCompletionSource<string>();
                TestLayer? first = null;
                TestLayer? second = null;
                var session = new ScriptSession(
                    async (s, _, cancellationToken) =>
                    {
                        first = s.NewLayer();
                        second = s.NewLayer();
                        await first.ShowAsync(slow, "s");
                        return await release.Task.AttachExternalCancellation(cancellationToken);
                    }
                );
                var task = session.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("S:Enter(Opened)"), "入場の途中");
                Assert.IsTrue(context.IsOperating);

                Assert.IsInstanceOf<ScreenOperationException>(
                    await TestAsync.Settle(
                        second!.ShowAsync(new ProbeScreen("T", log), "t"),
                        "出す"
                    ),
                    "操作の途中に、別の Screen は出せない"
                );
                Assert.IsInstanceOf<ScreenOperationException>(
                    await TestAsync.Settle(
                        new ProbeScreen("V", log).CallAsync(session, "v"),
                        "呼ぶ"
                    ),
                    "操作の途中に、Session は呼べない"
                );

                gate.TrySetResult();
                await TestAsync.Until(() => !context.IsOperating, "操作の終わり");
                Assert.AreSame(slow, first?.Current, "先の操作は、最後まで進む");
                Assert.IsNull(second!.Current);
                Assert.IsFalse(log.Contains("T:Initialize(t)"), "拒まれた操作は、何も始めていない");

                release.TrySetResult("end");
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Operation_from_hook_is_rejected_instead_of_hanging() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                TestLayer? other = null;
                var screen = new ProbeScreen("H", log);
                // 入場のフックの中から、別の Screen を出そうとする
                screen.OnEnter = () => other!.ShowAsync(new ProbeScreen("I", log), "i");
                Exception? caught = null;
                var session = new ScriptSession(
                    async (s, _, _) =>
                    {
                        var layer = s.NewLayer();
                        other = s.NewLayer();
                        try
                        {
                            await layer.ShowAsync(screen, "h");
                        }
                        catch (Exception exception)
                        {
                            caught = exception;
                        }
                        return "end";
                    }
                );

                var result = await TestAsync.Result(session.CallAsync(context, "a"), "結果");

                Assert.AreEqual("end", result, "止まらずに終わる");
                Assert.IsInstanceOf<ScreenOperationException>(
                    caught,
                    "フックの中からの操作は、例外になる"
                );
                Assert.IsTrue(screen.IsDisposedProbe, "出すのに失敗した Screen は片付く");
                Assert.IsFalse(context.IsOperating);
            });

        /// <summary>
        /// 前の操作が終わり、最前面に戻るのを待つ。README の「知っておくこと」と同じ書き方。
        /// </summary>
        private static UniTask WaitUntilReady(ScriptSession session) =>
            UniTask.WaitUntil(
                () => session.IsTop && session.Context is { IsOperating: false },
                cancellationToken: session.LifetimeToken
            );

        private static async UniTask ShowWhenReady(ScriptSession session, ProbeScreen screen)
        {
            await WaitUntilReady(session);
            await session.Show(session.ReadNextLayer(), screen, "x");
        }

        [UnityTest]
        public IEnumerator Shows_waiting_for_the_previous_operation_run_one_by_one() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var gate = new UniTaskCompletionSource();
                var slow = new ProbeScreen("S", log) { EnterGate = gate };
                var first = new ProbeScreen("A", log);
                var second = new ProbeScreen("B", log);
                var third = new ProbeScreen("C", log);
                var release = new UniTaskCompletionSource<string>();
                var session = OpenLower(slow, release);
                var task = session.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("S:Enter(Opened)"), "入場の途中");

                // 同じ操作の終わりを、3つの流れが、同時に待つ
                var waiting = UniTask.WhenAll(
                    ShowWhenReady(session, first),
                    ShowWhenReady(session, second),
                    ShowWhenReady(session, third)
                );
                for (var i = 0; i < 3; i++)
                {
                    await UniTask.Yield();
                }
                Assert.AreEqual(1, session.Screens.Count, "前の操作が終わるまでは、出さない");

                gate.TrySetResult();
                await TestAsync.Done(waiting, "待っていた3つ");
                CollectionAssert.AreEquivalent(
                    new[] { slow, first, second, third },
                    session.Screens,
                    "どれも断られず、どれも閉じられない"
                );

                release.TrySetResult("end");
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Show_waiting_until_ready_waits_for_upper_session_to_close() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var release = new UniTaskCompletionSource<string>();
                var session = OpenLower(new ProbeScreen("S", log), release);
                var task = session.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("S:Enter(Opened)"), "背後の表示");
                var upper = new ProbeScreen("U", log);
                var upperTask = upper.CallAsync(session, "u");
                await TestAsync.Until(
                    () => upper.HasPrefabInstance && !context.IsOperating,
                    "上の表示"
                );

                // 操作の途中かだけを見て待つと、背後にいる間に、待ち終わる
                await UniTask.WaitWhile(() => session.Context is { IsOperating: true });
                Assert.IsInstanceOf<ScreenOperationException>(
                    await TestAsync.Settle(
                        session.Show(default(Layer).Next.Next, new ProbeScreen("A", log), "a"),
                        "IsTop を見ない"
                    ),
                    "背後にいる間に出そうとして、断られる"
                );

                var shown = new ProbeScreen("B", log);
                var waiting = ShowWhenReady(session, shown);
                await UniTask.Yield();
                await UniTask.Yield();
                Assert.IsNull(shown.Layer, "背後にいる間は、待つ");

                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");
                await TestAsync.Done(waiting, "待っていた物");
                Assert.AreSame(session, shown.Session);

                release.TrySetResult("end");
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Popup_answered_during_another_operation_closes_after_it() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var release = new UniTaskCompletionSource<string>();
                var content = new ProbeScreen("S", log);
                var session = OpenLower(content, release);
                var task = session.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("S:Enter(Opened)"), "表示");

                // 確認のポップアップを出して、答えを待ち、閉じる
                var popup = new ProbeScreen("P", log);
                var popupLayer = session.ReadNextLayer();
                await session.Show(popupLayer, popup, "p");
                async UniTask<string> AnswerAsync()
                {
                    var answer = await popup.Finished.AttachExternalCancellation(
                        session.LifetimeToken
                    );
                    await WaitUntilReady(session);
                    await session.Close(popupLayer);
                    return answer;
                }
                var answering = AnswerAsync();

                // 確認の手前に、別の画面を出している途中に、答えが来る
                var gate = new UniTaskCompletionSource();
                var notice = new ProbeScreen("N", log) { EnterGate = gate };
                var showing = session.Show(session.ReadNextLayer(), notice, "n");
                await TestAsync.Until(() => log.Contains("N:Enter(Opened)"), "入場の途中");
                popup.Finish("yes");
                Assert.IsInstanceOf<ScreenOperationException>(
                    await TestAsync.Settle(session.Close(popupLayer), "待たずに閉じる"),
                    "待たずに閉じると、断られる"
                );
                Assert.IsFalse(popup.IsDisposedProbe);

                gate.TrySetResult();
                await TestAsync.Done(showing, "手前の画面");
                Assert.AreEqual("yes", await TestAsync.Result(answering, "答えの続き"));
                CollectionAssert.AreEqual(new[] { content, notice }, session.Screens);

                release.TrySetResult("end");
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Show_waiting_until_ready_is_canceled_when_session_closes() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                using var goHome = new CancellationTokenSource();
                var session = OpenLower(
                    new ProbeScreen("S", log),
                    new UniTaskCompletionSource<string>()
                );
                var task = session.CallAsync(context, "a", goHome.Token);
                await TestAsync.Until(() => log.Contains("S:Enter(Opened)"), "背後の表示");
                var upper = new ProbeScreen("U", log);
                var upperTask = upper.CallAsync(session, "u");
                await TestAsync.Until(
                    () => upper.HasPrefabInstance && !context.IsOperating,
                    "上の表示"
                );

                var late = new ProbeScreen("B", log);
                var waiting = ShowWhenReady(session, late);
                await UniTask.Yield();

                // 上の Session ごと、まとめて閉じる
                goHome.Cancel();
                Assert.IsInstanceOf<OperationCanceledException>(
                    await TestAsync.Settle(waiting, "待っていた物"),
                    "止まったままにならず、キャンセルになる"
                );
                await TestAsync.Settle(upperTask, "上の結果");
                await TestAsync.Settle(task, "結果");
                Assert.IsFalse(log.Contains("B:Initialize(x)"), "何も出さない");
            });

        [UnityTest]
        public IEnumerator Cover_is_lifted_after_show_batch() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var transition = new RecordingTransition(log);
                var context = TestContext.Create(transition);
                var a = new ProbeScreen("A", log);
                var b = new ProbeScreen("B", log);
                var c = new ProbeScreen("C", log);
                var release = new UniTaskCompletionSource<string>();
                var session = new ScriptSession(
                    async (s, _, cancellationToken) =>
                    {
                        var back = s.NewLayer();
                        var middle = s.NewLayer();
                        var front = s.NewLayer();
                        await s.ShowAll(back.With(a, "a"), middle.With(b, "b"), front.With(c, "c"));
                        return await release.Task.AttachExternalCancellation(cancellationToken);
                    }
                );
                var task = session.CallAsync(context, "s");
                await TestAsync.Until(() => log.Contains("Transition:In"), "画面が見える");

                // 画面を隠してから読み込み、全部のインスタンスが揃ってから入場が届き、最後に画面が見える
                log.AssertOrder(
                    "Transition:Out",
                    "A:Instantiated",
                    "B:Instantiated",
                    "C:Instantiated",
                    "A:Enter(Opened)",
                    "B:Enter(Opened)",
                    "C:Enter(Opened)",
                    "Transition:In"
                );
                Assert.AreEqual(1, log.CountOf("Transition:In"), "途中では外れない");
                Assert.Less(
                    log.LastIndexOf("C:Instantiated"),
                    log.IndexOf("A:Enter(Opened)"),
                    "最初の入場は、最後のインスタンスが生成された後に届く"
                );

                release.TrySetResult("end");
                await TestAsync.Result(task, "結果");

                // 閉じるときは、退場してから画面を隠し、画面を隠している間に破棄する
                log.AssertOrder(
                    "C:Exit(Closed)",
                    "B:Exit(Closed)",
                    "A:Exit(Closed)",
                    "Transition:Out",
                    "C:InstanceDestroy",
                    "A:Dispose",
                    "Transition:In"
                );
            });

        [UnityTest]
        public IEnumerator Cover_stays_while_top_session_shows_nothing() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var transition = new RecordingTransition(log);
                var context = TestContext.Create(transition);
                var a = new ProbeScreen("A", log);
                var b = new ProbeScreen("B", log);
                // Screen を出さず、Screen を順に呼ぶだけの Session
                var flow = new ScriptSession(
                    async (s, _, cancellationToken) =>
                    {
                        var first = await a.CallAsync(s, "a", cancellationToken);
                        var second = await b.CallAsync(s, "b", cancellationToken);
                        return first + second;
                    }
                );
                var task = flow.CallAsync(context, "f");

                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "A の表示");
                await TestAsync.Until(() => !transition.IsCovering, "A の画面が見える");
                a.Finish("1");
                await TestAsync.Until(() => log.Contains("B:Enter(Opened)"), "B の表示");

                // A が閉じてから B が出るまで、画面は隠れたまま
                var closed = log.LastIndexOf("A:Dispose");
                var opened = log.IndexOf("B:Enter(Opened)");
                for (var i = closed; i < opened; i++)
                {
                    Assert.AreNotEqual("Transition:In", log.Entries[i], "間で画面が見えた");
                }

                await TestAsync.Until(() => !transition.IsCovering, "B の画面が見える");
                b.Finish("2");

                Assert.AreEqual("12", await TestAsync.Result(task, "結果"));
                Assert.IsFalse(transition.IsCovering, "全部閉じたら、画面が見える");
            });

        [UnityTest]
        public IEnumerator Root_session_runs_with_its_own_context() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var prefabs = new TestPrefabLoader();
                var options = new SessionOptions
                {
                    Transition = new RecordingTransition(log),
                    PrefabLoader = prefabs,
                    SceneLoader = new TestSceneLoader(),
                };
                var a = new ProbeScreen("A", log);
                SessionContext? first = null;
                SessionContext? second = null;

                // 利用者が使う入口。コンテキストは、中で作られる
                var result = await TestAsync.Result(
                    SessionRoot.RunAsync(
                        new ScriptSession(
                            async (s, args, _) =>
                            {
                                first = s.Context;
                                await s.NewLayer().ShowAsync(a, args);
                                // 設定は、呼んだ時点で写し取られている。後から書き換えても、届かない
                                options.Transition = null;
                                Assert.IsNotNull(s.Context!.Transition);
                                Assert.AreSame(prefabs, s.Context.PrefabLoader);
                                Assert.AreEqual(1, s.Context.Sessions.Count);
                                return "end:" + args;
                            }
                        ),
                        "x",
                        options
                    ),
                    "1回目"
                );
                Assert.AreEqual("end:x", result);
                Assert.IsTrue(log.Contains("A:Initialize(x)"));
                Assert.AreEqual(0, first?.Sessions.Count, "ルートが閉じると、スタックは空になる");

                // もう一度呼ぶと、新しいコンテキストになる（再起動）
                await TestAsync.Result(
                    SessionRoot.RunAsync(
                        new ScriptSession(
                            (s, _, _) =>
                            {
                                second = s.Context;
                                return UniTask.FromResult("end");
                            }
                        ),
                        "y",
                        options
                    ),
                    "2回目"
                );
                Assert.AreNotSame(first, second, "呼ぶたびに、新しいコンテキストを作る");
            });

        private sealed class QuietSession : Session<string>
        {
            public string? Args { get; private set; }

            protected override UniTask InitializeAsync(
                string args,
                CancellationToken cancellationToken
            )
            {
                Args = args;
                Complete();
                return UniTask.CompletedTask;
            }
        }

        [UnityTest]
        public IEnumerator Root_without_result_runs() =>
            UniTask.ToCoroutine(async () =>
            {
                var options = new SessionOptions
                {
                    PrefabLoader = new TestPrefabLoader(),
                    SceneLoader = new TestSceneLoader(),
                };

                // 結果を返さない Session も、ルートとして呼べる。設定を省くこともできる
                var session = new QuietSession();
                await TestAsync.Done(SessionRoot.RunAsync(session, "s", options), "設定あり");
                Assert.AreEqual("s", session.Args);

                var another = new QuietSession();
                await TestAsync.Done(SessionRoot.RunAsync(another, "c"), "設定なし");
                Assert.AreEqual("c", another.Args);

                // 無い物を渡したときの例外は、呼んだ時点では投げず、待ったときに届く
                var noSession = SessionRoot.RunAsync((QuietSession)null!, "x");
                Assert.IsInstanceOf<ArgumentNullException>(
                    await TestAsync.Settle(noSession, "無い Session")
                );
            });

        [Test]
        public void Root_entry_and_options_are_public()
        {
            // テストのアセンブリからは、基盤の中も見える。利用者に見える形であることは、型を調べて確かめる
            Assert.IsTrue(typeof(SessionRoot).IsPublic);
            Assert.IsTrue(typeof(SessionOptions).IsPublic);
            var entries = 0;
            foreach (var method in typeof(SessionRoot).GetMethods())
            {
                if (method.Name == nameof(SessionRoot.RunAsync))
                {
                    entries++;
                    Assert.AreNotEqual(
                        typeof(SessionContext),
                        method.GetParameters()[0].ParameterType,
                        "コンテキストを受け取る入口は、公開しない"
                    );
                }
            }
            Assert.AreEqual(1, entries, "入口は1つ。結果の無い Session も、同じ入口で呼ぶ");

            foreach (var name in new[] { "Transition", "PrefabLoader", "SceneLoader" })
            {
                var property = typeof(SessionOptions).GetProperty(name);
                Assert.IsNotNull(property, name);
                Assert.IsTrue(
                    property?.SetMethod is { IsPublic: true },
                    $"{name} は、外から設定できる"
                );
            }
        }

        [Test]
        public void Context_cannot_be_created_or_changed_from_outside()
        {
            Assert.AreEqual(
                0,
                typeof(SessionContext).GetConstructors().Length,
                "コンテキストは、外から作れない"
            );
            foreach (var method in typeof(SessionContext).GetMethods())
            {
                Assert.IsFalse(
                    method.IsStatic && method.ReturnType == typeof(SessionContext),
                    $"コンテキストを作る公開のメソッドは無い: {method.Name}"
                );
            }
            Assert.IsFalse(
                TestContext.Create().Sessions is IList<SessionBase> { IsReadOnly: false },
                "スタックにある Session の一覧は、書き込める型に戻せない"
            );
            foreach (var property in typeof(SessionContext).GetProperties())
            {
                var setter = property.SetMethod;
                Assert.IsTrue(
                    setter == null || !setter.IsPublic,
                    $"設定は、外から書き換えられない: {property.Name}"
                );
            }
        }
    }
}
