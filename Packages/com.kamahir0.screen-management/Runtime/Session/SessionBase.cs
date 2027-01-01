using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine.SceneManagement;

namespace Lilja.ScreenManagement
{
    /// <summary> Session の、引数と結果の型によらない部分。直接は継承しない </summary>
    public abstract class SessionBase
    {
        #region 状態

        /// <summary> 属しているコンテキスト。呼ばれる前は null </summary>
        public SessionContext Context => Core.Context;

        /// <summary> 足した Layer。奥から手前の順。シーンの Layer は入らない </summary>
        public IReadOnlyList<SessionLayer> Layers => Core.Layers;

        /// <summary> 最前面の Session か </summary>
        public bool IsTop => Core.IsTop;

        /// <summary> 持っているシーン。Screen のインスタンスも、ここに置かれる。無い間は無効な値 </summary>
        public Scene Scene => Core.Scene;

        /// <summary> この Session が閉じ始めるとキャンセルされるトークン </summary>
        public CancellationToken LifetimeToken => Core.LifetimeToken;

        /// <summary> 今のシーンがアンロードされるとキャンセルされるトークン。無い間はキャンセル済み </summary>
        public CancellationToken SceneToken => Core.SceneToken;

        #endregion

        #region 宣言（上書きする）

        /// <summary> 背後の Session の扱い。呼んだときに1回だけ読まれる </summary>
        protected virtual BelowMode BelowMode => BelowMode.Deactivate;

        /// <summary> 呼ぶときと閉じるときに画面を隠す演出。null ならコンテキストの演出 </summary>
        protected virtual ITransition Transition => null;

        #endregion

        internal SessionCore Core { get; }

        internal virtual string Label => GetType().Name;

        private protected SessionBase()
        {
            Core = new SessionCore(this);
        }

        #region フック（上書きする）

        /// <summary> シーンを用意した直後。再生成のたびに呼ばれる </summary>
        protected virtual void OnSceneLoaded() { }

        /// <summary> <see cref="OnSceneLoaded"/> の、待てる版。既定の実装は、それを呼ぶ </summary>
        protected virtual UniTask OnSceneLoadedAsync(CancellationToken cancellationToken)
        {
            OnSceneLoaded();
            return UniTask.CompletedTask;
        }

        /// <summary> シーンをアンロードする直前。シーンにはまだ触れる </summary>
        protected virtual void OnSceneUnload() { }

        /// <summary> 別の Session が呼ばれて、背後に回ったとき。中の Screen の退場の後 </summary>
        protected virtual UniTask OnPausedAsync() => UniTask.CompletedTask;

        /// <summary> 呼ばれた Session が閉じて、最前面に戻ったとき。中の Screen の入場の前 </summary>
        /// <param name="isSceneReloaded">背後にいる間に、シーンが再生成されたか</param>
        /// <param name="cancellationToken">この Session が閉じ始めるとキャンセルされる</param>
        protected virtual UniTask OnResumedAsync(
            bool isSceneReloaded,
            CancellationToken cancellationToken
        ) => UniTask.CompletedTask;

        #endregion

        #region 操作

        /// <summary> シーンの中から探した T。Screen のインスタンスは探さない。無ければ例外 </summary>
        protected T Require<T>()
            where T : class => Core.Require<T>();

        /// <summary> プレハブのアセットの先読み。戻り値の Dispose か、Session が閉じるまで保持する </summary>
        /// <remarks> 読み込みの失敗は、ログに出すだけ。Screen を出すときに、もう一度読み込む </remarks>
        protected IDisposable PreloadPrefabs(params string[] prefabKeys) =>
            Core.PreloadPrefabs(prefabKeys);

        /// <summary> 一番手前に足した、新しい Layer </summary>
        protected SessionLayer AddLayer() => Core.AddLayer();

        /// <summary> Layer に Screen を出す。前からあった Screen は、閉じて破棄する </summary>
        protected UniTask ShowAsync<TArgs, TResult>(
            SessionLayer layer,
            Screen<TArgs, TResult> screen,
            TArgs args = default
        )
        {
            ArgumentNullException.ThrowIfNull(layer);
            return ShowAsync(layer.With(screen, args));
        }

        /// <summary> 複数の Layer に、まとめて Screen を出す。全部がそろってから入場が届く </summary>
        /// <param name="assignments"><see cref="SessionLayer.With{TArgs, TResult}"/> で作る</param>
        protected UniTask ShowAsync(params ScreenAssignment[] assignments) =>
            ScreenProcedures.ShowAsync(Core, assignments, null);

        /// <summary> 演出で画面を隠している間に、Screen を出す </summary>
        protected UniTask ShowAsync(
            ITransition transition,
            params ScreenAssignment[] assignments
        ) => ScreenProcedures.ShowAsync(Core, assignments, transition);

        /// <summary> Layer に Screen を出し、結果を待って閉じる </summary>
        protected async UniTask<TResult> ShowAndWaitAsync<TArgs, TResult>(
            SessionLayer layer,
            Screen<TArgs, TResult> screen,
            TArgs args = default,
            CancellationToken cancellationToken = default
        )
        {
            await ShowAsync(layer, screen, args);
            try
            {
                return await screen.WaitForResultAsync(cancellationToken);
            }
            finally
            {
                await ScreenProcedures.CloseScreenIfShownAsync(layer, screen.Core);
            }
        }

        /// <summary> Layer に出ている Screen を閉じる。出ていなければ何もしない </summary>
        /// <param name="layer">閉じる Screen が出ている Layer</param>
        /// <param name="dispose">false なら破棄せずに残し、後でもう一度出せる</param>
        protected async UniTask CloseScreenAsync(SessionLayer layer, bool dispose = true)
        {
            Core.RequireOwnLayer(layer);
            await ScreenProcedures.CloseLayerAsync(layer, dispose);
        }

        /// <summary> 別の Session を呼び、結果を待つ </summary>
        protected UniTask<TResult> CallAsync<TArgs, TResult>(
            Session<TArgs, TResult> session,
            TArgs args = default,
            CancellationToken cancellationToken = default
        ) => SessionProcedures.CallAsync(Core, session?.Bind(args), cancellationToken);

        /// <summary> 結果を返さない Session を呼び、閉じるのを待つ </summary>
        protected UniTask CallAsync<TArgs>(
            Session<TArgs> session,
            TArgs args = default,
            CancellationToken cancellationToken = default
        ) => SessionProcedures.CallAsync(Core, session?.Bind(args), cancellationToken).AsUniTask();

        /// <summary> Screen を単独で呼び、結果を待つ </summary>
        protected UniTask<TResult> CallAsync<TArgs, TResult>(
            Screen<TArgs, TResult> screen,
            TArgs args = default,
            CancellationToken cancellationToken = default
        ) => SessionProcedures.CallAsync(Core, screen?.Bind(args), cancellationToken);

        #endregion

        #region 基盤から呼ぶ口

        internal BelowMode GetBelowMode() => BelowMode;

        internal ITransition GetTransition() => Transition;

        internal UniTask InvokeOnSceneLoadedAsync(CancellationToken cancellationToken) =>
            OnSceneLoadedAsync(cancellationToken);

        internal void InvokeOnSceneUnload() => OnSceneUnload();

        internal UniTask InvokeOnPausedAsync() => OnPausedAsync();

        internal UniTask InvokeOnResumedAsync(
            bool isSceneReloaded,
            CancellationToken cancellationToken
        ) => OnResumedAsync(isSceneReloaded, cancellationToken);

        #endregion
    }
}
