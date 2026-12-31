using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Lilja.ScreenManagement
{
    /// <summary> Screen の内部の状態。利用者が継承する <see cref="ScreenBase"/> から分けて持つ </summary>
    // キャンセルの元は、破棄した後もトークンを読めるように、破棄しないで残す
#pragma warning disable CA1001
    internal sealed class ScreenCore
#pragma warning restore CA1001
    {
        private readonly CancellationTokenSource _lifetime = new();
        private CancellationTokenSource _instanceLifetime;
        private bool _isPrefabKeyResolved;

        /// <summary> この状態の持ち主。利用者が書いた Screen </summary>
        public ScreenBase Owner { get; }

        public string Label => Owner.GetType().Name;

        /// <summary> 出ている先の Layer。出ていなければ null </summary>
        public ScreenLayer Layer { get; private set; }

        /// <summary> 最後に出た（出ようとした）先のコンテキスト。Layer から外れた後も残る </summary>
        public SessionContext LastContext { get; set; }

        public CancellationToken LifetimeToken => _lifetime.Token;

        public bool IsInitialized { get; set; }

        public bool IsDisposed { get; private set; }

        /// <summary> 入場が届いて、退場がまだ届いていないか </summary>
        public bool IsEntered { get; set; }

        /// <summary> 背後にいる間に、インスタンスが再生成されたか </summary>
        public bool IsReloaded { get; set; }

        /// <summary> プレハブのキー。持たなければ null </summary>
        public string PrefabKey { get; private set; }

        /// <summary> 生成している間と、先に読み込んだ間に持つ、アセットへの参照 </summary>
        public PrefabReference PrefabReference { get; set; }

        /// <summary> プレハブのインスタンスのルート。無ければ null </summary>
        public GameObject Instance { get; set; }

        /// <summary> 背後にいるために、インスタンスがアンロードされているか </summary>
        public bool IsInstanceUnloaded { get; set; }

        public CancellationToken InstanceToken =>
            _instanceLifetime?.Token ?? new CancellationToken(true);

        public ScreenCore(ScreenBase owner)
        {
            Owner = owner;
        }

        public void AttachTo(ScreenLayer layer)
        {
            Layer = layer;
            layer.Screen = this;
        }

        public void Detach()
        {
            Layer.Screen = null;
            Layer = null;
        }

        public void ResolvePrefabKey(Func<string> getPrefabKey)
        {
            if (!_isPrefabKeyResolved)
            {
                PrefabKey = getPrefabKey();
                _isPrefabKeyResolved = true;
            }
        }

        public void ReleasePrefabReference()
        {
            PrefabReference?.Dispose();
            PrefabReference = null;
        }

        public T Require<T>()
            where T : class
        {
            if (Instance == null)
            {
                throw new ScreenOperationException(
                    $"{Label} のインスタンスが、ありません。OnPrefabInstantiated から OnPrefabInstanceDestroy までの間に使ってください。"
                );
            }

            return Instance.GetComponentInChildren(typeof(T), true) as T
                ?? throw new ScreenOperationException(
                    $"{Label} のプレハブの中に、{typeof(T).Name} が見つかりません。"
                );
        }

        public UniTask NotifyInstantiatedAsync(CancellationToken cancellationToken)
        {
            _instanceLifetime = new CancellationTokenSource();
            return Owner.InvokeOnPrefabInstantiatedAsync(cancellationToken);
        }

        /// <summary> インスタンスを破棄する直前のフック。直後のフックを届けていなければ、届けない </summary>
        // 経緯: session-screen-layer / テスト: Too_many_canvases_fails_show_without_view_hooks
        public void NotifyInstanceDestroy()
        {
            if (_instanceLifetime == null)
            {
                return;
            }

            try
            {
                Owner.InvokeOnPrefabInstanceDestroy();
            }
            catch (Exception exception)
            {
                SessionProcedures.Log($"{Label} の OnPrefabInstanceDestroy", exception);
            }

            var lifetime = _instanceLifetime;
            _instanceLifetime = null;
            SessionProcedures.CancelSafely(lifetime, $"{Label} のインスタンスの寿命の通知");
            lifetime.Dispose();
        }

        public void Dispose()
        {
            if (IsDisposed)
            {
                return;
            }

            IsDisposed = true;
            Owner.CancelPendingResult();
            try
            {
                Owner.InvokeDisposeCore();
            }
            catch (Exception exception)
            {
                SessionProcedures.Log($"{Label} の破棄", exception);
            }

            // 登録された処理が例外を投げても、閉じる手続きを止めない。止めると、Session がスタックに残る
            // 経緯: session-screen-layer / テスト: Exception_in_lifetime_callback_does_not_leave_session_stacked
            SessionProcedures.CancelSafely(_lifetime, $"{Label} の寿命の通知");
        }
    }
}
