using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Lilja.ScreenManagement
{
    /// <summary>
    /// Screen の、引数と結果の型によらない部分。直接は継承せず、<see cref="Screen{TArgs, TResult}"/> か <see cref="Screen{TArgs}"/> を継承する。
    /// </summary>
    // 持っている IDisposable（キャンセルの元）は、Screen を破棄する手続きが片付ける。IDisposable にすると、公開の形が変わる。
#pragma warning disable CA1001
    public abstract class ScreenBase : IScreen, ISessionCallerInternal
#pragma warning restore CA1001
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
        /// この Screen が持つプレハブのキー。上書きして返すと、そのプレハブから生成する。コンテキストの読み込み口（<see cref="IPrefabProvider"/>）に、そのまま渡される。
        /// 既定は null で、プレハブを持たない Screen になる。
        /// 最初に出すときに、初期化より前に、1回だけ読まれる。引数が届く前なので、引数では変えられない（コンストラクタで受け取った値では変えられる）。
        /// </summary>
        protected virtual string PrefabKey => null;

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
        protected virtual UniTask EnterAsync(ScreenEnterContext context, CancellationToken cancellationToken)
        {
            return UniTask.CompletedTask;
        }

        /// <summary>
        /// 退場。Layer から閉じられるときと、載っている Session が覆われるときに呼ばれる。
        /// </summary>
        protected virtual UniTask ExitAsync(ScreenExitContext context, CancellationToken cancellationToken)
        {
            return UniTask.CompletedTask;
        }

        /// <summary>
        /// プレハブから生成した物が破棄される直前に呼ばれる。<see cref="OnPrefabLoaded"/> と対になる。
        /// </summary>
        protected virtual void OnPrefabUnload() { }

        /// <summary>
        /// 破棄されるときに呼ばれる。この Screen が持っている物を手放す。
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
        /// プレハブのアセットへの参照。生成している間と、出す操作の途中で先に読んだ間、持つ。
        /// 手放すときは、<see cref="ReleasePrefabReference"/> を使う。何度呼んでも、手放すのは1回
        /// </summary>
        internal PrefabReference PrefabReference { get; set; }

        internal void ReleasePrefabReference()
        {
            var reference = PrefabReference;
            PrefabReference = null;
            reference?.Dispose();
        }

        /// <summary> プレハブのキー。最初に聞かれたときに決めて、覚える。持たなければ null </summary>
        internal string GetPrefabKey()
        {
            if (!_prefabKeyResolved)
            {
                _prefabKey = PrefabKey;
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
}
