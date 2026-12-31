using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Lilja.ScreenManagement
{
    internal enum SessionState
    {
        Created,
        Opening,
        Running,
        Closing,
        Closed,
    }

    /// <summary>
    /// 上に載っている Session の都合で決まる、ビューの状態。
    /// </summary>
    internal enum SessionViewState
    {
        Active,
        Inactive,
        Unloaded,
    }

    /// <summary>
    /// Session の、引数と結果の型によらない部分。直接は継承せず、<see cref="Session{TArgs, TResult}"/> か <see cref="Session{TArgs}"/> を継承する。
    /// </summary>
    public abstract class SessionBase : ISession, ISessionCallerInternal
    {
        /// <summary>
        /// 1つの Session に足せる Layer の数。描画の順の数値の幅で決まる。
        /// </summary>
        public const int MaxLayerCount = 20;

        // 外のアセンブリから、この型を直接継承させない
        private protected SessionBase() { }

        /// <summary>
        /// 属しているコンテキスト。呼ばれる前は null。
        /// </summary>
        public SessionContext Context { get; private set; }

        /// <inheritdoc />
        public IReadOnlyList<SessionLayer> Layers => _layerValues;

        /// <inheritdoc />
        public bool IsTop => Context != null && Context.Top == this;

        /// <summary>
        /// この Session が閉じ始めるとキャンセルされるトークン。
        /// 下の Session が閉じられるときも、キャンセルされる。
        /// </summary>
        public CancellationToken LifetimeToken => _lifetime?.Token ?? CancellationToken.None;

        /// <summary>
        /// この Session を呼んだときの、下にある Session のビューの扱い。既定は、止める。
        /// </summary>
        protected virtual BelowMode BelowMode => BelowMode.Deactivate;

        /// <summary>
        /// この Session を呼ぶとき・閉じるときに画面を覆う演出。null なら、コンテキストの演出を使う。
        /// </summary>
        protected virtual ITransition Transition => null;

        /// <summary>
        /// Layer を足す。足した順が、奥から手前の順になる。
        /// </summary>
        protected SessionLayer AddLayer()
        {
            SessionProcedures.RequireOperable(this, "Layer を足す");
            if (_layers.Count >= MaxLayerCount)
            {
                throw new ScreenOperationException(
                    $"1つの Session に足せる Layer は {MaxLayerCount} までです。"
                );
            }

            var slot = new ScreenLayer(this, _layers.Count);
            _layers.Add(slot);
            _layerValues.Add(slot.Value);
            return slot.Value;
        }

        /// <summary>
        /// Layer に Screen を出す。すでに別の Screen が載っている Layer に出すと、それを閉じてから出す（入れ替え）。
        /// 複数の割り当てを渡すと、まとめて出す。渡した順に関係なく、奥の Layer から読み込み、全部が揃ってから入場が届く。
        /// 画面が覆われていれば、出し終えたときに覆いが外れる。
        /// </summary>
        /// <param name="assignments"><see cref="SessionLayer.With{TArgs, TResult}"/> で作った割り当て</param>
        protected UniTask ShowAsync(params ScreenAssignment[] assignments)
        {
            return SessionProcedures.ShowAsync(this, assignments, null);
        }

        /// <summary>
        /// 画面を覆う演出を使って、Layer に Screen を出す。
        /// </summary>
        /// <param name="transition">出す前に画面を覆う演出</param>
        /// <param name="assignments"><see cref="SessionLayer.With{TArgs, TResult}"/> で作った割り当て</param>
        protected UniTask ShowAsync(ITransition transition, params ScreenAssignment[] assignments)
        {
            return SessionProcedures.ShowAsync(this, assignments, transition);
        }

        /// <summary>
        /// Layer に Screen を出し、Screen が結果を返すのを待ち、閉じて破棄してから、結果を返す。
        /// </summary>
        /// <param name="layer">出す先の Layer</param>
        /// <param name="screen">出す Screen</param>
        /// <param name="args">Screen に渡す引数</param>
        /// <param name="cancellationToken">待つのをやめるためのトークン</param>
        protected async UniTask<TResult> ShowAndWaitAsync<TArgs, TResult>(
            SessionLayer layer,
            Screen<TArgs, TResult> screen,
            TArgs args = default,
            CancellationToken cancellationToken = default
        )
        {
            var slot = RequireOwnLayer(layer);
            await ShowAsync(layer.With(screen, args));
            try
            {
                return await screen.WaitForResultAsync(cancellationToken);
            }
            finally
            {
                await SessionProcedures.CloseScreenIfShownAsync(slot, screen);
            }
        }

        /// <summary>
        /// Layer に載っている Screen を閉じる。載っていなければ何もしない。
        /// </summary>
        /// <param name="layer">閉じる Layer</param>
        /// <param name="dispose">閉じた Screen を破棄するか。false なら、閉じるだけで残し、後でもう一度出せる</param>
        protected async UniTask CloseAsync(SessionLayer layer, bool dispose = true)
        {
            // 渡された Layer が使えないときの例外も、ほかの操作と同じく、待ったときに届くようにする
            await SessionProcedures.CloseLayerAsync(RequireOwnLayer(layer), dispose);
        }

        // 自分が足した Layer だけを動かせる。ここで拒まなくても、持ち主の Session は先頭にいないので、後の検査で拒まれる。
        // ここで拒むのは、理由（別の Session の Layer だから）を、そのまま伝えるため
        private ScreenLayer RequireOwnLayer(SessionLayer layer)
        {
            var slot = layer.Slot;
            if (slot.Owner != this)
            {
                throw new ScreenOperationException("別の Session の Layer は、動かせません。");
            }

            return slot;
        }

        internal SessionState State { get; set; }

        /// <summary> 今のビューの状態（上の Session の都合で決まる） </summary>
        internal SessionViewState ViewState { get; set; }

        /// <summary>
        /// 下を覆う効力が出ているか。この Session か、その上に呼ばれた Session が、見せる物を出した（または、覆っている間に出し始めた）ときに true になる。
        /// 一度 true になったら、閉じるまで戻らない。ただし、覆っている間に先に付けたのに、何も見せられなかったときは、false に戻す
        /// </summary>
        internal bool CoversBelow { get; set; }

        /// <summary>
        /// 閉じている途中か、これから閉じることが決まっているか。
        /// キャンセルの通知が届く順は決まっていないので、状態だけでなく、つないであるトークンも直接見る。
        /// 状態だけを見ると、上の Session が先に閉じたときに、すぐ閉じる下の Session を再開させてしまう
        /// </summary>
        internal bool IsEnding =>
            State == SessionState.Closing
            || State == SessionState.Closed
            // 呼ぶときに渡されたトークン
            // 経緯: session-screen-layer / テスト: Cancel_does_not_resume_lower_session_when_upper_was_called_later, Cancel_with_shared_token_does_not_resume_lower_session
            || _callerToken.IsCancellationRequested
            // 下の Session の寿命。下が閉じるなら、自分も閉じる
            // 経緯: session-screen-layer / テスト: Cancel_does_not_resume_middle_session_of_three
            || _lowerToken.IsCancellationRequested;

        internal List<ScreenLayer> LayerList => _layers;

        /// <summary> この Session が出したことがあり、まだ破棄していない Screen </summary>
        internal HashSet<ScreenBase> OwnedScreens { get; } = new();

        internal BelowMode GetBelowMode() => BelowMode;

        internal ITransition GetTransition() => Transition;

        internal void Attach(
            SessionContext context,
            CancellationToken callerToken,
            CancellationToken lowerToken
        )
        {
            Context = context;
            _callerToken = callerToken;
            _lowerToken = lowerToken;
            _lifetime = new CancellationTokenSource();
            _callerRegistration = callerToken.Register(CancelLifetime);
            // 下の Session の寿命にもつなぐ。下が閉じられたら、呼ぶときにトークンを渡されていなくても、上から順に閉じる
            // 経緯: session-screen-layer / テスト: Canceling_lower_session_closes_upper_sessions_first
            _lowerRegistration = lowerToken.Register(CancelLifetime);
        }

        /// <summary>
        /// 閉じ終えたら、呼んだ側と下の Session のトークンへのつなぎを外す。
        /// 寿命のトークンの元は捨てない。閉じた後にトークンを見られても、キャンセル済みと答えられるようにするため。
        /// </summary>
        internal void DetachLifetime()
        {
            _callerRegistration.Dispose();
            _lowerRegistration.Dispose();
        }

        internal void CancelLifetime()
        {
            try
            {
                _lifetime?.Cancel();
            }
            catch (Exception exception)
            {
                SessionProcedures.Log("Session の終了の通知", exception);
            }
        }

        #region ISessionCallerInternal

        SessionContext ISessionCallerInternal.CallerContext => Context;

        SessionBase ISessionCallerInternal.CallerSession => this;

        ScreenBase ISessionCallerInternal.CallerScreen => null;

        #endregion

        private readonly List<ScreenLayer> _layers = new();
        private readonly List<SessionLayer> _layerValues = new();
        private CancellationTokenSource _lifetime;
        private CancellationTokenRegistration _callerRegistration;
        private CancellationTokenRegistration _lowerRegistration;
        private CancellationToken _callerToken;
        private CancellationToken _lowerToken;
    }

    /// <summary>
    /// 引数を受け取って、結果を返す Session の、呼ぶ口。直接は継承せず、
    /// <see cref="Session{TArgs, TResult}"/> か <see cref="Session{TArgs}"/> を継承する。
    /// </summary>
    /// <typeparam name="TArgs">引数の型</typeparam>
    /// <typeparam name="TResult">結果の型</typeparam>
    public abstract class SessionBase<TArgs, TResult> : SessionBase
    {
        // 外のアセンブリから、この型を直接継承させない
        private protected SessionBase() { }

        /// <summary>
        /// この Session を呼び、結果を待つ。同じ実体を2回呼ぶことはできない。
        /// </summary>
        /// <param name="caller">呼ぶ側。コンテキスト、Session、Screen のどれか。Session と Screen の中からは <c>this</c> を渡す</param>
        /// <param name="args">引数</param>
        /// <param name="cancellationToken">キャンセルすると、この Session と、その上に呼ばれた Session が閉じる</param>
        public UniTask<TResult> CallAsync(
            ISessionCaller caller,
            TArgs args = default,
            CancellationToken cancellationToken = default
        )
        {
            return SessionProcedures.CallAsync(this, caller, args, cancellationToken);
        }

        internal abstract UniTask<TResult> InvokeRunAsync(TArgs args, CancellationToken cancellationToken);
    }

    /// <summary>
    /// 呼んで結果を待つ単位。中身（どの Layer に、どの Screen を、いつ出すか。何を結果にするか）を <see cref="RunAsync"/> に書く。
    /// </summary>
    /// <typeparam name="TArgs">引数の型。要らなければ <see cref="ValueTuple"/></typeparam>
    /// <typeparam name="TResult">結果の型。要らなければ <see cref="Session{TArgs}"/> を使う</typeparam>
    public abstract class Session<TArgs, TResult> : SessionBase<TArgs, TResult>
    {
        /// <summary>
        /// Session の中身。戻り値が、この Session の結果になる。
        /// 待つ処理には、渡されたトークンを渡す。Session が閉じられると、キャンセルされる。
        /// </summary>
        /// <param name="args">呼ぶときに渡された引数</param>
        /// <param name="cancellationToken">この Session が閉じ始めるとキャンセルされるトークン</param>
        protected abstract UniTask<TResult> RunAsync(TArgs args, CancellationToken cancellationToken);

        internal sealed override UniTask<TResult> InvokeRunAsync(
            TArgs args,
            CancellationToken cancellationToken
        )
        {
            return RunAsync(args, cancellationToken);
        }
    }

    /// <summary>
    /// 結果を返さない Session。<see cref="RunAsync"/> が終わると、閉じる。
    /// </summary>
    /// <typeparam name="TArgs">引数の型。要らなければ <see cref="ValueTuple"/></typeparam>
    public abstract class Session<TArgs> : SessionBase<TArgs, ValueTuple>
    {
        /// <summary>
        /// Session の中身。終わると、この Session が閉じる。
        /// 待つ処理には、渡されたトークンを渡す。Session が閉じられると、キャンセルされる。
        /// </summary>
        /// <param name="args">呼ぶときに渡された引数</param>
        /// <param name="cancellationToken">この Session が閉じ始めるとキャンセルされるトークン</param>
        protected abstract UniTask RunAsync(TArgs args, CancellationToken cancellationToken);

        /// <summary>
        /// この Session を呼び、閉じるのを待つ。同じ実体を2回呼ぶことはできない。
        /// </summary>
        /// <param name="caller">呼ぶ側。コンテキスト、Session、Screen のどれか。Session と Screen の中からは <c>this</c> を渡す</param>
        /// <param name="args">引数</param>
        /// <param name="cancellationToken">キャンセルすると、この Session と、その上に呼ばれた Session が閉じる</param>
        public new UniTask CallAsync(
            ISessionCaller caller,
            TArgs args = default,
            CancellationToken cancellationToken = default
        )
        {
            return base.CallAsync(caller, args, cancellationToken).AsUniTask();
        }

        internal sealed override async UniTask<ValueTuple> InvokeRunAsync(
            TArgs args,
            CancellationToken cancellationToken
        )
        {
            await RunAsync(args, cancellationToken);
            return default;
        }
    }

    /// <summary>
    /// Screen を1つだけ出して、その結果を返す Session。Screen を単独で呼ぶときに使われる。
    /// </summary>
    internal sealed class SingleScreenSession<TArgs, TResult> : Session<TArgs, TResult>
    {
        public SingleScreenSession(Screen<TArgs, TResult> screen)
        {
            _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        }

        protected override BelowMode BelowMode => _screen.GetBelowModeWhenCalledAlone();

        protected override ITransition Transition => _screen.GetTransitionWhenCalledAlone();

        protected override async UniTask<TResult> RunAsync(
            TArgs args,
            CancellationToken cancellationToken
        )
        {
            // 閉じるのは、Session を閉じる手続きに任せる。退場してから覆う、の順にするため
            await ShowAsync(AddLayer().With(_screen, args));
            return await _screen.WaitForResultAsync(cancellationToken);
        }

        private readonly Screen<TArgs, TResult> _screen;
    }
}
