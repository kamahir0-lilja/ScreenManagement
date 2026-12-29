using System;
using System.Collections;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Lilja.ScreenManagement.Tests
{
    /// <summary>
    /// 画面グループの開始・切り替え・終了が、失敗したときや上に画面が載っているときにも
    /// スタックを壊さないことを確かめるテスト。
    /// </summary>
    public sealed class GroupTests : ScreenManagementTestBase
    {
        /// <summary>
        /// グループの await は、グループの画面を閉じて呼び出し元を再開した後に返る。
        /// </summary>
        [UnityTest]
        public IEnumerator Await_on_group_returns_after_cleanup() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = GameScreenContext.CreateRoot(ITransition.None);
                var a = new TestScreen("A", log);
                var group = new TestGroup(log, "S1");

                var aTask = a.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("A.Enter(OnOpen)"), "A の入場");

                var handle = group.Group.CallAsync<string>(context, "S1", "x");
                await TestAsync.Done(handle.WaitForInitialScreenEnterAsync(), "最初の画面の入場");

                var screenCountWhenAwaitReturned = -1;
                var callerResumedWhenAwaitReturned = false;

                async UniTask AwaitGroup()
                {
                    await handle;
                    screenCountWhenAwaitReturned = context.ActiveScreens.Count;
                    callerResumedWhenAwaitReturned = log.Contains("A.Enter(OnResume)");
                }

                var awaiting = AwaitGroup();
                group.Group.Complete();
                await TestAsync.Done(awaiting, "グループの await");

                Assert.AreEqual(
                    1,
                    screenCountWhenAwaitReturned,
                    "await が返った時点で、グループの画面がまだスタックに残っている"
                );
                Assert.IsTrue(
                    callerResumedWhenAwaitReturned,
                    "await が返った時点で、呼び出し元がまだ再開されていない"
                );

                a.Finish("done");
                await TestAsync.Result(aTask, "A の結果");
            });

        /// <summary>
        /// 切り替え先の画面を開けなかったら、グループは失敗として終了し、呼び出し元へ例外が返る。
        /// 画面を持たないまま生き続けることはない。
        /// </summary>
        [UnityTest]
        public IEnumerator Failed_switch_ends_group_and_resumes_caller() =>
            UniTask.ToCoroutine(async () =>
            {
                LogAssert.ignoreFailingMessages = true;

                var log = new EventLog();
                var context = GameScreenContext.CreateRoot(ITransition.None);
                var a = new TestScreen("A", log);
                var group = new TestGroup(log, "S1", "S2");
                group.Setup(
                    "S2",
                    screen =>
                        screen.Probe.Handle.LoadException = new InvalidOperationException(
                            "load failed"
                        )
                );

                var aTask = a.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("A.Enter(OnOpen)"), "A の入場");

                var handle = group.Group.CallAsync<string>(context, "S1", "x");
                await TestAsync.Done(handle.WaitForInitialScreenEnterAsync(), "最初の画面の入場");

                var switchException = await TestAsync.Settle(
                    group.Group.SwitchAsync("S2", "y"),
                    "S2 への切り替え"
                );
                Assert.IsInstanceOf<InvalidOperationException>(switchException, log.ToString());
                Assert.AreEqual("load failed", switchException.Message);

                var groupException = await TestAsync.Settle(
                    handle.WaitForGroupLifetimeAsync(),
                    "グループの終了"
                );
                Assert.IsInstanceOf<InvalidOperationException>(groupException);
                Assert.AreEqual("load failed", groupException.Message);
                Assert.AreEqual(1, context.ActiveScreens.Count);
                Assert.AreEqual("A.Enter(OnResume)", log.Entries[^1], "呼び出し元が再開される");

                // 終了したグループでは、もう切り替えられない
                var afterEnd = await TestAsync.Settle(
                    group.Group.SwitchAsync("S1", "z"),
                    "終了後の切り替え"
                );
                Assert.IsInstanceOf<InvalidOperationException>(afterEnd);
                Assert.AreEqual(1, context.ActiveScreens.Count);

                a.Finish("done");
                await TestAsync.Result(aTask, "A の結果");
            });

        /// <summary>
        /// 切り替えで旧画面の退場処理（ExitAsync）が例外を投げたときも、グループは失敗として終了し、
        /// 呼び出し元が再開される。
        /// </summary>
        [UnityTest]
        public IEnumerator Exception_in_ExitAsync_during_switch_ends_group_and_resumes_caller() =>
            UniTask.ToCoroutine(async () =>
            {
                LogAssert.ignoreFailingMessages = true;

                var log = new EventLog();
                var context = GameScreenContext.CreateRoot(ITransition.None);
                var a = new TestScreen("A", log);
                var group = new TestGroup(log, "S1", "S2");
                group.Setup(
                    "S1",
                    screen =>
                        screen.Probe.ExitException = new InvalidOperationException("exit failed")
                );

                var aTask = a.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("A.Enter(OnOpen)"), "A の入場");

                var handle = group.Group.CallAsync<string>(context, "S1", "x");
                await TestAsync.Done(handle.WaitForInitialScreenEnterAsync(), "最初の画面の入場");

                var switchException = await TestAsync.Settle(
                    group.Group.SwitchAsync("S2", "y"),
                    "S2 への切り替え"
                );
                Assert.IsInstanceOf<InvalidOperationException>(switchException, log.ToString());
                Assert.AreEqual("exit failed", switchException.Message);

                var groupException = await TestAsync.Settle(
                    handle.WaitForGroupLifetimeAsync(),
                    "グループの終了"
                );
                Assert.IsInstanceOf<InvalidOperationException>(groupException);
                Assert.AreEqual("exit failed", groupException.Message);
                Assert.IsTrue(group.Latest("S1").Probe.IsDisposed, "旧画面が破棄されていない");
                Assert.IsNull(group.Latest("S2"), "切り替え先の画面が作られた");
                Assert.AreEqual(1, context.ActiveScreens.Count);
                Assert.AreEqual("A.Enter(OnResume)", log.Entries[^1], "呼び出し元が再開される");

                a.Finish("done");
                await TestAsync.Result(aTask, "A の結果");
            });

        /// <summary>
        /// 外側のグループを切り替えると、そのグループの画面の上に載っている画面もまとめて閉じる。
        /// </summary>
        [UnityTest]
        public IEnumerator Switch_closes_screens_stacked_above_the_group_screen() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = GameScreenContext.CreateRoot(ITransition.None);
                var group = new TestGroup(log, "S1", "S2");
                var dialog = new TestScreen("D", log);

                var handle = group.Group.CallAsync<string>(context, "S1", "x");
                await TestAsync.Done(handle.WaitForInitialScreenEnterAsync(), "最初の画面の入場");

                // S1 の上にダイアログ相当の画面を重ねる
                var dialogTask = dialog.CallAsync(context, "d");
                await TestAsync.Until(() => log.Contains("D.Enter(OnOpen)"), "D の入場");

                await TestAsync.Done(group.Group.SwitchAsync("S2", "y"), "S2 への切り替え");

                Assert.AreEqual(1, context.ActiveScreens.Count, log.ToString());
                Assert.AreSame(group.Latest("S2"), context.ActiveScreens[0]);
                Assert.IsTrue(group.Latest("S1").Probe.IsDisposed, "切り替え前の画面が残っている");
                Assert.IsTrue(dialog.Probe.IsDisposed, "上に載っていた画面が残っている");
                Assert.AreEqual(1, group.Latest("S1").Probe.ViewUnloadCount);

                var dialogException = await TestAsync.Settle(dialogTask, "D の結果");
                Assert.IsInstanceOf<OperationCanceledException>(dialogException);

                group.Group.Complete();
                await TestAsync.Done(handle.WaitForGroupLifetimeAsync(), "グループの終了");
                Assert.AreEqual(0, context.ActiveScreens.Count);
            });

        /// <summary>
        /// 外側のグループを切り替えると、上に載っている内側のグループはキャンセルで終了する。
        /// </summary>
        [UnityTest]
        public IEnumerator Switch_cancels_nested_group_stacked_above() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = GameScreenContext.CreateRoot(ITransition.None);
                var outer = new TestGroup(log, "S1", "S2");
                var inner = new TestGroup(log, "T1");

                var outerHandle = outer.Group.CallAsync<string>(context, "S1", "x");
                await TestAsync.Done(outerHandle.WaitForInitialScreenEnterAsync(), "外側の入場");

                var innerHandle = inner.Group.CallAsync<string>(context, "T1", "t");
                await TestAsync.Done(innerHandle.WaitForInitialScreenEnterAsync(), "内側の入場");
                Assert.AreEqual(2, context.ActiveScreens.Count);

                await TestAsync.Done(outer.Group.SwitchAsync("S2", "y"), "S2 への切り替え");

                Assert.AreEqual(1, context.ActiveScreens.Count, log.ToString());
                Assert.AreSame(outer.Latest("S2"), context.ActiveScreens[0]);
                Assert.IsTrue(inner.Latest("T1").Probe.IsDisposed);

                var innerException = await TestAsync.Settle(
                    innerHandle.WaitForGroupLifetimeAsync(),
                    "内側のグループの終了"
                );
                Assert.IsInstanceOf<OperationCanceledException>(innerException);
                Assert.IsFalse(
                    log.Contains("S1.Enter(OnResume)"),
                    "閉じられる途中の画面が再開された"
                );

                outer.Group.Complete();
                await TestAsync.Done(outerHandle.WaitForGroupLifetimeAsync(), "外側の終了");
                Assert.AreEqual(0, context.ActiveScreens.Count);
            });

        /// <summary>
        /// 登録されていないキーへの切り替えは、履歴と現在の画面を書き換えずに失敗する。
        /// </summary>
        [UnityTest]
        public IEnumerator Switch_to_unregistered_key_keeps_history() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = GameScreenContext.CreateRoot(ITransition.None);
                var group = new TestGroup(log, "S1", "S2");

                var handle = group.Group.CallAsync<string>(context, "S1", "a");
                await TestAsync.Done(handle.WaitForInitialScreenEnterAsync(), "最初の画面の入場");

                var exception = await TestAsync.Settle(
                    group.Group.SwitchAsync("Unregistered", "x"),
                    "未登録キーへの切り替え"
                );
                Assert.IsInstanceOf<InvalidOperationException>(exception);
                Assert.AreEqual(0, group.Group.HistoryCount, "失敗した切り替えが履歴に積まれた");
                Assert.AreEqual(1, context.ActiveScreens.Count);
                Assert.IsFalse(group.Latest("S1").Probe.IsDisposed, "現在の画面はそのまま残る");

                await TestAsync.Done(group.Group.SwitchAsync("S2", "b"), "S2 への切り替え");
                Assert.AreEqual(1, group.Group.HistoryCount);

                await TestAsync.Done(group.Group.SwitchBackAsync(), "S1 へ戻る");
                Assert.AreEqual("S1", group.Created[^1].Probe.Name, "戻り先が S1 になっていない");
                Assert.AreEqual("a", group.Created[^1].Probe.Args);

                group.Group.Complete();
                await TestAsync.Done(handle.WaitForGroupLifetimeAsync(), "グループの終了");
            });

        /// <summary>
        /// 引数の型が合わない切り替えは、現在の画面を閉じる前に失敗する。履歴も書き換えない。
        /// </summary>
        [UnityTest]
        public IEnumerator Switch_with_wrong_args_type_keeps_current_screen_and_history() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = GameScreenContext.CreateRoot(ITransition.None);
                var group = new TestGroup(log, "S1", "S2");

                var handle = group.Group.CallAsync<string>(context, "S1", "a");
                await TestAsync.Done(handle.WaitForInitialScreenEnterAsync(), "最初の画面の入場");

                // S2 は string を受け取る画面。int を渡して切り替えようとする
                var exception = await TestAsync.Settle(
                    group.Group.SwitchAsync("S2", 123),
                    "引数の型が合わない切り替え"
                );
                Assert.IsInstanceOf<InvalidOperationException>(exception, log.ToString());
                Assert.AreEqual(0, group.Group.HistoryCount, "失敗した切り替えが履歴に積まれた");
                Assert.AreEqual(1, context.ActiveScreens.Count);
                Assert.IsFalse(group.Latest("S1").Probe.IsDisposed, "現在の画面が閉じられた");

                await TestAsync.Done(group.Group.SwitchAsync("S2", "b"), "S2 への切り替え");
                await TestAsync.Done(group.Group.SwitchBackAsync(), "S1 へ戻る");
                Assert.AreEqual("S1", group.Created[^1].Probe.Name, "戻り先が S1 になっていない");

                group.Group.Complete();
                await TestAsync.Done(handle.WaitForGroupLifetimeAsync(), "グループの終了");
            });

        /// <summary>
        /// 登録されていないキーでグループを開始したら、待ち続けずに例外で終わる。
        /// </summary>
        [UnityTest]
        public IEnumerator Call_with_unregistered_initial_key_fails_instead_of_hanging() =>
            UniTask.ToCoroutine(async () =>
            {
                LogAssert.ignoreFailingMessages = true;

                var log = new EventLog();
                var context = GameScreenContext.CreateRoot(ITransition.None);
                var a = new TestScreen("A", log);
                var group = new TestGroup(log, "S1");

                var aTask = a.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("A.Enter(OnOpen)"), "A の入場");

                var handle = group.Group.CallAsync<string>(context, "Unregistered", "x");
                var exception = await TestAsync.Settle(
                    handle.WaitForGroupLifetimeAsync(),
                    "グループの終了"
                );
                var initialEnterException = await TestAsync.Settle(
                    handle.WaitForInitialScreenEnterAsync(),
                    "最初の画面の入場"
                );

                Assert.IsInstanceOf<InvalidOperationException>(exception);
                Assert.IsInstanceOf<InvalidOperationException>(
                    initialEnterException,
                    "最初の画面の入場待ちも、同じ原因で失敗する"
                );
                Assert.AreEqual(1, context.ActiveScreens.Count);
                Assert.IsFalse(
                    log.Contains("A.Enter(OnResume)"),
                    "一時停止していない呼び出し元に再開が通知された"
                );

                a.Finish("done");
                await TestAsync.Result(aTask, "A の結果");
            });
    }
}
