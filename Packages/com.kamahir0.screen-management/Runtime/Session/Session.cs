using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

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
    /// 上に載っている Session の都合で決まる、Session のシーンの状態。
    /// </summary>
    internal enum SessionSceneState
    {
        /// <summary> 動いている（呼ばれた直後で、まだシーンができていない間も、ここ） </summary>
        Active,

        /// <summary> 止めてある（シーンのルートを非アクティブにしてある） </summary>
        Inactive,

        /// <summary> 降ろしてある（シーンごと破棄してある） </summary>
        Unloaded,
    }

    /// <summary>
    /// Session の、引数と結果の型によらない部分。直接は継承せず、<see cref="Session{TArgs, TResult}"/> か <see cref="Session{TArgs}"/> を継承する。
    /// </summary>
    public abstract class SessionBase : ISession, ISessionCallerInternal
    {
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

        /// <inheritdoc />
        public Scene Scene => _scene;

        /// <summary>
        /// 今のシーンが降ろされるとキャンセルされるトークン。シーンが作り直されると、新しいトークンになる。
        /// シーンが無い間は、キャンセル済みのトークンを返す。
        /// </summary>
        public CancellationToken SceneToken => _sceneLifetime?.Token ?? new CancellationToken(true);

        /// <summary>
        /// この Session を呼んだときの、下にある Session の扱い。既定は、止める。
        /// </summary>
        protected virtual BelowMode BelowMode => BelowMode.Deactivate;

        /// <summary>
        /// この Session を呼ぶとき・閉じるときに画面を覆う演出。null なら、コンテキストの演出を使う。
        /// </summary>
        protected virtual ITransition Transition => null;

        /// <summary>
        /// シーンの名前を決める。既定では、<see cref="ISceneSession{TSelf}"/> で型に宣言した名前を返す。
        /// 宣言が無ければ null で、基盤が空のシーンを作る。
        /// 実行時に決めたいとき（コンストラクタで受け取った値で変えるなど）は、上書きする。シーンを用意するたびに呼ばれる。
        /// </summary>
        protected virtual string ResolveSceneName()
        {
            return (this as ISceneNameSource)?.DeclaredSceneName;
        }

        /// <summary>
        /// シーンができる直前に呼ばれる。返した物は、シーンができると破棄される。
        /// 読み込みの間だけ有効にしたい設定（DI のスコープの親の指定など）に使う。
        /// </summary>
        protected virtual IDisposable OnSceneLoading() => null;

        /// <summary>
        /// シーンができた直後に呼ばれる。上の Session の都合で降ろされた後、作り直されるたびに呼ばれる。
        /// </summary>
        protected virtual void OnSceneLoaded() { }

        /// <summary>
        /// シーンができた直後に呼ばれる。待つ処理が要るときは、こちらを上書きする。
        /// 既定の実装は <see cref="OnSceneLoaded"/> を呼ぶ。
        /// </summary>
        /// <param name="cancellationToken">この Session が閉じ始めるとキャンセルされるトークン</param>
        protected virtual UniTask OnSceneLoadedAsync(CancellationToken cancellationToken)
        {
            OnSceneLoaded();
            return UniTask.CompletedTask;
        }

        /// <summary>
        /// シーンが降ろされる直前に呼ばれる。<see cref="OnSceneLoaded"/> と対になる。
        /// </summary>
        protected virtual void OnSceneUnload() { }

        /// <summary>
        /// 上に Session が呼ばれて、覆われるときに呼ばれる。中の Screen に一時停止が届いた後に呼ばれる。
        /// </summary>
        protected virtual UniTask OnCoveredAsync()
        {
            return UniTask.CompletedTask;
        }

        /// <summary>
        /// 上に呼ばれていた Session が閉じて、先頭に戻ったときに呼ばれる。中の Screen に再開が届く前に呼ばれる。
        /// </summary>
        /// <param name="isSceneReloaded">覆われている間に、シーンが降ろされて、作り直されたかどうか</param>
        /// <param name="cancellationToken">この Session が閉じ始めるとキャンセルされるトークン</param>
        protected virtual UniTask OnUncoveredAsync(bool isSceneReloaded, CancellationToken cancellationToken)
        {
            return UniTask.CompletedTask;
        }

        /// <summary>
        /// シーンの中から、部品を型で受け取る。子も探す。非アクティブな物も探す。
        /// Screen のプレハブから生成した物は、探さない。
        /// シーンが無いとき、見つからないときは、例外を投げる。
        /// </summary>
        /// <typeparam name="T">受け取る部品の型。コンポーネントか、コンポーネントが実装するインターフェース</typeparam>
        protected T Require<T>()
            where T : class
        {
            if (!HasScene)
            {
                throw new ScreenOperationException(
                    $"{GetType().Name} のシーンが、ありません。シーンができた後（OnSceneLoaded 以降）で、降ろされる前に、受け取ってください。"
                );
            }

            T part = null;
            _scene.GetRootGameObjects(_requireRoots);
            try
            {
                foreach (var root in _requireRoots)
                {
                    // Screen のプレハブから生成した物は、同じシーンにいるが、持ち主が違う
                    if (IsPrefabInstanceOfScreen(root))
                    {
                        continue;
                    }

                    part = root.GetComponentInChildren(typeof(T), true) as T;
                    if (part != null)
                    {
                        break;
                    }
                }
            }
            finally
            {
                _requireRoots.Clear();
            }

            // 見つからないまま進むと、後で、原因から離れた場所で null の例外になる。ここで止める
            // 経緯: session-scene / テスト: Session_require_throws_when_part_is_missing
            if (part == null)
            {
                throw new ScreenOperationException(
                    $"{GetType().Name} のシーンの中に、{typeof(T).Name} が見つかりません。"
                );
            }

            return part;
        }

        /// <summary>
        /// Screen のプレハブのアセットを、先に読んでおく。出すときに、読み込みを待たずに済む。
        /// 握りは、返した物を破棄するか、この Session が閉じると、手放される。
        /// 読み込みに失敗しても、例外は投げない（ログに出す）。出すときに、もう一度読み込む。
        /// </summary>
        /// <typeparam name="TScreen">プレハブのキーを型に宣言した Screen</typeparam>
        protected IDisposable Preload<TScreen>()
            where TScreen : IPrefabScreen<TScreen>
        {
            return Preload(TScreen.PrefabKey);
        }

        /// <summary>
        /// キーを指定して、プレハブのアセットを先に読んでおく。
        /// </summary>
        /// <param name="prefabKey">プレハブのキー</param>
        protected IDisposable Preload(string prefabKey)
        {
            if (string.IsNullOrEmpty(prefabKey))
            {
                throw new ArgumentException("[Lilja.ScreenManagement] プレハブのキーが空です。", nameof(prefabKey));
            }

            SessionProcedures.RequireRunning(this, "先読み");
            var preload = new PrefabPreload(prefabKey, disposed => _preloads.Remove(disposed));
            _preloads.Add(preload);
            preload.RunAsync(Context.Assets).Forget();
            return preload;
        }

        /// <summary>
        /// ほかの Session が使うプレハブを、まとめて先に読んでおく。何を読むかは、その Session が宣言する。
        /// </summary>
        /// <typeparam name="TSession">使うプレハブを型に宣言した Session</typeparam>
        protected IDisposable PreloadSession<TSession>()
            where TSession : IPreloadableSession<TSession>
        {
            var list = new PreloadList().Session<TSession>();
            var group = new PreloadGroup();
            foreach (var key in list.Keys)
            {
                group.Add(Preload(key));
            }

            return group;
        }

        /// <summary>
        /// Layer を足す。足した順が、奥から手前の順になる。
        /// </summary>
        protected SessionLayer AddLayer()
        {
            SessionProcedures.RequireOperable(this, "Layer を足す");
            // Canvas の順の数値に収まるのは、通し番号の上限まで
            // 経緯: layer-serial-order / テスト: Session_can_add_layers_up_to_the_total_limit
            if (LayerBase + 1 + _layers.Count > SessionProcedures.MaxLayerSerial)
            {
                throw new ScreenOperationException(
                    $"Layer の通し番号を使い切りました。積まれている Session のシーンと Layer は、合わせて {SessionProcedures.MaxLayerSerial + 1} までです。"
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
            // 渡された Layer が使えないときの例外も、「出して待つ」と同じく、待ったときに届くようにする
            await SessionProcedures.CloseLayerAsync(RequireOwnLayer(layer), dispose);
        }

        // 自分が足した Layer だけを動かせる。「閉じる」は、この検査だけが守っている。
        // 後の検査は、Layer の持ち主が先頭かどうかを見る。外すと、覆われている下の Session が、
        // 上に呼んだ Session の Layer を渡して、上の Session の Screen を閉じられる
        // 経緯: session-operations / テスト: Covered_session_cannot_close_layer_of_upper_session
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

        /// <summary> 今のシーンの状態（上の Session の都合で決まる） </summary>
        internal SessionSceneState SceneState { get; set; }

        /// <summary> シーンがあるか（読み込んだか、作ったシーンが、今ある） </summary>
        internal bool HasScene => _scene.IsValid() && _scene.isLoaded;

        /// <summary> 今のシーンが、アセットから読み込んだ物か。作った空のシーンなら false </summary>
        internal bool IsSceneAsset => SceneLoader != null;

        /// <summary> 今のシーンを読み込んだ読み込み口。作った空のシーンなら null。降ろすときは、ここに頼む </summary>
        internal ISceneLoader SceneLoader { get; private set; }

        /// <summary> 破棄を待っている、Screen のプレハブから生成した物。フレームの終わりに破棄されるまで、シーンに残っている </summary>
        internal List<GameObject> RetiredRoots { get; } = new();

        /// <summary> 覆われている間に、シーンが降ろされて、作り直された </summary>
        internal bool IsSceneReloaded { get; set; }

        /// <summary> シーンができた後のフックを呼んだ（対になるフックを呼ぶ必要がある） </summary>
        internal bool IsSceneLoadedNotified { get; private set; }

        /// <summary> 止めるときに、基盤が非アクティブにしたルート。戻すときは、これだけを戻す </summary>
        internal List<GameObject> DeactivatedRoots { get; } = new();

        /// <summary> 覆われている間、基盤が切った当たり判定の部品。先頭に戻ったら、これだけを戻す </summary>
        internal List<BaseRaycaster> DisabledRaycasters { get; } = new();

        /// <summary> 作るシーンの名前の元。既定は、型の名前 </summary>
        internal virtual string SceneLabel => GetType().Name;

        internal string GetSceneName() => ResolveSceneName();

        /// <summary>
        /// これから破棄する、プレハブから生成した物を、覚える。すでに破棄された物は、ここで忘れる。
        /// </summary>
        internal void Retire(GameObject root)
        {
            RetiredRoots.RemoveAll(retired => retired == null);
            RetiredRoots.Add(root);
        }

        internal void SetScene(Scene scene, ISceneLoader loader)
        {
            _scene = scene;
            SceneLoader = loader;
        }

        internal void ClearScene()
        {
            _scene = default;
            SceneLoader = null;
            RetiredRoots.Clear();
            DeactivatedRoots.Clear();
            DisabledRaycasters.Clear();
        }

        internal IDisposable InvokeOnSceneLoading() => OnSceneLoading();

        internal UniTask InvokeOnSceneLoadedAsync(CancellationToken cancellationToken)
        {
            _sceneLifetime = new CancellationTokenSource();
            IsSceneLoadedNotified = true;
            return OnSceneLoadedAsync(cancellationToken);
        }

        internal void InvokeOnSceneUnload()
        {
            // シーンができた直後の通知を届けていなければ、降ろす直前の通知も届けない。2つは必ず対で届ける
            if (!IsSceneLoadedNotified)
            {
                return;
            }

            IsSceneLoadedNotified = false;
            try
            {
                OnSceneUnload();
            }
            finally
            {
                var lifetime = _sceneLifetime;
                _sceneLifetime = null;
                try
                {
                    lifetime?.Cancel();
                }
                catch (Exception exception)
                {
                    SessionProcedures.Log($"{GetType().Name} の、シーンの寿命の通知", exception);
                }

                lifetime?.Dispose();
            }
        }

        internal UniTask InvokeOnCoveredAsync() => OnCoveredAsync();

        internal UniTask InvokeOnUncoveredAsync(bool isSceneReloaded, CancellationToken cancellationToken)
        {
            return OnUncoveredAsync(isSceneReloaded, cancellationToken);
        }

        /// <summary> 覆われた通知を届けていて、戻った通知をまだ届けていない </summary>
        internal bool IsCoveredNotified { get; set; }

        /// <summary> 先読みの握りを、全部手放す。Session が閉じるときに呼ぶ </summary>
        internal void ReleasePreloads()
        {
            // 破棄すると、一覧から外れる。写しを回す
            foreach (var preload in _preloads.ToArray())
            {
                preload.Dispose();
            }

            _preloads.Clear();
        }

        /// <summary> この Session の Screen が、プレハブから生成した物か </summary>
        internal bool IsPrefabInstanceOfScreen(GameObject root)
        {
            foreach (var layer in _layers)
            {
                if (layer.CurrentScreen != null && layer.CurrentScreen.PrefabRoot == root)
                {
                    return true;
                }
            }

            // 閉じたばかりで、破棄を待っている物
            RetiredRoots.RemoveAll(retired => retired == null);
            return RetiredRoots.Contains(root);
        }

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

        /// <summary>
        /// Layer の通し番号の、この Session の最初の番号。Session のシーンが使う。足した Layer は、その続きを使う。
        /// 呼ばれたときに決まり、閉じるまで変わらない
        /// </summary>
        internal int LayerBase { get; set; }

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
        private readonly List<PrefabPreload> _preloads = new();
        private readonly List<GameObject> _requireRoots = new();
        private Scene _scene;
        private CancellationTokenSource _sceneLifetime;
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
        /// <param name="caller">呼ぶ側。Session か Screen。その中からは <c>this</c> を渡す。一番下の Session は、<see cref="SessionRoot"/> で呼ぶ</param>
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
        /// <param name="caller">呼ぶ側。Session か Screen。その中からは <c>this</c> を渡す。一番下の Session は、<see cref="SessionRoot"/> で呼ぶ</param>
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

        internal override string SceneLabel => _screen.GetType().Name;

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
