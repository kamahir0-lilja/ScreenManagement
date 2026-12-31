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
    /// Session を呼ぶ、待つ、覆う、閉じる、の動作のテスト。
    /// </summary>
    public sealed class SessionTests : ScreenManagementTestBase
    {
        /// <summary>
        /// 下の Session を開いて、Screen を1つ出した状態にする。release に結果を入れると閉じる。
        /// </summary>
        private static ScriptSession OpenLower(
            ProbeScreen screen,
            UniTaskCompletionSource<string> release,
            Action<SessionLayer> onLayer = null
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
        /// 下を降ろす上の Session を呼び、Screen「U」を出す。上の Session のシーンは、降ろし終わるのを待たない読み込み口で降ろす。
        /// 降ろし終わるのを待つと、その間に、キャンセルされた下の Session が閉じ始める。
        /// 閉じ始めた後では、「これから閉じるか」をトークンで見る守りが無くても、再開されないので、守りを確かめられない。
        /// </summary>
        private static UniTask<string> CallUnloadingUpper(
            SessionContext context,
            ISessionCaller caller,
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
                    return await u.WaitForResultAsync(token);
                },
                BelowMode.Unload,
                scene: "Upper"
            );
            return upper.CallAsync(caller, "u", cancellationToken);
        }

        /// <summary>
        /// 画面の中央で当たり判定を取り、当たった物の名前を、手前から順に返す。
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
            public string Args { get; private set; }

            public bool Finished { get; private set; }

            protected override async UniTask RunAsync(string args, CancellationToken cancellationToken)
            {
                Args = args;
                await UniTask.Yield(cancellationToken);
                Finished = true;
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
                Assert.IsTrue(session.Finished, "中身が終わるまで待つ");
                Assert.AreEqual(0, context.Sessions.Count, "中身が終わると、閉じる");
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

                var result = await TestAsync.Result(session.CallAsync(context, "args"), "Session の結果");

                Assert.AreEqual("result:args", result);
                Assert.AreEqual(0, context.Sessions.Count, "閉じた Session は、積まれたままにならない");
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
        public IEnumerator Screen_called_alone_returns_its_result() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var screen = new ProbeScreen("S", log);

                var task = screen.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("S:Enter(Opened)"), "入場");
                Assert.AreEqual(1, context.Sessions.Count, "Screen を1つだけ出す Session に包まれる");
                Assert.IsTrue(screen.IsPrefabLoaded);
                Assert.IsNotNull(screen.View, "ビューのコンポーネントを受け取っている");

                screen.Finish("done");

                Assert.AreEqual("done", await TestAsync.Result(task, "Screen の結果"));
                Assert.AreEqual(0, context.Sessions.Count);
                Assert.IsTrue(screen.IsDisposedProbe);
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
                        await session.ShowAll(back.With(a, "a"), middle.With(b, "b"), front.With(c, "c"));
                        return await release.Task.AttachExternalCancellation(cancellationToken);
                    }
                );
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("C:Enter(Opened)"), "下の Session の表示");

                var upper = new ProbeScreen("U", log);
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の Session の表示");

                // 覆われるときは、手前の Layer から全部に届く
                log.AssertOrder("C:Exit(Paused)", "B:Exit(Paused)", "A:Exit(Paused)", "U:Initialize(u)");

                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の Session の結果");

                // 戻るときは、奥の Layer から全部に届く
                log.AssertOrder("U:Dispose", "A:Enter(Resumed)", "B:Enter(Resumed)", "C:Enter(Resumed)");

                release.TrySetResult("end");
                await TestAsync.Result(lowerTask, "下の Session の結果");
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
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "下の表示");
                var root = a.Root;

                var upper = new ProbeScreen("U", log);
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");

                Assert.IsFalse(root.activeSelf, "覆われた下のビューは止まる");
                Assert.IsTrue(a.IsPrefabLoaded, "降ろされてはいない");

                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");

                Assert.IsTrue(root.activeSelf, "戻ったら動く");
                Assert.AreEqual(1, log.CountOf("A:PrefabLoaded"), "作り直していない");
                Assert.IsTrue(log.Contains("A:Enter(Resumed)"));

                release.TrySetResult("end");
                await TestAsync.Result(lowerTask, "下の結果");
            });

        [UnityTest]
        public IEnumerator Keep_active_leaves_lower_views_active() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var release = new UniTaskCompletionSource<string>();
                var lower = OpenLower(a, release);
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "下の表示");

                var upper = new ProbeScreen("U", log) { AloneMode = BelowMode.KeepActive };
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");

                Assert.IsTrue(a.Root.activeSelf, "そのまま動かす、を選ぶと止まらない");
                Assert.IsTrue(log.Contains("A:Exit(Paused)"), "一時停止は届く");

                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");
                release.TrySetResult("end");
                await TestAsync.Result(lowerTask, "下の結果");
            });

        [UnityTest]
        public IEnumerator Unload_below_unloads_and_restores_lower_views() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var upper = new ProbeScreen("U", log) { AloneMode = BelowMode.Unload };
                var lower = new ScriptSession(
                    async (session, _, cancellationToken) =>
                    {
                        await session.NewLayer().ShowAsync(a, "a");
                        var kept = "kept";
                        // 待っている間、下のビューは降ろされる。本体は残り、続きから再開する
                        var result = await upper.CallAsync(session, "u", cancellationToken);
                        return kept + ":" + result;
                    }
                );
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");

                Assert.IsFalse(a.IsPrefabLoaded, "下のビューは降ろされている");
                Assert.AreEqual(1, log.CountOf("A:PrefabUnload"));
                Assert.IsNull(a.View, "受け取っていたビューの参照は外れる");

                upper.Finish("x");

                Assert.AreEqual("kept:x", await TestAsync.Result(lowerTask, "下の結果"));
                Assert.AreEqual(2, log.CountOf("A:PrefabLoaded"), "戻るときに作り直す");
                Assert.AreEqual(2, log.CountOf("A:PrefabLoaded"));
                Assert.IsTrue(log.Contains("A:Enter(Resumed,reloaded)"), "作り直したことが、入場で分かる");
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
                await TestAsync.Until(() => log.Contains("B:Enter(Opened)"), "下の表示");

                var upper = new ProbeScreen("U", log) { AloneMode = BelowMode.Unload };
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");

                // 降ろすのは手前から
                log.AssertOrder("B:PrefabUnload", "A:PrefabUnload", "U:PrefabLoaded");

                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");

                // 作り直すのは奥から。全部が揃ってから、再開が届く
                log.AssertOrder(
                    "U:Dispose",
                    "A:PrefabLoading",
                    "A:PrefabLoaded",
                    "B:PrefabLoading",
                    "B:PrefabLoaded",
                    "A:Enter(Resumed,reloaded)",
                    "B:Enter(Resumed,reloaded)"
                );

                release.TrySetResult("end");
                await TestAsync.Result(lowerTask, "下の結果");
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
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "下の表示");
                // 下の Session のシーンに、利用者が隠してあるルートを足す
                var main = a.Root;
                var hidden = TestSceneLoader.AddRoot(lower.Scene, "Hidden");
                hidden.SetActive(false);
                Assert.IsTrue(main.activeSelf);
                Assert.IsFalse(hidden.activeSelf, "利用者が隠しているルート");

                var upper = new ProbeScreen("U", log);
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");
                Assert.IsFalse(main.activeSelf, "覆われた下の物は止まる");

                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");

                Assert.IsTrue(main.activeSelf, "止めた物は、動き出す");
                Assert.IsFalse(hidden.activeSelf, "元から隠してあった物は、隠れたまま");

                release.TrySetResult("end");
                await TestAsync.Result(lowerTask, "下の結果");
            });

        [UnityTest]
        public IEnumerator Sessions_are_unloaded_from_top_and_restored_from_bottom() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var release = new UniTaskCompletionSource<string>();
                var bottom = OpenLower(a, release);
                var bottomTask = bottom.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "一番下の表示");

                // 下をそのまま動かす Session を重ねる。一番下と真ん中のビューが、両方ある状態になる
                var b = new ProbeScreen("B", log) { AloneMode = BelowMode.KeepActive };
                var middleTask = b.CallAsync(bottom, "b");
                await TestAsync.Until(() => log.Contains("B:Enter(Opened)"), "真ん中の表示");

                // さらに、下を降ろす Session を重ねる
                var upper = new ProbeScreen("U", log) { AloneMode = BelowMode.Unload };
                var upperTask = upper.CallAsync(b, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "一番上の表示");

                // 降ろすのは、上の Session から
                log.AssertOrder("B:PrefabUnload", "A:PrefabUnload", "U:PrefabLoaded");

                upper.Finish("x");
                await TestAsync.Result(upperTask, "一番上の結果");

                // 作り直すのは、下の Session から
                log.AssertOrder("U:Dispose", "A:PrefabLoaded", "B:PrefabLoaded", "B:Enter(Resumed,reloaded)");
                Assert.Less(log.LastIndexOf("A:PrefabLoaded"), log.LastIndexOf("B:PrefabLoaded"));

                b.Finish("y");
                await TestAsync.Result(middleTask, "真ん中の結果");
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
                Assert.AreEqual(0, context.Sessions.Count, "中身がトークンを見ていなくても、閉じる");
                Assert.IsTrue(a.IsDisposedProbe);
            });

        [UnityTest]
        public IEnumerator Always_unload_below_switch_unloads_for_any_session() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                // 設定（SessionOptions）で渡す
                var context = TestContext.Create(alwaysUnloadBelow: true);
                var a = new ProbeScreen("A", log);
                var release = new UniTaskCompletionSource<string>();
                var lower = OpenLower(a, release);
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "下の表示");

                // 下の扱いを選んでいない（既定は、止める）Screen を呼ぶ
                var upper = new ProbeScreen("U", log);
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");

                Assert.IsFalse(a.IsPrefabLoaded, "開発用のスイッチで、どの呼び出しでも降ろされる");

                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");
                Assert.IsTrue(a.IsPrefabLoaded);

                release.TrySetResult("end");
                await TestAsync.Result(lowerTask, "下の結果");
            });

        [UnityTest]
        public IEnumerator Covered_session_rejects_operations() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var release = new UniTaskCompletionSource<string>();
                SessionLayer layer = default;
                var lower = OpenLower(a, release, l => layer = l);
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "下の表示");

                var upper = new ProbeScreen("U", log);
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");

                Assert.Throws<ScreenOperationException>(() => lower.NewLayer(), "Layer を足せない");
                Assert.IsInstanceOf<ScreenOperationException>(
                    await TestAsync.Settle(layer.ShowAsync(new ProbeScreen("X", log), "x"), "出す"),
                    "Screen を出せない"
                );
                Assert.IsInstanceOf<ScreenOperationException>(
                    await TestAsync.Settle(layer.CloseAsync(), "閉じる"),
                    "Screen を閉じられない"
                );
                Assert.IsInstanceOf<ScreenOperationException>(
                    await TestAsync.Settle(new ProbeScreen("Y", log).CallAsync(lower, "y"), "呼ぶ"),
                    "覆われている Session からは呼べない"
                );
                Assert.IsInstanceOf<ScreenOperationException>(
                    await TestAsync.Settle(new ProbeScreen("Z", log).CallAsync(a, "z"), "呼ぶ"),
                    "覆われている Session の Screen からは呼べない"
                );
                Assert.AreSame(a, layer.Current, "下の顔ぶれは変わっていない");
                Assert.IsFalse(a.IsDisposedProbe);

                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");
                release.TrySetResult("end");
                await TestAsync.Result(lowerTask, "下の結果");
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

                Assert.AreEqual(2, context.Sessions.Count, "上が開いている間は、下は閉じない");
                Assert.IsFalse(a.IsDisposedProbe);

                upper.Finish("x");

                Assert.AreEqual("lower", await TestAsync.Result(lowerTask, "下の結果"));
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

                var exception = await TestAsync.Settle(lowerTask, "下の終了");
                Assert.IsInstanceOf<OperationCanceledException>(exception);
                Assert.AreEqual(0, context.Sessions.Count);
                // 上から順に閉じる
                log.AssertOrder("U:Exit(Closed)", "U:Dispose", "A:Dispose");
                Assert.IsTrue(a.IsDisposedProbe);
                Assert.IsFalse(log.Contains("A:Enter(Resumed)"), "すぐ閉じる下の Screen に、再開は届かない");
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
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "下の表示");

                // 下の中身が待ちに入った後で、上を呼ぶ（ボタンの処理から呼ぶ場合に当たる）
                var upperTask = CallUnloadingUpper(context, lower, log);
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");

                cancellation.Cancel();
                await TestAsync.Settle(lowerTask, "下の終了");
                await TestAsync.Settle(upperTask, "上の終了");

                Assert.AreEqual(0, context.Sessions.Count);
                log.AssertOrder("U:Dispose", "A:Dispose");
                Assert.AreEqual(1, log.CountOf("A:PrefabLoaded"), "すぐ閉じる下のビューは、作り直されない");
                Assert.IsFalse(log.Contains("A:Enter(Resumed)"), "すぐ閉じる下の Screen に、再開は届かない");
                Assert.IsFalse(log.Contains("A:Enter(Resumed,reloaded)"), "すぐ閉じる下の Screen に、再開は届かない");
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
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "下の表示");

                // 上にも、同じトークンを渡す
                var upperTask = CallUnloadingUpper(context, lower, log, cancellation.Token);
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");

                cancellation.Cancel();
                await TestAsync.Settle(lowerTask, "下の終了");
                await TestAsync.Settle(upperTask, "上の終了");

                Assert.AreEqual(0, context.Sessions.Count);
                log.AssertOrder("U:Dispose", "A:Dispose");
                Assert.AreEqual(1, log.CountOf("A:PrefabLoaded"), "すぐ閉じる下のビューは、作り直されない");
                Assert.IsFalse(log.Contains("A:Enter(Resumed)"), "すぐ閉じる下の Screen に、再開は届かない");
                Assert.IsFalse(log.Contains("A:Enter(Resumed,reloaded)"), "すぐ閉じる下の Screen に、再開は届かない");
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
                var upperTask = CallUnloadingUpper(context, b, log);
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "一番上の表示");

                // 一番下のトークンだけをキャンセルする
                cancellation.Cancel();
                await TestAsync.Settle(bottomTask, "一番下の終了");
                await TestAsync.Settle(middleTask, "真ん中の終了");
                await TestAsync.Settle(upperTask, "一番上の終了");

                Assert.AreEqual(0, context.Sessions.Count);
                log.AssertOrder("U:Dispose", "B:Dispose", "A:Dispose");
                Assert.AreEqual(1, log.CountOf("B:PrefabLoaded"), "すぐ閉じる真ん中のビューは、作り直されない");
                Assert.AreEqual(1, log.CountOf("A:PrefabLoaded"), "すぐ閉じる一番下のビューも、作り直されない");
                foreach (var name in new[] { "A", "B" })
                {
                    Assert.IsFalse(log.Contains($"{name}:Enter(Resumed)"), $"すぐ閉じる {name} に、再開は届かない");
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
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "下の表示");

                // メインスレッドではないスレッドで、キャンセルする
                await UniTask.RunOnThreadPool(() => cancellation.Cancel());

                var exception = await TestAsync.Settle(lowerTask, "終了");
                Assert.IsInstanceOf<OperationCanceledException>(exception);
                Assert.AreEqual(0, context.Sessions.Count);
                Assert.AreEqual(mainThread, a.DisposeThreadId, "閉じる手続きは、メインスレッドで行われる");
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
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "下の表示");
                var root = a.Root;

                // 上の Session は、Screen を出す前に待つ（アセットの読み込みなどに当たる）
                var gate = new UniTaskCompletionSource();
                var x = new ProbeScreen("X", log);
                var upperRelease = new UniTaskCompletionSource<string>();
                var upper = new ScriptSession(
                    async (session, _, cancellationToken) =>
                    {
                        await gate.Task;
                        await session.NewLayer().ShowAsync(x, "x");
                        return await upperRelease.Task.AttachExternalCancellation(cancellationToken);
                    }
                );
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(() => context.Sessions.Count == 2, "上の Session が積まれる");

                Assert.IsTrue(log.Contains("A:Exit(Paused)"), "一時停止は、呼んだ時点で届く");
                Assert.IsTrue(root.activeSelf, "上がまだ何も出していない間は、下は見えたまま");

                gate.TrySetResult();
                await TestAsync.Until(() => log.Contains("X:Enter(Opened)"), "上の表示");
                Assert.IsFalse(root.activeSelf, "上が出し終えたら、下は止まる");

                upperRelease.TrySetResult("x");
                await TestAsync.Result(upperTask, "上の結果");
                Assert.IsTrue(root.activeSelf);
                release.TrySetResult("end");
                await TestAsync.Result(lowerTask, "下の結果");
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
                    await TestAsync.Until(() => log.Contains("L:Enter(Opened)"), "下の表示");

                    // 下をそのまま動かす Session。奥の Layer に当たり判定があり、手前の Layer には無い
                    var back = new ProbeScreen("B", log, TestPrefabs.Raycast("Back"));
                    var front = new ProbeScreen("F", log, TestPrefabs.Raycast("Front", raycastTarget: false));
                    var upperRelease = new UniTaskCompletionSource<string>();
                    var upper = new ScriptSession(
                        async (session, _, cancellationToken) =>
                        {
                            var backLayer = session.NewLayer();
                            var frontLayer = session.NewLayer();
                            await session.ShowAll(backLayer.With(back, "b"), frontLayer.With(front, "f"));
                            return await upperRelease.Task.AttachExternalCancellation(cancellationToken);
                        },
                        BelowMode.KeepActive
                    );
                    var upperTask = upper.CallAsync(lower, "u");
                    await TestAsync.Until(() => log.Contains("F:Enter(Opened)"), "上の表示");

                    var names = await RaycastCenterAsync();
                    var report = string.Join(", ", names);

                    Assert.Greater(names.Count, 0, "当たり判定が1つも取れていない");
                    Assert.AreEqual(
                        "Back",
                        names[0],
                        $"入力は、手前の Layer を抜けて、奥の Layer に届く。実際: {report}"
                    );
                    Assert.IsFalse(names.Contains("Lower"), $"下の Session のビューには、当たらない。実際: {report}");

                    upperRelease.TrySetResult("x");
                    await TestAsync.Result(upperTask, "上の結果");
                    release.TrySetResult("end");
                    await TestAsync.Result(lowerTask, "下の結果");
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
                    await TestAsync.Until(() => log.Contains("L:Enter(Opened)"), "下の表示");

                    // 上の Screen のビューは、カメラに描く Canvas
                    var upper = new ProbeScreen(
                        "U",
                        log,
                        TestPrefabs.Raycast("Upper", camera: cameraObject.GetComponent<Camera>())
                    );
                    var upperTask = upper.CallAsync(lower, "u");
                    await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");

                    var names = await RaycastCenterAsync();
                    var report = string.Join(", ", names);
                    Assert.Greater(names.Count, 0, "当たり判定が1つも取れていない");
                    Assert.AreEqual("Upper", names[0], $"上の Session のビューに、入力が届く。実際: {report}");

                    upper.Finish("x");
                    await TestAsync.Result(upperTask, "上の結果");
                    release.TrySetResult("end");
                    await TestAsync.Result(lowerTask, "下の結果");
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
                    await TestAsync.Until(() => log.Contains("L:Enter(Opened)"), "下の表示");
                    var lowerTarget = l.Child("Lower");
                    CollectionAssert.Contains(await RaycastCenterAsync(), "Lower", "呼ぶ前は、下に入力が届く");
                    EventSystem.current.SetSelectedGameObject(lowerTarget);

                    // 上の Session は、Screen を出す前に待つ。下のビューは、まだ見えている
                    var gate = new UniTaskCompletionSource<string>();
                    var upper = new ScriptSession(
                        async (session, _, cancellationToken) =>
                            await gate.Task.AttachExternalCancellation(cancellationToken)
                    );
                    var upperTask = upper.CallAsync(lower, "u");
                    await TestAsync.Until(() => context.Sessions.Count == 2, "上の Session が積まれる");

                    var names = await RaycastCenterAsync();
                    Assert.IsTrue(lowerTarget.activeInHierarchy, "下の物は、見えたまま");
                    Assert.IsFalse(
                        names.Contains("Lower"),
                        $"呼んだ時点から、下に入力は届かない。実際: {string.Join(", ", names)}"
                    );
                    Assert.IsNull(EventSystem.current.currentSelectedGameObject, "下の UI の選択は、外れる");

                    gate.TrySetResult("x");
                    await TestAsync.Result(upperTask, "上の結果");
                    CollectionAssert.Contains(await RaycastCenterAsync(), "Lower", "戻ったら、下に入力が届く");

                    release.TrySetResult("end");
                    await TestAsync.Result(lowerTask, "下の結果");
                }
                finally
                {
                    Object.Destroy(eventSystemObject);
                }
            });

        [UnityTest]
        public IEnumerator Selection_does_not_stay_on_lower_session_kept_active() =>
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
                    await TestAsync.Until(() => log.Contains("L:Enter(Opened)"), "下の表示");
                    var lowerClicks = 0;
                    var lowerTarget = l.Child("Lower");
                    lowerTarget.AddComponent<Button>().onClick.AddListener(() => lowerClicks++);

                    // 下をそのまま動かすポップアップを重ねる。ポップアップのボタンは上、下の Session のボタンは下に置く
                    var popup = new ProbeScreen("P", log, TestPrefabs.Raycast("Popup"))
                    {
                        AloneMode = BelowMode.KeepActive,
                    };
                    var popupTask = popup.CallAsync(lower, "p");
                    await TestAsync.Until(() => log.Contains("P:Enter(Opened)"), "ポップアップの表示");
                    var popupTarget = popup.Child("Popup");
                    popupTarget.AddComponent<Button>();
                    Place(popupTarget, 0.6f, 0.9f);
                    Place(lowerTarget, 0.1f, 0.4f);
                    Canvas.ForceUpdateCanvases();
                    EventSystem.current.SetSelectedGameObject(popupTarget);
                    await UniTask.Yield();
                    await UniTask.Yield();

                    // 下向きの移動を送る。uGUI は、Canvas や当たり判定に関係なく、下にあるボタンへ選択を移す
                    ExecuteEvents.Execute(
                        popupTarget,
                        new AxisEventData(EventSystem.current)
                        {
                            moveDir = MoveDirection.Down,
                            moveVector = Vector2.down,
                        },
                        ExecuteEvents.moveHandler
                    );
                    Assert.AreSame(
                        lowerTarget,
                        EventSystem.current.currentSelectedGameObject,
                        "テストの前提：uGUI の移動で、選択が下の Session のボタンに移る"
                    );

                    await UniTask.Yield();
                    await UniTask.Yield();
                    Assert.AreSame(
                        popupTarget,
                        EventSystem.current.currentSelectedGameObject,
                        "下の Session の物に移った選択は、元に戻る"
                    );

                    // 決定は、選択中の物へ届く
                    ExecuteEvents.Execute(
                        EventSystem.current.currentSelectedGameObject,
                        new BaseEventData(EventSystem.current),
                        ExecuteEvents.submitHandler
                    );
                    Assert.AreEqual(0, lowerClicks, "決定は、下の Session のボタンに届かない");

                    popup.Finish("x");
                    await TestAsync.Result(popupTask, "ポップアップの結果");
                    release.TrySetResult("end");
                    await TestAsync.Result(lowerTask, "下の結果");
                }
                finally
                {
                    Object.Destroy(eventSystemObject);
                }

                static void Place(GameObject target, float bottom, float top)
                {
                    var rect = (RectTransform)target.transform;
                    rect.anchorMin = new Vector2(0.25f, bottom);
                    rect.anchorMax = new Vector2(0.75f, top);
                    rect.sizeDelta = Vector2.zero;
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
                await TestAsync.Until(() => log.Contains("L:Enter(Opened)"), "下の表示");

                // 下のビューに、3D の物への当たり判定と、利用者が切ってある当たり判定を足す
                var root = l.Root;
                var graphic = root.GetComponent<GraphicRaycaster>();
                var cameraObject = new GameObject("ViewCamera", typeof(Camera), typeof(PhysicsRaycaster));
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

                var upper = new ProbeScreen("U", log) { AloneMode = BelowMode.KeepActive };
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");

                Assert.IsFalse(graphic.enabled, "覆われている間、UI の当たり判定は切られる");
                Assert.IsFalse(physics.enabled, "覆われている間、3D の物への当たり判定も切られる");

                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");

                Assert.IsTrue(graphic.enabled, "戻ったら、UI の当たり判定は戻る");
                Assert.IsTrue(physics.enabled, "戻ったら、3D の物への当たり判定も戻る");
                Assert.IsFalse(off.enabled, "利用者が切ってあった当たり判定は、切れたまま");

                release.TrySetResult("end");
                await TestAsync.Result(lowerTask, "下の結果");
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
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)") && !context.IsOperating, "下の表示");
                var root = a.Root;

                // 画面を覆っている間に、ビューを持たない Screen を最初に出して、待つ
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
                await TestAsync.Until(() => log.Contains("N:Enter(Opened)") && !context.IsOperating, "上の表示");

                Assert.AreEqual(true, lowerActiveAtEnter, "ビューを持つ Screen を出さないなら、先に止めることもしない");
                Assert.IsTrue(root.activeSelf, "上が見せる物を出していないので、下は止めない");

                gate.TrySetResult("x");
                await TestAsync.Result(upperTask, "上の結果");
                release.TrySetResult("end");
                await TestAsync.Result(lowerTask, "下の結果");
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
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "下の表示");
                var root = a.Root;

                // Screen を出さない Session が、Screen を2つ、順に単独で呼ぶ。間で待つ
                var first = new ProbeScreen("S1", log);
                var second = new ProbeScreen("S2", log) { AloneMode = BelowMode.Unload };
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
                Assert.IsFalse(root.activeSelf, "1つ目が出たら、下は止まる");

                first.Finish("x");
                await TestAsync.Until(() => first.IsDisposedProbe && !context.IsOperating, "1つ目が閉じる");
                Assert.IsFalse(root.activeSelf, "1つ目と2つ目の間で、下は見えない");

                between.TrySetResult();
                await TestAsync.Until(() => log.Contains("S2:Enter(Opened)"), "2つ目の表示");
                second.Finish("y");
                await TestAsync.Result(flowTask, "流れの結果");

                Assert.IsTrue(a.IsPrefabLoaded, "全部閉じたら、下は戻る");
                Assert.AreEqual(2, log.CountOf("A:PrefabLoaded"), "下を作り直すのは、戻るときの1回だけ");

                release.TrySetResult("end");
                await TestAsync.Result(lowerTask, "下の結果");
            });

        [UnityTest]
        public IEnumerator Lower_stays_active_under_keep_active_screen_called_by_session_without_views() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var release = new UniTaskCompletionSource<string>();
                var lower = OpenLower(a, release);
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "下の表示");
                var root = a.Root;

                // Screen を出さない Session（既定は「止める」）が、下をそのまま重ねる Screen を呼ぶ
                var popup = new ProbeScreen("P", log) { AloneMode = BelowMode.KeepActive };
                var flow = new ScriptSession(
                    async (session, _, cancellationToken) => await popup.CallAsync(session, "p", cancellationToken)
                );
                var flowTask = flow.CallAsync(lower, "f");
                await TestAsync.Until(() => log.Contains("P:Enter(Opened)"), "ポップアップの表示");

                Assert.IsTrue(root.activeSelf, "下をそのまま重ねる Screen が出ても、下は止まらない");

                popup.Finish("x");
                await TestAsync.Result(flowTask, "流れの結果");
                release.TrySetResult("end");
                await TestAsync.Result(lowerTask, "下の結果");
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
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "下の表示");
                var root = a.Root;

                // 上の Session が、演出つきで最初の Screen を出そうとして、読み込みに失敗する。その後、何も出さずに待つ
                var broken = new ProbeScreen("Broken", log);
                broken.LoadException = new InvalidOperationException("load failed");
                var failed = false;
                var gate = new UniTaskCompletionSource<string>();
                var upper = new ScriptSession(
                    async (session, _, cancellationToken) =>
                    {
                        try
                        {
                            await session.NewLayer().ShowAsync(broken, "b", new RecordingTransition(log));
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

                Assert.IsTrue(root.activeSelf, "上が何も出せなかったら、下は止めたままにしない");

                gate.TrySetResult("x");
                await TestAsync.Result(upperTask, "上の結果");
                release.TrySetResult("end");
                await TestAsync.Result(lowerTask, "下の結果");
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
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "下の表示");
                var root = a.Root;

                bool? lowerActiveWhenUpperLoads = null;
                var upper = new ProbeScreen("U", log);
                upper.PrefabLoading = () =>
                {
                    lowerActiveWhenUpperLoads = root.activeSelf;
                    return null;
                };
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");

                Assert.AreEqual(
                    false,
                    lowerActiveWhenUpperLoads,
                    "覆っている間に出すときは、上のビューを読み込む前に、下を止める"
                );

                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");
                release.TrySetResult("end");
                await TestAsync.Result(lowerTask, "下の結果");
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
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "下の表示");

                // 下を止める（既定）Session を重ねる
                var upper = new ProbeScreen("U", log);
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");

                cancellation.Cancel();
                await TestAsync.Settle(lowerTask, "下の終了");
                await TestAsync.Settle(upperTask, "上の終了");

                Assert.AreEqual(0, context.Sessions.Count);
                Assert.AreEqual(
                    false,
                    a.ActiveAtUnload,
                    "すぐ閉じる下のビューは、止めたまま閉じる。閉じる前に、もう一度見せない"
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
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "下の表示");

                // 下を降ろす Session を重ねてから、下ごと閉じる。下は、降ろしてあるまま閉じる
                var upper = new ProbeScreen("U", log) { AloneMode = BelowMode.Unload };
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");
                Assert.AreEqual(1, context.Prefabs().UnloadCountOf(key), "降ろすときに、アセットを1回解放した");

                cancellation.Cancel();
                await TestAsync.Settle(lowerTask, "下の終了");
                await TestAsync.Settle(upperTask, "上の終了");

                Assert.IsTrue(a.IsDisposedProbe);
                Assert.AreEqual(1, context.Prefabs().LoadCountOf(key));
                Assert.AreEqual(
                    1,
                    context.Prefabs().UnloadCountOf(key),
                    "降ろしてある間に閉じても、解放を重ねて頼まない"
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

                var exception = await TestAsync.Settle(screen.CallAsync(context, "a", cancellation.Token), "呼び出し");

                Assert.IsInstanceOf<OperationCanceledException>(exception);
                Assert.AreEqual(0, log.Entries.Count, "何も始まっていない");
                Assert.AreEqual(0, context.Sessions.Count);
            });

        [UnityTest]
        public IEnumerator Exception_in_run_closes_session_and_restores_below() =>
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

                var result = await TestAsync.Result(lower.CallAsync(context, "l"), "下の結果");

                Assert.AreEqual("caught:boom", result, "原因が、呼んだ側に届く");
                Assert.IsTrue(x.IsDisposedProbe, "失敗した Session の Screen は片付く");
                Assert.AreEqual(2, log.CountOf("A:PrefabLoaded"), "降ろした下は復元される");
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
                SessionLayer first = default;
                SessionLayer second = default;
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
                    await TestAsync.Settle(second.ShowAsync(new ProbeScreen("T", log), "t"), "出す"),
                    "操作の途中に、別の Screen は出せない"
                );
                Assert.IsInstanceOf<ScreenOperationException>(
                    await TestAsync.Settle(new ProbeScreen("V", log).CallAsync(session, "v"), "呼ぶ"),
                    "操作の途中に、Session は呼べない"
                );

                gate.TrySetResult();
                await TestAsync.Until(() => !context.IsOperating, "操作の終わり");
                Assert.AreSame(slow, first.Current, "先の操作は、最後まで進む");
                Assert.IsNull(second.Current);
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
                SessionLayer other = default;
                var screen = new ProbeScreen("H", log);
                // 入場のフックの中から、別の Screen を出そうとする
                screen.OnEnter = () => other.ShowAsync(new ProbeScreen("I", log), "i");
                Exception caught = null;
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
                Assert.IsInstanceOf<ScreenOperationException>(caught, "フックの中からの操作は、例外になる");
                Assert.IsTrue(screen.IsDisposedProbe, "出すのに失敗した Screen は片付く");
                Assert.IsFalse(context.IsOperating);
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
                await TestAsync.Until(() => log.Contains("Transition:In"), "覆いが外れる");

                // 覆ってから読み込み、全部のビューが揃ってから入場が届き、最後に覆いが外れる
                log.AssertOrder(
                    "Transition:Out",
                    "A:PrefabLoaded",
                    "B:PrefabLoaded",
                    "C:PrefabLoaded",
                    "A:Enter(Opened)",
                    "B:Enter(Opened)",
                    "C:Enter(Opened)",
                    "Transition:In"
                );
                Assert.AreEqual(1, log.CountOf("Transition:In"), "途中では外れない");
                Assert.Less(
                    log.LastIndexOf("C:PrefabLoaded"),
                    log.IndexOf("A:Enter(Opened)"),
                    "最初の入場は、最後のビューが読み込まれた後に届く"
                );

                release.TrySetResult("end");
                await TestAsync.Result(task, "結果");

                // 閉じるときは、退場してから覆い、覆っている間に破棄する
                log.AssertOrder(
                    "C:Exit(Closed)",
                    "B:Exit(Closed)",
                    "A:Exit(Closed)",
                    "Transition:Out",
                    "C:PrefabUnload",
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
                await TestAsync.Until(() => !transition.IsCovering, "A の覆いが外れる");
                a.Finish("1");
                await TestAsync.Until(() => log.Contains("B:Enter(Opened)"), "B の表示");

                // A が閉じてから B が出るまで、覆いは外れない
                var closed = log.LastIndexOf("A:Dispose");
                var opened = log.IndexOf("B:Enter(Opened)");
                for (var i = closed; i < opened; i++)
                {
                    Assert.AreNotEqual("Transition:In", log.Entries[i], "間で覆いが外れた");
                }

                await TestAsync.Until(() => !transition.IsCovering, "B の覆いが外れる");
                b.Finish("2");

                Assert.AreEqual("12", await TestAsync.Result(task, "結果"));
                Assert.IsFalse(transition.IsCovering, "全部閉じたら、覆いは外れる");
            });

        [UnityTest]
        public IEnumerator Root_session_runs_with_its_own_context() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var prefabs = new TestPrefabProvider();
                var options = new SessionOptions
                {
                    Transition = new RecordingTransition(log),
                    PrefabProvider = prefabs,
                    SceneLoader = new TestSceneLoader(),
                };
                var a = new ProbeScreen("A", log);
                SessionContext first = null;
                SessionContext second = null;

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
                                Assert.IsNotNull(s.Context.Transition);
                                Assert.AreSame(prefabs, s.Context.PrefabProvider);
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
                Assert.AreEqual(0, first.Sessions.Count, "ルートが閉じると、何も積まれていない");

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

        [UnityTest]
        public IEnumerator Root_screen_runs_alone() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var options = new SessionOptions
                {
                    PrefabProvider = new TestPrefabProvider(),
                    SceneLoader = new TestSceneLoader(),
                };
                var screen = new ProbeScreen("S", log);

                var task = SessionRoot.RunAsync(screen, "a", options);
                await TestAsync.Until(() => log.Contains("S:Enter(Opened)"), "表示");
                screen.Finish("done");

                Assert.AreEqual("done", await TestAsync.Result(task, "結果"));
            });

        [UnityTest]
        public IEnumerator Root_cannot_be_run_on_context_with_sessions() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var task = a.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "表示");

                // 積まれている Session の上に、外から割り込めない
                var intruder = new ScriptSession((_, _, _) => UniTask.FromResult("end"));
                var caught = await TestAsync.Settle(intruder.CallAsync(context, "b"), "割り込み");

                Assert.IsInstanceOf<ScreenOperationException>(caught);
                Assert.AreEqual(1, context.Sessions.Count);
                Assert.IsFalse(log.Contains("A:Exit(Paused)"), "下には、何も届いていない");

                a.Finish("x");
                await TestAsync.Result(task, "結果");
            });

        private sealed class QuietSession : Session<string>
        {
            public string Args { get; private set; }

            protected override UniTask RunAsync(string args, CancellationToken cancellationToken)
            {
                Args = args;
                return UniTask.CompletedTask;
            }
        }

        private sealed class QuietScreen : Screen<string>
        {
            public string Args { get; private set; }

            protected override UniTask InitializeAsync(string args, CancellationToken cancellationToken)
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
                    PrefabProvider = new TestPrefabProvider(),
                    SceneLoader = new TestSceneLoader(),
                };

                // 結果を持たない Session と Screen も、ルートとして呼べる。設定を省くこともできる
                var session = new QuietSession();
                await TestAsync.Done(SessionRoot.RunAsync(session, "s", options), "Session");
                Assert.AreEqual("s", session.Args);

                var screen = new QuietScreen();
                await TestAsync.Done(SessionRoot.RunAsync(screen, "c"), "Screen");
                Assert.AreEqual("c", screen.Args);

                // 無い物を渡したときの例外は、呼んだ時点では投げず、待ったときに届く
                var noSession = SessionRoot.RunAsync((QuietSession)null, "x");
                Assert.IsInstanceOf<ArgumentNullException>(await TestAsync.Settle(noSession, "無い Session"));
                var noScreen = SessionRoot.RunAsync((QuietScreen)null, "x");
                Assert.IsInstanceOf<ArgumentNullException>(await TestAsync.Settle(noScreen, "無い Screen"));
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
            Assert.AreEqual(4, entries, "Session と Screen、結果のある・無しの、4つの入口が公開されている");

            foreach (var name in new[] { "Transition", "PrefabProvider", "SceneLoader", "AlwaysUnloadBelow" })
            {
                var property = typeof(SessionOptions).GetProperty(name);
                Assert.IsNotNull(property, name);
                Assert.IsTrue(
                    property.SetMethod != null && property.SetMethod.IsPublic,
                    $"{name} は、外から設定できる"
                );
            }
        }

        [Test]
        public void Context_is_not_a_caller_and_cannot_be_created_from_outside()
        {
            Assert.IsFalse(
                typeof(ISessionCaller).IsAssignableFrom(typeof(SessionContext)),
                "コンテキストは、Session を呼ぶ側になれない"
            );
            Assert.AreEqual(0, typeof(SessionContext).GetConstructors().Length, "コンテキストは、外から作れない");
            foreach (var method in typeof(SessionContext).GetMethods())
            {
                Assert.IsFalse(
                    method.IsStatic && method.ReturnType == typeof(SessionContext),
                    $"コンテキストを作る公開のメソッドは無い: {method.Name}"
                );
            }
            Assert.IsFalse(
                TestContext.Create().Sessions is IList<SessionBase> { IsReadOnly: false },
                "積まれている Session の一覧は、書き込める型に戻せない"
            );
            foreach (var property in typeof(SessionContext).GetProperties())
            {
                var setter = property.SetMethod;
                Assert.IsTrue(setter == null || !setter.IsPublic, $"設定は、外から書き換えられない: {property.Name}");
            }
        }
    }
}
