using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Lilja.ScreenManagement
{
    /// <summary>
    /// Screen のプレハブから生成した物の状態。
    /// </summary>
    internal enum ScreenPrefabState
    {
        /// <summary> 出ていない </summary>
        NotLoaded,

        /// <summary> 出ている（プレハブを持たない Screen も、出ている間はここ） </summary>
        Loaded,

        /// <summary> 上の Session の都合で、降ろされている </summary>
        TemporarilyUnloaded,
    }

    /// <summary>
    /// Screen の、引数と結果の型によらない部分。直接は継承せず、<see cref="Screen{TArgs, TResult}"/> か <see cref="Screen{TArgs}"/> を継承する。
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
        public bool IsPrefabLoaded => PrefabState == ScreenPrefabState.Loaded && PrefabRoot != null;

        /// <summary>
        /// この Screen が破棄されるとキャンセルされるトークン。
        /// </summary>
        public CancellationToken LifetimeToken => (_lifetime ??= new CancellationTokenSource()).Token;

        /// <summary>
        /// プレハブから生成した今の物が破棄されるとキャンセルされるトークン。作り直されると、新しいトークンになる。
        /// 生成した物が無い間は、キャンセル済みのトークンを返す。
        /// </summary>
        public CancellationToken PrefabToken => _prefab?.Token ?? new CancellationToken(true);

        /// <summary>
        /// プレハブから生成した物のルート。プレハブを持たないとき、まだ生成していないとき、降ろされている間は null。
        /// </summary>
        protected GameObject PrefabInstance => PrefabRoot;

        /// <summary>
        /// プレハブのキーを決める。既定では、<see cref="IPrefabScreen{TSelf}"/> で型に宣言したキーを返す。
        /// 宣言が無ければ null で、プレハブを持たない Screen になる。
        /// 実行時に決めたいとき（コンストラクタで受け取った値で変えるなど）は、上書きする。
        /// 最初に出すときに、初期化より前に、1回だけ呼ばれる。
        /// </summary>
        protected virtual string ResolvePrefabKey()
        {
            return (this as IPrefabKeySource)?.DeclaredPrefabKey;
        }

        /// <summary>
        /// プレハブから生成した物の中から、部品を型で受け取る。子も探す。非アクティブな物も探す。
        /// 生成した物が無いとき、見つからないときは、例外を投げる。
        /// </summary>
        /// <typeparam name="T">受け取る部品の型。コンポーネントか、コンポーネントが実装するインターフェース</typeparam>
        protected T Require<T>()
            where T : class
        {
            if (PrefabRoot == null)
            {
                throw new ScreenOperationException(
                    $"{GetType().Name} のプレハブから生成した物が、ありません。読み込みの後（OnPrefabLoaded 以降）で、降ろされる前に、受け取ってください。"
                );
            }

            var part = PrefabRoot.GetComponentInChildren(typeof(T), true) as T;
            // 見つからないまま進むと、後で、原因から離れた場所で null の例外になる。ここで止める
            // 経緯: session-scene / テスト: Require_throws_when_part_is_missing
            if (part == null)
            {
                throw new ScreenOperationException(
                    $"{GetType().Name} のプレハブの中に、{typeof(T).Name} が見つかりません。"
                );
            }

            return part;
        }

        /// <summary>
        /// この Screen を単独で呼んだとき（<see cref="Screen{TArgs, TResult}.CallAsync"/>）の、下にある Session の扱い。
        /// Layer に出したときは使われない。
        /// </summary>
        protected virtual BelowMode BelowModeWhenCalledAlone => BelowMode.Deactivate;

        /// <summary>
        /// この Screen を単独で呼んだときに画面を覆う演出。null なら、コンテキストの演出を使う。
        /// Layer に出したときは使われない。
        /// </summary>
        protected virtual ITransition TransitionWhenCalledAlone => null;

        /// <summary>
        /// プレハブから生成する直前に呼ばれる。返した物は、生成が終わると破棄される。
        /// 生成の間だけ有効にしたい設定（DI のスコープの親の指定など）に使う。
        /// </summary>
        protected virtual IDisposable OnPrefabLoading() => null;

        /// <summary>
        /// プレハブから生成した直後に呼ばれる。作り直されるたびに呼ばれる。
        /// </summary>
        protected virtual void OnPrefabLoaded() { }

        /// <summary>
        /// プレハブから生成した直後に呼ばれる。待つ処理が要るときは、こちらを上書きする。
        /// 既定の実装は <see cref="OnPrefabLoaded"/> を呼ぶ。
        /// </summary>
        /// <param name="cancellationToken">載っている Session が閉じ始めるとキャンセルされるトークン</param>
        protected virtual UniTask OnPrefabLoadedAsync(CancellationToken cancellationToken)
        {
            OnPrefabLoaded();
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
        /// プレハブから生成した物が破棄される直前に呼ばれる。<see cref="OnPrefabLoaded"/> と対になる。
        /// </summary>
        protected virtual void OnPrefabUnload() { }

        /// <summary>
        /// 破棄されるときに呼ばれる。この Screen が握っている物を手放す。
        /// </summary>
        protected virtual void DisposeCore() { }

        internal bool IsInitialized { get; set; }

        internal bool IsDisposed { get; private set; }

        /// <summary> 入場が届いていて、退場がまだ届いていない </summary>
        internal bool IsEntered { get; set; }

        internal ScreenPrefabState PrefabState { get; set; }

        /// <summary> 覆われている間に、降ろされて、作り直された </summary>
        internal bool IsReloaded { get; set; }

        /// <summary> 生成の後のフックを呼んだ（対になるフックを呼ぶ必要がある） </summary>
        internal bool IsLoadedNotified { get; set; }

        /// <summary> プレハブから生成した物のルート。無ければ null </summary>
        internal GameObject PrefabRoot { get; set; }

        /// <summary>
        /// プレハブのアセットの握り。生成している間と、出す操作の途中で先に読んだ間、持つ。
        /// 手放すときは、<see cref="ReleaseHold"/> を使う。何度呼んでも、手放すのは1回
        /// </summary>
        internal PrefabHold Hold { get; set; }

        internal void ReleaseHold()
        {
            var hold = Hold;
            Hold = null;
            hold?.Dispose();
        }

        /// <summary> プレハブのキー。最初に聞かれたときに決めて、覚える。持たなければ null </summary>
        internal string GetPrefabKey()
        {
            if (!_prefabKeyResolved)
            {
                _prefabKey = ResolvePrefabKey();
                _prefabKeyResolved = true;
            }

            return _prefabKey;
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

        internal void Detach()
        {
            if (Slot != null && Slot.CurrentScreen == this)
            {
                Slot.CurrentScreen = null;
            }
            Slot = null;
        }

        internal IDisposable InvokeOnPrefabLoading() => OnPrefabLoading();

        internal UniTask InvokeOnPrefabLoadedAsync(CancellationToken cancellationToken)
        {
            _prefab = new CancellationTokenSource();
            IsLoadedNotified = true;
            return OnPrefabLoadedAsync(cancellationToken);
        }

        internal void InvokeOnPrefabUnload()
        {
            // 生成した直後の通知を届けていなければ、破棄する直前の通知も届けない。2つは必ず対で届ける
            // 経緯: session-screen-layer / テスト: Too_many_canvases_fails_show_without_view_hooks
            if (!IsLoadedNotified)
            {
                return;
            }

            IsLoadedNotified = false;
            try
            {
                OnPrefabUnload();
            }
            finally
            {
                var prefab = _prefab;
                _prefab = null;
                try
                {
                    prefab?.Cancel();
                }
                catch (Exception exception)
                {
                    SessionProcedures.Log($"{GetType().Name} の、生成した物の寿命の通知", exception);
                }

                prefab?.Dispose();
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

        internal abstract void ResetResult();

        internal abstract void CancelPendingResult();

        #region ISessionCallerInternal

        SessionContext ISessionCallerInternal.CallerContext => Context;

        SessionBase ISessionCallerInternal.CallerSession => Slot?.Owner;

        ScreenBase ISessionCallerInternal.CallerScreen => this;

        #endregion

        private string _prefabKey;
        private bool _prefabKeyResolved;
        private CancellationTokenSource _lifetime;
        private CancellationTokenSource _prefab;
    }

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
