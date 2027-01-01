using System;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Lilja.ScreenManagement
{
    /// <summary> Layer に出す1つの画面。本体は pure C# で、プレハブのインスタンスより長生きする </summary>
    /// <typeparam name="TArgs">引数の型。要らなければ <see cref="ValueTuple"/></typeparam>
    /// <typeparam name="TResult">結果の型。要らなければ <see cref="Screen{TArgs}"/></typeparam>
    public abstract class Screen<TArgs, TResult> : ScreenBase
    {
        /// <summary> この Screen の結果を待つ。結果が出ないまま破棄されると、キャンセルになる </summary>
        public async UniTask<TResult> WaitForResultAsync(
            CancellationToken cancellationToken = default
        )
        {
            var startSerial = Core.LastContext?.RunningOperationSerial ?? 0;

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
                await UniTask.SwitchToMainThread(CancellationToken.None);
                await WaitForOperationEndAsync(Core.LastContext, startSerial);
            }
        }

        /// <summary> プレハブのキー。最初に出すときに1回だけ呼ばれる。null ならプレハブを持たない </summary>
        protected virtual string GetPrefabKey(TArgs args) => null;

        /// <summary> 初期化。最初に出すときに1回だけ呼ばれる。インスタンスはまだ無い </summary>
        /// <param name="args">出すときに渡された引数</param>
        /// <param name="cancellationToken">Session が閉じ始めるとキャンセルされる</param>
        protected virtual UniTask InitializeAsync(
            TArgs args,
            CancellationToken cancellationToken
        ) => UniTask.CompletedTask;

        /// <summary> 結果を返す。待っている側が再開する </summary>
        protected void Complete(TResult result) => _completion.TrySetResult(result);

        /// <summary> 失敗で終わらせる。待っている側に、例外が届く </summary>
        protected void Fail(Exception exception)
        {
            ArgumentNullException.ThrowIfNull(exception);
            _completion.TrySetException(exception);
        }

        /// <summary> キャンセルで終わらせる。待っている側に、キャンセルの例外が届く </summary>
        protected void Cancel() => _completion.TrySetCanceled();

        private UniTaskCompletionSource<TResult> _completion = new();

        internal ScreenAssignment AssignTo(SessionLayer layer, TArgs args, bool disposePrevious) =>
            new(
                layer,
                Core,
                () => GetPrefabKey(args),
                token => InitializeAsync(args, token),
                disposePrevious
            );

        internal SessionCall<TResult> Bind(TArgs args) =>
            new SingleScreenSession<TArgs, TResult>(this).Bind(args);

        internal override void ResetResult()
        {
            if (_completion.Task.Status != UniTaskStatus.Pending)
            {
                _completion = new UniTaskCompletionSource<TResult>();
            }
        }

        internal override void CancelPendingResult() => _completion.TrySetCanceled();

        /// <summary> フックの中などで結果が出たとき、その操作の終わりまで待つ </summary>
        // 待たないと、待っていた側が次に行う操作が「別の操作の途中」として拒まれる
        // 経緯: session-screen-layer / テスト: Waiter_can_show_next_screen_after_screen_fails_inside_hook
        private static async UniTask WaitForOperationEndAsync(
            SessionContext context,
            int startSerial
        )
        {
            // 同じ操作の中で待ち始めていたら、待たない。操作とフックが、互いの終わりを待って止まる
            // 経緯: session-screen-layer / テスト: Waiting_for_result_inside_hook_does_not_hang
            if (context == null || context.OperationSerial == startSerial)
            {
                return;
            }

            while (context.IsOperating)
            {
                await UniTask.Yield();
            }
        }
    }

    /// <summary> 結果を持たない Screen。終わりだけを知らせる </summary>
    /// <typeparam name="TArgs">引数の型。要らなければ <see cref="ValueTuple"/></typeparam>
    public abstract class Screen<TArgs> : Screen<TArgs, ValueTuple>
    {
        /// <summary> 終わりを知らせる。待っている側が再開する </summary>
        protected void Complete() => Complete(default);
    }
}
