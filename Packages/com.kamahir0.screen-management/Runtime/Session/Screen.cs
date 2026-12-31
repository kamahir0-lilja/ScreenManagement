using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Lilja.ScreenManagement
{
    /// <summary>
    /// Session の Layer に出す画面。本体は pure C# で、プレハブから生成した物より長生きする。
    /// 単独で呼ぶこともできる（<see cref="CallAsync"/>）。
    /// </summary>
    /// <typeparam name="TArgs">引数の型。要らなければ <see cref="ValueTuple"/></typeparam>
    /// <typeparam name="TResult">結果の型。要らなければ <see cref="Screen{TArgs}"/> を使う</typeparam>
    public abstract class Screen<TArgs, TResult> : ScreenBase
    {
        /// <summary>
        /// 初期化。最初に出されるときに、1回だけ呼ばれる。プレハブからは、まだ生成されていない。
        /// </summary>
        /// <param name="args">出すときに渡された引数</param>
        /// <param name="cancellationToken">載っている Session が閉じ始めるとキャンセルされるトークン</param>
        protected virtual UniTask InitializeAsync(TArgs args, CancellationToken cancellationToken)
        {
            return UniTask.CompletedTask;
        }

        /// <summary>
        /// 結果を返す。待っている側（<see cref="WaitForResultAsync"/>）が受け取る。
        /// </summary>
        protected void Complete(TResult result)
        {
            _completion.TrySetResult(result);
        }

        /// <summary>
        /// 失敗として終わらせる。待っている側に、例外が届く。
        /// </summary>
        protected void Fail(Exception exception)
        {
            _completion.TrySetException(exception ?? throw new ArgumentNullException(nameof(exception)));
        }

        /// <summary>
        /// キャンセルとして終わらせる。待っている側に、<see cref="OperationCanceledException"/> が届く。
        /// </summary>
        protected void Cancel()
        {
            _completion.TrySetCanceled();
        }

        /// <summary>
        /// この Screen が結果を返すのを待つ。Screen が破棄されると、キャンセルで終わる。
        /// </summary>
        /// <param name="cancellationToken">待つのをやめるためのトークン</param>
        public async UniTask<TResult> WaitForResultAsync(CancellationToken cancellationToken = default)
        {
            // 操作の途中（フックの中など）から呼ばれたときは、その操作の番号を覚えておく。
            // 同じ操作の途中に結果が出たら、下で操作の終わりを待たない。
            // 待つと、操作はフックの終わりを待ち、フックは操作の終わりを待って、止まる
            // 経緯: session-screen-layer / テスト: Waiting_for_result_inside_hook_does_not_hang
            var startContext = Context ?? LastContext;
            var startSerial =
                startContext != null && startContext.IsOperating ? startContext.OperationSerial : 0;

            using var linked = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken,
                LifetimeToken
            );
            try
            {
                return await _completion.Task.AttachExternalCancellation(linked.Token);
            }
            finally
            {
                // 別のスレッドでキャンセルされても、続きはメインスレッドで走らせる
                // 経緯: session-screen-layer / テスト: Waiter_resumes_on_main_thread_when_canceled_from_another_thread
                await UniTask.SwitchToMainThread();

                // 結果（成功、失敗、キャンセル）が、操作の途中（フックの中など）で出たときは、操作が終わるまで待ってから続きを走らせる。
                // 待たないと、待っていた側の続きが操作の途中に走り、次の操作が「別の操作の途中」として拒まれる。
                // 成功のときだけ待つ形にすると、失敗を受けて次を出す書き方が拒まれる
                // 経緯: session-screen-layer / テスト: Result_set_inside_hook_resumes_waiter_after_operation, Waiter_can_show_next_screen_after_screen_fails_inside_hook
                // 破棄された後は、載っている先が分からなくなるので、最後に載っていた先を使う。
                // 出す前から待ち始めた場合も、ここで拾える
                // 経緯: session-screen-layer / テスト: Wait_started_before_show_resumes_after_operation_when_disposed
                var context = Context ?? LastContext ?? startContext;
                // 待ち始めたときと同じ操作の途中なら、待たない（上のとおり）。別の操作の途中なら、待つ。
                // 「操作の途中に待ち始めたら、いつも待たない」にすると、フックの中から見張り始めた処理が、後の操作の途中に走る
                // 経緯: session-screen-layer / テスト: Wait_started_in_hook_resumes_after_later_operation
                var sameOperation =
                    startSerial != 0 && context != null && context.OperationSerial == startSerial;
                if (!sameOperation)
                {
                    while (context != null && context.IsOperating)
                    {
                        await UniTask.Yield();
                    }
                }
            }
        }

        /// <summary>
        /// この Screen を単独で呼び、結果を待つ。Screen を1つだけ出す Session に包んで呼ぶ。
        /// </summary>
        /// <param name="caller">呼ぶ側。Session か Screen。その中からは <c>this</c> を渡す。一番下の Session は、<see cref="SessionRoot"/> で呼ぶ</param>
        /// <param name="args">引数</param>
        /// <param name="cancellationToken">キャンセルすると、閉じる</param>
        public UniTask<TResult> CallAsync(
            ISessionCaller caller,
            TArgs args = default,
            CancellationToken cancellationToken = default
        )
        {
            return new SingleScreenSession<TArgs, TResult>(this).CallAsync(caller, args, cancellationToken);
        }

        internal UniTask InvokeInitializeAsync(TArgs args, CancellationToken cancellationToken)
        {
            return InitializeAsync(args, cancellationToken);
        }

        internal override void ResetResult()
        {
            if (_completion.Task.Status != UniTaskStatus.Pending)
            {
                _completion = new UniTaskCompletionSource<TResult>();
            }
        }

        internal override void CancelPendingResult()
        {
            _completion.TrySetCanceled();
        }

        private UniTaskCompletionSource<TResult> _completion = new();
    }

    /// <summary>
    /// 結果を持たない Screen。終わりを知らせるだけのときに使う。
    /// </summary>
    /// <typeparam name="TArgs">引数の型。要らなければ <see cref="ValueTuple"/></typeparam>
    public abstract class Screen<TArgs> : Screen<TArgs, ValueTuple>
    {
        /// <summary>
        /// 終わりを知らせる。待っている側（<see cref="Screen{TArgs, TResult}.WaitForResultAsync"/>）が再開する。
        /// </summary>
        protected void Complete()
        {
            Complete(default);
        }
    }
}
