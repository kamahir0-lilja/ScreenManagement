using System;
using System.Collections;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Lilja.ScreenManagement.Tests
{
    /// <summary>
    /// 開く途中・閉じる途中で失敗したときに、呼び出し元の画面へ戻れることを確かめるテスト。
    /// </summary>
    public sealed class FailureRecoveryTests : ScreenManagementTestBase
    {
        /// <summary>
        /// ビューのロードに失敗した画面には OnViewUnload を通知しない。
        /// 通知すると、ビューを触る普通の実装が NullReferenceException になり、本来の原因を隠してしまう。
        /// </summary>
        [UnityTest]
        public IEnumerator View_load_failure_keeps_original_exception_and_skips_OnViewUnload() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = GameScreenContext.CreateRoot(ITransition.None);
                var a = new TestScreen("A", log);
                var b = new TestScreen("B", log);
                b.Handle.LoadException = new InvalidOperationException("load failed");

                var aTask = a.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("A.Enter(OnOpen)"), "A の入場");

                var exception = await TestAsync.Settle(b.CallAsync(context, "b"), "B の呼び出し");

                Assert.IsInstanceOf<InvalidOperationException>(exception, log.ToString());
                Assert.AreEqual("load failed", exception.Message);
                Assert.AreEqual(0, b.Probe.ViewLoadedCount);
                Assert.AreEqual(0, b.Probe.ViewUnloadCount, "ロードされていないビューのアンロードが通知された");
                Assert.IsTrue(b.Probe.IsDisposed, "失敗した画面は破棄される");
                Assert.AreEqual(1, context.ActiveScreens.Count);
                Assert.AreEqual("A.Enter(OnResume)", log.Entries[^1], "呼び出し元が再開される");

                a.Finish("done");
                await TestAsync.Result(aTask, "A の結果");
            });

        /// <summary>
        /// 下のビューを捨てる画面のロードに失敗したら、捨てた下のビューを復元してから呼び出し元を再開する。
        /// </summary>
        [UnityTest]
        public IEnumerator Load_failure_of_screen_that_unloads_ancestors_restores_lower_view() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = GameScreenContext.CreateRoot(ITransition.None);
                var a = new TestScreen("A", log);
                var b = new TestScreen("B", log, unloadsAncestors: true);
                b.Handle.LoadException = new InvalidOperationException("load failed");

                var aTask = a.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("A.Enter(OnOpen)"), "A の入場");

                var exception = await TestAsync.Settle(b.CallAsync(context, "b"), "B の呼び出し");

                Assert.IsInstanceOf<InvalidOperationException>(exception, log.ToString());
                Assert.IsTrue(a.Handle.IsLoaded, "A のビューが復元されていない");
                Assert.IsTrue(a.View != null, "A の [View] が入り直していない");
                Assert.AreEqual(2, a.Probe.ViewLoadedCount);
                Assert.AreEqual(1, a.Probe.ViewUnloadCount);
                Assert.AreEqual("A.Enter(OnResume)", log.Entries[^1], "呼び出し元が再開される");

                a.Finish("done");
                await TestAsync.Result(aTask, "A の結果");
            });

        /// <summary>
        /// 下のビューを捨てる画面の入場処理（EnterAsync）が失敗したときも、下のビューを復元する。
        /// </summary>
        [UnityTest]
        public IEnumerator Enter_failure_of_screen_that_unloads_ancestors_restores_lower_view() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = GameScreenContext.CreateRoot(ITransition.None);
                var a = new TestScreen("A", log);
                var b = new TestScreen("B", log, unloadsAncestors: true);
                b.Probe.EnterException = new InvalidOperationException("enter failed");

                var aTask = a.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("A.Enter(OnOpen)"), "A の入場");

                var exception = await TestAsync.Settle(b.CallAsync(context, "b"), "B の呼び出し");

                Assert.IsInstanceOf<InvalidOperationException>(exception, log.ToString());
                Assert.AreEqual("enter failed", exception.Message);
                Assert.AreEqual(1, b.Probe.ViewLoadedCount);
                Assert.AreEqual(1, b.Probe.ViewUnloadCount, "ロード済みのビューはアンロードを通知する");
                Assert.IsTrue(a.Handle.IsLoaded, "A のビューが復元されていない");
                Assert.AreEqual("A.Enter(OnResume)", log.Entries[^1], "呼び出し元が再開される");
                Assert.AreEqual(1, context.ActiveScreens.Count);

                a.Finish("done");
                await TestAsync.Result(aTask, "A の結果");
            });

        /// <summary>
        /// 閉じる途中の退場処理（ExitAsync）が例外を投げても、閉じる処理は最後まで行う。
        /// 下のビューを復元し、呼び出し元を再開し、結果を返す。例外はログに出す。
        /// </summary>
        [UnityTest]
        public IEnumerator Exception_in_ExitAsync_on_close_still_restores_and_resumes_caller() =>
            UniTask.ToCoroutine(async () =>
            {
                LogAssert.ignoreFailingMessages = true;

                var log = new EventLog();
                var context = GameScreenContext.CreateRoot(ITransition.None);
                var a = new TestScreen("A", log);
                var b = new TestScreen("B", log, unloadsAncestors: true);
                b.Probe.ExitException = new InvalidOperationException("exit failed");

                var aTask = a.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("A.Enter(OnOpen)"), "A の入場");

                var bTask = b.CallAsync(context, "b");
                await TestAsync.Until(() => log.Contains("B.Enter(OnOpen)"), "B の入場");

                b.Finish("result");
                var result = await TestAsync.Result(bTask, "B の結果");

                Assert.AreEqual("result", result, "確定済みの結果は、退場処理の失敗で失われない");
                Assert.IsTrue(b.Probe.IsDisposed);
                Assert.IsTrue(a.Handle.IsLoaded, "A のビューが復元されていない");
                Assert.AreEqual("A.Enter(OnResume)", log.Entries[^1], "呼び出し元が再開される");
                Assert.AreEqual(1, context.ActiveScreens.Count);

                a.Finish("done");
                await TestAsync.Result(aTask, "A の結果");
            });

        /// <summary>
        /// 下の画面のビューが一時的にアンロードされた状態でまとめて閉じても、
        /// OnViewLoaded と OnViewUnload は必ず対になる。
        /// </summary>
        [UnityTest]
        public IEnumerator Temporarily_unloaded_screen_gets_OnViewUnload_only_once() =>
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
                Assert.IsFalse(a.Handle.IsLoaded);

                // B が上に載ったまま A を完了させる（A と B がまとめて閉じられる）
                a.Finish("done");
                var aException = await TestAsync.Settle(aTask, "A の結果");
                var bException = await TestAsync.Settle(bTask, "B の結果");

                Assert.IsNull(aException, log.ToString());
                Assert.IsInstanceOf<OperationCanceledException>(bException, "上に載っていた画面はキャンセルで終わる");
                Assert.AreEqual(1, a.Probe.ViewLoadedCount);
                Assert.AreEqual(1, a.Probe.ViewUnloadCount, "アンロード済みのビューに、もう一度アンロードが通知された");
                Assert.AreEqual(1, b.Probe.ViewUnloadCount);
                Assert.IsTrue(a.Probe.IsDisposed);
                Assert.IsTrue(b.Probe.IsDisposed);
                Assert.AreEqual(0, context.ActiveScreens.Count);
            });
    }
}
