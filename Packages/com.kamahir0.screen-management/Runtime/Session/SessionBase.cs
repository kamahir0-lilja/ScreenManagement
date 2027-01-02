#nullable enable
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
        public SessionContext? Context => Core.Context;

        /// <summary> 出ている Screen。奥から手前の順 </summary>
        public IReadOnlyList<ScreenBase> Screens => Core.Screens;

        /// <summary> 最前面の Session か </summary>
        public bool IsTop => Core.IsTop;

        /// <summary> 持っているシーン。Screen のインスタンスも、ここに置かれる。無い間は無効な値 </summary>
        public Scene Scene => Core.Scene;

        /// <summary> この Session が閉じ始めるとキャンセルされるトークン </summary>
        public CancellationToken LifetimeToken => Core.LifetimeToken;

        /// <summary> 今のシーンがアンロードされるとキャンセルされるトークン。無い間はキャンセル済み </summary>
        public CancellationToken SceneToken => Core.SceneToken;

        /// <summary> 出ている中で一番手前の Screen の、次の段。Screen が無ければ、シーンの次の段 </summary>
        /// <remarks> Screen を出すまでは、何度読んでも同じ段。同じ段に別の Screen を出すと、前の Screen は閉じる。続けて段を決めるときは、<see cref="Layer.Next"/> でたどる </remarks>
        protected Layer NextLayer => Core.NextLayer;

        #endregion

        #region 宣言（上書きする）

        /// <summary> 背後の Session の扱い。呼んだときに1回だけ読まれる </summary>
        protected virtual BelowMode BelowMode => BelowMode.Deactivate;

        /// <summary> 呼ぶときと閉じるときに画面を隠す演出。null ならコンテキストの演出 </summary>
        protected virtual ITransition? Transition => null;

        #endregion

        internal SessionCore Core { get; }

        internal string Label => GetType().Name;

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

        /// <summary> 入場。呼ばれてシーンができたときと、最前面に戻ったとき。中の Screen の入場より前 </summary>
        protected virtual UniTask EnterAsync(
            EnterContext context,
            CancellationToken cancellationToken
        ) => UniTask.CompletedTask;

        /// <summary> 始まり。最初の入場の後に1回だけ呼ばれる。ここから、Screen を出したり、Session を呼んだりできる </summary>
        /// <remarks> 終わっても、Session は閉じない。Screen を1つ出すか、これが終わるまで、画面は演出で隠れたまま </remarks>
        /// <param name="cancellationToken">この Session が閉じ始めるとキャンセルされる</param>
        protected virtual UniTask StartAsync(CancellationToken cancellationToken) =>
            UniTask.CompletedTask;

        /// <summary> 退場。閉じるときと、別の Session が呼ばれて背後に回るとき。中の Screen の退場より後 </summary>
        protected virtual UniTask ExitAsync(
            ExitContext context,
            CancellationToken cancellationToken
        ) => UniTask.CompletedTask;

        /// <summary> この Session の破棄。持っている物の後片付けを書く </summary>
        protected virtual void DisposeCore() { }

        #endregion

        #region 操作

        /// <summary> シーンの中から探した T。Screen のインスタンスは探さない。無ければ例外 </summary>
        protected T Require<T>()
            where T : class => Core.Require<T>();

        /// <summary> プレハブのアセットの先読み。戻り値の Dispose か、Session が閉じるまで保持する </summary>
        /// <remarks> 読み込みの失敗は、ログに出すだけ。Screen を出すときに、もう一度読み込む </remarks>
        protected IDisposable PreloadPrefabs(params string[] prefabKeys) =>
            Core.PreloadPrefabs(prefabKeys);

        /// <summary> Layer に Screen を出す。前からあった Screen は、閉じて破棄する </summary>
        protected UniTask ShowAsync<TArgs>(
            Layer layer,
            Screen<TArgs> screen,
            TArgs args = default!
        ) => ShowAsync(layer.With(screen, args));

        /// <summary> 複数の Layer に、まとめて Screen を出す。全部がそろってから入場が届く </summary>
        /// <param name="assignments"><see cref="Layer.With{TArgs}"/> で作る</param>
        protected UniTask ShowAsync(params ScreenAssignment[] assignments) =>
            ScreenProcedures.ShowAsync(Core, assignments, null);

        /// <summary> 演出で画面を隠している間に、Screen を出す。演出が null なら、隠さない </summary>
        protected UniTask ShowAsync(
            ITransition? transition,
            params ScreenAssignment[] assignments
        ) => ScreenProcedures.ShowAsync(Core, assignments, transition);

        /// <summary> Layer に出ている Screen を閉じて破棄する。出ていなければ何もしない </summary>
        protected UniTask CloseScreenAsync(Layer layer) =>
            ScreenProcedures.CloseLayerAsync(Core, layer);

        /// <summary> 別の Session を呼び、閉じるまで待って、結果を受け取る </summary>
        protected UniTask<TResult> CallAsync<TArgs, TResult>(
            Session<TArgs, TResult> session,
            TArgs args = default!,
            CancellationToken cancellationToken = default
        ) => SessionProcedures.CallAsync(Core, session?.Bind(args), cancellationToken);

        #endregion

        #region 基盤から呼ぶ口

        internal BelowMode GetBelowMode() => BelowMode;

        internal ITransition? GetTransition() => Transition;

        internal UniTask InvokeOnSceneLoadedAsync(CancellationToken cancellationToken) =>
            OnSceneLoadedAsync(cancellationToken);

        internal void InvokeOnSceneUnload() => OnSceneUnload();

        internal UniTask InvokeEnterAsync(
            EnterContext context,
            CancellationToken cancellationToken
        ) => EnterAsync(context, cancellationToken);

        internal UniTask InvokeStartAsync(CancellationToken cancellationToken) =>
            StartAsync(cancellationToken);

        internal UniTask InvokeExitAsync(ExitContext context) =>
            ExitAsync(context, CancellationToken.None);

        internal void InvokeDisposeCore() => DisposeCore();

        #endregion
    }
}
