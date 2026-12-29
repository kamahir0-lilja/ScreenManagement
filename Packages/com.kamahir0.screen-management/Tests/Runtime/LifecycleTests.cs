using System;
using System.Collections;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Lilja.ScreenManagement.Tests
{
    /// <summary>
    /// テストクラスの共通基底。テストごとの後始末を行う。
    /// </summary>
    public abstract class ScreenManagementTestBase
    {
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            // 観測されなかった例外の報告が、後続のテストに紛れ込まないよう、ここで吐き出させる
            GC.Collect();
            GC.WaitForPendingFinalizers();
            yield return null;

            LogAssert.ignoreFailingMessages = false;
            TestViewHandle.DestroyLeftovers();
        }
    }

    /// <summary>
    /// 正常系のライフサイクルの順番を固定するテスト。
    /// </summary>
    public sealed class LifecycleTests : ScreenManagementTestBase
    {
        /// <summary>
        /// 画面を呼んで結果を受け取るまでの、呼び出し元と呼び出し先のライフサイクルの順番。
        /// </summary>
        [UnityTest]
        public IEnumerator Call_and_complete_run_lifecycle_in_order() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = GameScreenContext.CreateRoot(ITransition.None);
                var a = new TestScreen("A", log);
                var b = new TestScreen("B", log);

                var aTask = a.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("A.Enter(OnOpen)"), "A の入場");

                var bTask = b.CallAsync(context, "b");
                await TestAsync.Until(() => log.Contains("B.Enter(OnOpen)"), "B の入場");

                b.Finish("result");
                var result = await TestAsync.Result(bTask, "B の結果");

                Assert.AreEqual("result", result);
                Assert.AreEqual("b", b.Probe.Args);
                CollectionAssert.AreEqual(
                    new[]
                    {
                        "A.Initialize",
                        "A.ViewLoaded",
                        "A.Enter(OnOpen)",
                        "A.Exit(OnPause)",
                        "B.Initialize",
                        "B.ViewLoaded",
                        "B.Enter(OnOpen)",
                        "B.Exit(OnClose)",
                        "B.ViewUnload",
                        "B.Dispose",
                        "A.Enter(OnResume)",
                    },
                    log.Entries,
                    log.ToString()
                );
                Assert.AreEqual(1, context.ActiveScreens.Count);

                a.Finish("done");
                await TestAsync.Result(aTask, "A の結果");
                Assert.AreEqual(0, context.ActiveScreens.Count);
            });

        /// <summary>
        /// 下のビューを捨てる画面（Scene 画面相当）を開くと下のビューがアンロードされ、閉じると復元される。
        /// </summary>
        [UnityTest]
        public IEnumerator Screen_that_unloads_ancestors_unloads_and_restores_lower_view() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = GameScreenContext.CreateRoot(ITransition.None);
                var a = new TestScreen("A", log);
                var b = new TestScreen("B", log, unloadsAncestors: true);

                var aTask = a.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("A.Enter(OnOpen)"), "A の入場");

                var bTask = b.CallAsync(context, "b");
                await TestAsync.Until(() => log.Contains("B.Enter(OnOpen)"), "B の入場");

                Assert.IsFalse(a.Handle.IsLoaded, "B を開いている間、A のビューはアンロードされる");
                Assert.IsTrue(a.View == null, "アンロード中は [View] の参照が消える");

                b.Finish("result");
                await TestAsync.Result(bTask, "B の結果");

                Assert.IsTrue(a.Handle.IsLoaded, "B を閉じたら A のビューが復元される");
                Assert.IsTrue(a.View != null, "復元後は [View] の参照が入り直す");
                CollectionAssert.AreEqual(
                    new[]
                    {
                        "A.Initialize",
                        "A.ViewLoaded",
                        "A.Enter(OnOpen)",
                        "A.Exit(OnPause)",
                        "B.Initialize",
                        "A.ViewUnload",
                        "B.ViewLoaded",
                        "B.Enter(OnOpen)",
                        "B.Exit(OnClose)",
                        "B.ViewUnload",
                        "B.Dispose",
                        "A.ViewLoaded",
                        "A.Enter(OnResume)",
                    },
                    log.Entries,
                    log.ToString()
                );

                a.Finish("done");
                await TestAsync.Result(aTask, "A の結果");
            });

        /// <summary>
        /// グループの中で画面を切り替え、戻り、グループを終了するまでの順番。
        /// </summary>
        [UnityTest]
        public IEnumerator Group_switch_back_and_complete_run_lifecycle_in_order() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = GameScreenContext.CreateRoot(ITransition.None);
                var group = new TestGroup(log, "S1", "S2");

                var handle = group.Group.CallAsync<string>(context, "S1", "a");
                await TestAsync.Done(handle.WaitForInitialScreenEnterAsync(), "最初の画面の入場");
                Assert.IsFalse(group.Group.CanGoBack);

                await TestAsync.Done(group.Group.SwitchAsync("S2", "b"), "S2 への切り替え");
                Assert.IsTrue(group.Group.CanGoBack);

                await TestAsync.Done(group.Group.SwitchBackAsync(), "S1 へ戻る");
                Assert.IsFalse(group.Group.CanGoBack);
                Assert.AreEqual("a", group.Latest("S1").Probe.Args, "戻るときは前回の引数で作り直す");

                group.Group.Complete();
                await TestAsync.Done(handle.WaitForGroupLifetimeAsync(), "グループの終了");

                CollectionAssert.AreEqual(
                    new[]
                    {
                        "S1.Initialize",
                        "S1.ViewLoaded",
                        "S1.Enter(OnOpen)",
                        "S1.Exit(OnClose)",
                        "S1.ViewUnload",
                        "S1.Dispose",
                        "S2.Initialize",
                        "S2.ViewLoaded",
                        "S2.Enter(OnOpen)",
                        "S2.Exit(OnClose)",
                        "S2.ViewUnload",
                        "S2.Dispose",
                        "S1.Initialize",
                        "S1.ViewLoaded",
                        "S1.Enter(OnOpen)",
                        "S1.Exit(OnClose)",
                        "S1.ViewUnload",
                        "S1.Dispose",
                    },
                    log.Entries,
                    log.ToString()
                );
                Assert.AreEqual(0, context.ActiveScreens.Count);
            });

        /// <summary>
        /// フローの中から画面を呼び、結果をフローの結果として返す。
        /// </summary>
        [UnityTest]
        public IEnumerator Flow_calls_screen_and_returns_its_result() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = GameScreenContext.CreateRoot(ITransition.None);
                var a = new TestScreen("A", log);
                var b = new TestScreen("B", log);

                var aTask = a.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("A.Enter(OnOpen)"), "A の入場");

                var flow = GameFlow.Create<string, string>(
                    async (flowContext, args, cancellationToken) =>
                        await b.CallAsync(flowContext, args, cancellationToken)
                );
                var flowTask = flow.CallAsync(context, "f");
                await TestAsync.Until(() => log.Contains("B.Enter(OnOpen)"), "B の入場");
                Assert.AreEqual(3, context.ActiveScreens.Count, "A・フロー・B の3つが載る");

                b.Finish("result");
                var result = await TestAsync.Result(flowTask, "フローの結果");

                Assert.AreEqual("result", result);
                Assert.AreEqual(1, context.ActiveScreens.Count);
                Assert.AreEqual(1, log.CountOf("A.Exit(OnPause)"));
                Assert.AreEqual(1, log.CountOf("A.Enter(OnResume)"));

                a.Finish("done");
                await TestAsync.Result(aTask, "A の結果");
            });
    }
}
