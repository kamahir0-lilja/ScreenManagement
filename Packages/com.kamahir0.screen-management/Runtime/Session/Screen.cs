using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Lilja.ScreenManagement
{
    internal enum ScreenViewState
    {
        /// <summary> 読み込んでいない（出していない、または閉じた） </summary>
        NotLoaded,

        /// <summary> 読み込んである </summary>
        Loaded,

        /// <summary> 上の Session の都合で、降ろしてある。戻るときに作り直す </summary>
        TemporarilyUnloaded,
    }

    /// <summary>
    /// Screen の、引数と結果の型によらない部分。直接は継承せず、<see cref="Screen{TArgs, TResult}"/> を継承する。
    /// </summary>
    public abstract class ScreenBase : IScreen, ISessionCallerInternal
    {
        // 外のアセンブリから、この型を直接継承させない
        private protected ScreenBase() { }

        /// <inheritdoc />
        public SessionLayer? Layer => Slot?.Value;

        /// <summary>
        /// 載っている Session。Layer に出ていなければ null。
        /// </summary>
        public ISession Session => Slot?.Owner;

        /// <summary>
        /// 属しているコンテキスト。Layer に出ていなければ null。
        /// </summary>
        public SessionContext Context => Slot?.Owner.Context;

        /// <inheritdoc />
        public bool IsViewLoaded => ViewState == ScreenViewState.Loaded && _viewHandle != null;

        /// <summary>
        /// この Screen が破棄されるとキャンセルされるトークン。
        /// </summary>
        public CancellationToken LifetimeToken => (_lifetime ??= new CancellationTokenSource()).Token;

        /// <summary>
        /// 今のビューの個体が降ろされるとキャンセルされるトークン。ビューが作り直されると、新しいトークンになる。
        /// ビューが無い間は、キャンセル済みのトークンを返す。
        /// </summary>
        public CancellationToken ViewToken => _view?.Token ?? new CancellationToken(true);

        /// <summary>
        /// ビューの実体（シーンかプレハブ）。null なら、ビューを持たない。
        /// </summary>
        protected virtual IViewHandle ViewHandle => null;

        /// <summary>
        /// この Screen を単独で呼んだとき（<see cref="Screen{TArgs, TResult}.CallAsync"/>）の、下にある Session のビューの扱い。
        /// Layer に出したときは使われない。
        /// </summary>
        protected internal virtual BelowMode BelowModeWhenCalledAlone => BelowMode.Deactivate;

        /// <summary>
        /// この Screen を単独で呼んだときに画面を覆う演出。null なら、コンテキストの演出を使う。
        /// Layer に出したときは使われない。
        /// </summary>
        protected internal virtual ITransition TransitionWhenCalledAlone => null;

        /// <summary>
        /// ビューを読み込む直前に呼ばれる。返した物は、読み込みが終わると破棄される。
        /// 読み込みの間だけ有効にしたい設定（DI のスコープの親の指定など）に使う。
        /// </summary>
        protected virtual IDisposable OnViewLoading() => null;

        /// <summary>
        /// ビューが読み込まれた直後に呼ばれる。ビューが作り直されるたびに呼ばれる。
        /// </summary>
        protected virtual void OnViewLoaded() { }

        /// <summary>
        /// ビューが読み込まれた直後に呼ばれる。待つ処理が要るときは、こちらを上書きする。
        /// 既定の実装は <see cref="OnViewLoaded"/> を呼ぶ。
        /// </summary>
        /// <param name="cancellationToken">載っている Session が閉じ始めるとキャンセルされるトークン</param>
        protected virtual UniTask OnViewLoadedAsync(CancellationToken cancellationToken)
        {
            OnViewLoaded();
            return UniTask.CompletedTask;
        }

        /// <summary>
        /// 入場。Layer に出されたときと、載っている Session が先頭に戻ったときに呼ばれる。
        /// </summary>
        protected virtual UniTask EnterAsync(
            ScreenEnterContext context,
            CancellationToken cancellationToken
        )
        {
            return UniTask.CompletedTask;
        }

        /// <summary>
        /// 退場。Layer から閉じられるときと、載っている Session が覆われるときに呼ばれる。
        /// </summary>
        protected virtual UniTask ExitAsync(
            ScreenExitContext context,
            CancellationToken cancellationToken
        )
        {
            return UniTask.CompletedTask;
        }

        /// <summary>
        /// ビューが降ろされる直前に呼ばれる。<see cref="OnViewLoaded"/> と対になる。
        /// </summary>
        protected virtual void OnViewUnload() { }

        /// <summary>
        /// 破棄されるときに呼ばれる。この Screen が握っている物を手放す。
        /// </summary>
        protected virtual void DisposeCore() { }

        internal bool IsInitialized { get; set; }

        internal bool IsDisposed { get; private set; }

        /// <summary> 入場が届いていて、退場がまだ届いていない </summary>
        internal bool IsEntered { get; set; }

        internal ScreenViewState ViewState { get; set; }

        /// <summary> 覆われている間に、ビューが作り直された </summary>
        internal bool IsViewReloaded { get; set; }

        /// <summary> ビューの読み込みの後のフックを呼んだ（対になるフックを呼ぶ必要がある） </summary>
        internal bool IsViewLoadedNotified { get; set; }

        internal IViewHandle GetViewHandle()
        {
            if (!_viewHandleResolved)
            {
                _viewHandle = ViewHandle;
                _viewHandleResolved = true;
            }
            return _viewHandle;
        }

        internal BelowMode GetBelowModeWhenCalledAlone() => BelowModeWhenCalledAlone;

        internal ITransition GetTransitionWhenCalledAlone() => TransitionWhenCalledAlone;

        /// <summary> 載っている置き場。出ていなければ null </summary>
        internal ScreenLayer Slot { get; private set; }

        internal void AttachTo(ScreenLayer layer)
        {
            Slot = layer;
            layer.CurrentScreen = this;
            LastContext = layer.Owner.Context;
        }

        /// <summary> 最後に載っていた（載ろうとした）先のコンテキスト。Layer から外れた後も覚えておく </summary>
        internal SessionContext LastContext { get; private set; }

        /// <summary>
        /// 出そうとしている先のコンテキストを覚える。Layer に載る前に失敗して破棄されても、結果を待っている側が、操作の終わりを待てるようにする
        /// </summary>
        internal void NoteContext(SessionContext context)
        {
            LastContext = context;
        }

        /// <summary> ビューハンドルが、先読みしたアセットを握っているかもしれないか。ハンドルの解放を呼んだら false に戻す </summary>
        internal bool MayHoldPreloadedAssets { get; set; }

        /// <summary>
        /// 基盤が切った当たり判定。元から切ってあった物を、戻すときに入れないために覚えておく。
        /// </summary>
        internal List<BaseRaycaster> DisabledRaycasters { get; } = new();

        internal void Detach()
        {
            if (Slot != null && Slot.CurrentScreen == this)
            {
                Slot.CurrentScreen = null;
            }
            Slot = null;
        }

        internal IDisposable InvokeOnViewLoading() => OnViewLoading();

        internal UniTask InvokeOnViewLoadedAsync(CancellationToken cancellationToken)
        {
            _view = new CancellationTokenSource();
            IsViewLoadedNotified = true;
            return OnViewLoadedAsync(cancellationToken);
        }

        internal void InvokeOnViewUnload()
        {
            // 読み込んだ直後の通知を届けていなければ、降ろす直前の通知も届けない。2つは必ず対で届ける
            // 経緯: session-screen-layer / テスト: Too_many_canvases_fails_show_without_view_hooks
            if (!IsViewLoadedNotified)
            {
                return;
            }
            IsViewLoadedNotified = false;
            try
            {
                OnViewUnload();
            }
            finally
            {
                var view = _view;
                _view = null;
                try
                {
                    view?.Cancel();
                }
                catch (Exception exception)
                {
                    SessionProcedures.Log($"{GetType().Name} のビューの寿命の通知", exception);
                }
                view?.Dispose();
            }
        }

        internal UniTask InvokeEnterAsync(ScreenEnterContext context, CancellationToken cancellationToken)
        {
            return EnterAsync(context, cancellationToken);
        }

        internal UniTask InvokeExitAsync(ScreenExitContext context, CancellationToken cancellationToken)
        {
            return ExitAsync(context, cancellationToken);
        }

        /// <summary>
        /// 基盤が非アクティブにしたルート。元から非アクティブだった物を、戻すときにアクティブにしないために覚えておく。
        /// </summary>
        internal List<GameObject> DeactivatedRoots { get; } = new();

        internal void DisposeInternal()
        {
            if (IsDisposed)
            {
                return;
            }
            IsDisposed = true;

            CancelPendingResult();
            try
            {
                DisposeCore();
            }
            catch (Exception exception)
            {
                SessionProcedures.Log($"{GetType().Name} の破棄", exception);
            }

            // 破棄した後に寿命のトークンを取られても、キャンセル済みを返せるように、元は捨てずに残す。
            // 元まで破棄すると、破棄した後にトークンを取ったときに例外になる
            // 経緯: session-screen-layer / テスト: View_token_is_canceled_when_view_is_unloaded
            _lifetime ??= new CancellationTokenSource();
            // 登録された処理が例外を投げても、閉じる手続きを止めない。止めると、Session が積まれたまま残る
            // 経緯: session-screen-layer / テスト: Exception_in_lifetime_callback_does_not_leave_session_stacked
            try
            {
                _lifetime.Cancel();
            }
            catch (Exception exception)
            {
                SessionProcedures.Log($"{GetType().Name} の寿命の通知", exception);
            }
        }

        /// <summary> もう一度出されるときに、前の結果を捨てる </summary>
        internal abstract void ResetResult();

        /// <summary> 結果を待っている処理を、キャンセルで終わらせる </summary>
        internal abstract void CancelPendingResult();

        #region ISessionCallerInternal

        SessionContext ISessionCallerInternal.CallerContext => Context;

        SessionBase ISessionCallerInternal.CallerSession => Slot?.Owner;

        ScreenBase ISessionCallerInternal.CallerScreen => this;

        #endregion

        private IViewHandle _viewHandle;
        private bool _viewHandleResolved;
        private CancellationTokenSource _lifetime;
        private CancellationTokenSource _view;
    }

    /// <summary>
    /// Session の Layer に出す画面。本体は pure C# で、ビュー（シーンかプレハブ）より長生きする。
    /// 単独で呼ぶこともできる（<see cref="CallAsync"/>）。
    /// </summary>
    /// <typeparam name="TArgs">引数の型。要らなければ <see cref="ValueTuple"/></typeparam>
    /// <typeparam name="TResult">結果の型。要らなければ <see cref="Screen{TArgs}"/> を使う</typeparam>
    public abstract class Screen<TArgs, TResult> : ScreenBase
    {
        /// <summary>
        /// 初期化。最初に出されるときに、1回だけ呼ばれる。ビューは、まだ読み込まれていない。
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
        /// <param name="caller">呼ぶ側。コンテキスト、Session、Screen のどれか。Session と Screen の中からは <c>this</c> を渡す</param>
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
