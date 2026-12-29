using System;
using System.Collections;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Lilja.ScreenManagement.Tests
{
    /// <summary>
    /// 下の画面が閉じられて、上に載っている画面やフローがまとめて閉じられる場面のテスト。
    /// </summary>
    public sealed class SubtreeCloseTests : ScreenManagementTestBase
    {
        /// <summary>
        /// フローとその子画面が上に載ったまま下の画面を閉じても、スタックが壊れない。
        /// 閉じられる途中の画面に再開は通知しない。
        /// </summary>
        [UnityTest]
        public IEnumerator Closing_screen_below_a_running_flow_keeps_stack_consistent() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = GameScreenContext.CreateRoot(ITransition.None);
                var a = new TestScreen("A", log);
                var child = new TestScreen("D", log);

                var aTask = a.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("A.Enter(OnOpen)"), "A の入場");

                var flow = GameFlow.Create<string, string>(
                    async (flowContext, args, cancellationToken) =>
                        await child.CallAsync(flowContext, args, cancellationToken)
                );
                var flowTask = flow.CallAsync(context, "f");
                await TestAsync.Until(() => log.Contains("D.Enter(OnOpen)"), "D の入場");
                Assert.AreEqual(3, context.ActiveScreens.Count);

                // フローと子画面が上に載ったまま A を完了させる
                a.Finish("done");
                var aException = await TestAsync.Settle(aTask, "A の結果");
                var flowException = await TestAsync.Settle(flowTask, "フローの結果");

                Assert.IsNull(aException, log.ToString());
                Assert.IsInstanceOf<OperationCanceledException>(flowException);
                Assert.AreEqual(0, context.ActiveScreens.Count, log.ToString());
                Assert.IsTrue(a.Probe.IsDisposed);
                Assert.IsTrue(child.Probe.IsDisposed);
                Assert.AreEqual(1, child.Probe.ViewUnloadCount);
                Assert.IsFalse(
                    log.Contains("A.Enter(OnResume)"),
                    "閉じられる途中の画面が再開された"
                );
            });

        /// <summary>
        /// ビューを持たないフローには、上の画面の都合によるビューの再ロードを通知しない。
        /// </summary>
        [UnityTest]
        public IEnumerator Flow_is_not_notified_of_view_reload_by_screen_that_unloads_ancestors() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = GameScreenContext.CreateRoot(ITransition.None);
                var b = new TestScreen("B", log, unloadsAncestors: true);
                var flow = new CountingFlow(
                    async (flowContext, args, cancellationToken) =>
                        await b.CallAsync(flowContext, args, cancellationToken)
                );

                var flowTask = flow.CallAsync(context, "f");
                await TestAsync.Until(() => log.Contains("B.Enter(OnOpen)"), "B の入場");

                b.Finish("result");
                var result = await TestAsync.Result(flowTask, "フローの結果");

                Assert.AreEqual("result", result);
                Assert.AreEqual(1, flow.ViewLoadedCount, "フローにビューの再ロードが通知された");
                Assert.LessOrEqual(flow.ViewUnloadCount, 1);
                Assert.AreEqual(0, context.ActiveScreens.Count);
            });
    }
}
