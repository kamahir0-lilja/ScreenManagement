using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Lilja.ScreenManagement
{
    /// <summary> Screen の、引数と結果の型によらない部分。直接は継承しない </summary>
    public abstract class ScreenBase
    {
        #region 状態

        /// <summary> 属しているコンテキスト。Layer に出ていなければ null </summary>
        public SessionContext Context => Session?.Context;

        /// <summary> 出ている先の Session。Layer に出ていなければ null </summary>
        public SessionBase Session => Core.Layer?.Session.Owner;

        /// <summary> 出ている先の Layer。出ていなければ null </summary>
        public SessionLayer? Layer => Core.Layer?.Value;

        /// <summary> プレハブのインスタンスがあるか。背後でアンロードされている間は false </summary>
        public bool HasPrefabInstance => Core.Instance != null;

        /// <summary> この Screen が破棄されるとキャンセルされるトークン </summary>
        public CancellationToken LifetimeToken => Core.LifetimeToken;

        /// <summary> 今のインスタンスが破棄されるとキャンセルされるトークン。無い間はキャンセル済み </summary>
        public CancellationToken PrefabInstanceToken => Core.InstanceToken;

        /// <summary> プレハブのインスタンスのルート。無い間は null </summary>
        protected GameObject PrefabInstance => Core.Instance;

        #endregion

        #region 宣言（上書きする）

        /// <summary> 単独で呼んだときの、背後の Session の扱い。1回だけ読まれる </summary>
        protected virtual BelowMode BelowModeWhenCalledAlone => BelowMode.Deactivate;

        /// <summary> 単独で呼んだときに画面を隠す演出。null ならコンテキストの演出 </summary>
        protected virtual ITransition TransitionWhenCalledAlone => null;

        #endregion

        private protected ScreenBase()
        {
            Core = new ScreenCore(this);
        }

        #region フック（上書きする）

        /// <summary> インスタンスを生成した直後。再生成のたびに呼ばれる。Start はまだ走っていない </summary>
        protected virtual void OnPrefabInstantiated() { }

        /// <summary> <see cref="OnPrefabInstantiated"/> の、待てる版。既定の実装は、それを呼ぶ </summary>
        protected virtual UniTask OnPrefabInstantiatedAsync(CancellationToken cancellationToken)
        {
            OnPrefabInstantiated();
            return UniTask.CompletedTask;
        }

        /// <summary> インスタンスを破棄する直前。インスタンスにはまだ触れる </summary>
        protected virtual void OnPrefabInstanceDestroy() { }

        /// <summary> 入場。Layer に出たときと、Session が最前面に戻ったとき </summary>
        protected virtual UniTask EnterAsync(
            ScreenEnterContext context,
            CancellationToken cancellationToken
        ) => UniTask.CompletedTask;

        /// <summary> 退場。Layer から閉じるときと、Session が背後に回るとき </summary>
        protected virtual UniTask ExitAsync(
            ScreenExitContext context,
            CancellationToken cancellationToken
        ) => UniTask.CompletedTask;

        /// <summary> この Screen の破棄。持っている物の後片付けを書く </summary>
        protected virtual void DisposeCore() { }

        #endregion

        #region 操作

        /// <summary> インスタンスの中から探した T。無ければ例外 </summary>
        protected T Require<T>()
            where T : class => Core.Require<T>();

        /// <summary> Session を呼び、結果を待つ </summary>
        protected UniTask<TResult> CallAsync<TArgs, TResult>(
            Session<TArgs, TResult> session,
            TArgs args = default,
            CancellationToken cancellationToken = default
        ) =>
            SessionProcedures.CallAsync(
                Core.Layer?.Session,
                session?.Bind(args),
                cancellationToken
            );

        /// <summary> 結果を返さない Session を呼び、閉じるのを待つ </summary>
        protected UniTask CallAsync<TArgs>(
            Session<TArgs> session,
            TArgs args = default,
            CancellationToken cancellationToken = default
        ) =>
            SessionProcedures
                .CallAsync(Core.Layer?.Session, session?.Bind(args), cancellationToken)
                .AsUniTask();

        /// <summary> 別の Screen を単独で呼び、結果を待つ </summary>
        protected UniTask<TResult> CallAsync<TArgs, TResult>(
            Screen<TArgs, TResult> screen,
            TArgs args = default,
            CancellationToken cancellationToken = default
        ) =>
            SessionProcedures.CallAsync(Core.Layer?.Session, screen?.Bind(args), cancellationToken);

        #endregion

        #region 基盤から呼ぶ口

        internal ScreenCore Core { get; }

        internal abstract void ResetResult();

        internal abstract void CancelPendingResult();

        internal BelowMode GetBelowModeWhenCalledAlone() => BelowModeWhenCalledAlone;

        internal ITransition GetTransitionWhenCalledAlone() => TransitionWhenCalledAlone;

        internal UniTask InvokeOnPrefabInstantiatedAsync(CancellationToken cancellationToken) =>
            OnPrefabInstantiatedAsync(cancellationToken);

        internal void InvokeOnPrefabInstanceDestroy() => OnPrefabInstanceDestroy();

        internal UniTask InvokeEnterAsync(
            ScreenEnterContext context,
            CancellationToken cancellationToken
        ) => EnterAsync(context, cancellationToken);

        internal UniTask InvokeExitAsync(ScreenExitContext context) =>
            ExitAsync(context, CancellationToken.None);

        internal void InvokeDisposeCore() => DisposeCore();

        #endregion
    }
}
