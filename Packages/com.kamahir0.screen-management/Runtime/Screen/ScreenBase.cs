#nullable enable
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Lilja.ScreenManagement
{
    /// <summary> Screen の、引数の型によらない部分。直接は継承しない </summary>
    public abstract class ScreenBase
    {
        #region 状態

        /// <summary> 属しているコンテキスト。Layer に出ていなければ null </summary>
        public SessionContext? Context => Session?.Context;

        /// <summary> 属する Session。Layer に出ていなければ null </summary>
        public SessionBase? Session => Core.Session?.Owner;

        /// <summary> 出ている先の Layer。出ていなければ null </summary>
        public Layer? Layer => Core.Layer;

        /// <summary> プレハブのインスタンスがあるか。背後でアンロードされている間は false </summary>
        [MemberNotNullWhen(true, nameof(PrefabInstance))]
        public bool HasPrefabInstance => PrefabInstance != null;

        /// <summary> この Screen が破棄されるとキャンセルされるトークン </summary>
        public CancellationToken LifetimeToken => Core.LifetimeToken;

        /// <summary> 今のインスタンスが破棄されるとキャンセルされるトークン。無い間はキャンセル済み </summary>
        public CancellationToken PrefabInstanceToken => Core.InstanceToken;

        /// <summary> プレハブのインスタンスのルート。無い間は null </summary>
        protected GameObject? PrefabInstance => Core.Instance;

        #endregion

        internal ScreenCore Core { get; }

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
            TArgs args = default!,
            CancellationToken cancellationToken = default
        ) => SessionProcedures.CallAsync(Session?.Core, session?.Bind(args), cancellationToken);

        /// <summary> 結果を返さない Session を呼び、閉じるのを待つ </summary>
        protected UniTask CallAsync<TArgs>(
            Session<TArgs> session,
            TArgs args = default!,
            CancellationToken cancellationToken = default
        ) =>
            SessionProcedures
                .CallAsync(Session?.Core, session?.Bind(args), cancellationToken)
                .AsUniTask();

        #endregion

        #region 基盤から呼ぶ口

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
