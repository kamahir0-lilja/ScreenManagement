#nullable enable
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Lilja.ScreenManagement
{
    /// <summary> Screen の内部の状態。利用者が継承する <see cref="ScreenBase"/> から分けて持つ </summary>
    internal sealed class ScreenCore
    {
        // _lifetime は、Screen を破棄した後もトークンを読めるように、破棄しないで残す
        private readonly CancellationTokenSource _lifetime = new();
        private CancellationTokenSource? _instanceLifetime;

        /// <summary> この状態の持ち主。利用者が書いた Screen </summary>
        public ScreenBase Owner { get; }

        public string Label => Owner.GetType().Name;

        /// <summary> 属する Session。出す操作の始めに決まり、変わらない。その前は null </summary>
        // 閉じた後も残す。結果を待っていた側が、閉じる操作の終わりまで待てるようにするため
        // 経緯: define-screen-lifetime / テスト: Wait_started_before_show_resumes_after_operation_when_disposed
        public SessionCore? Session { get; set; }

        /// <summary> 出ている先の Layer。出ていなければ null </summary>
        public SessionLayer? Layer { get; private set; }

        public CancellationToken LifetimeToken => _lifetime.Token;

        public bool IsDisposed { get; private set; }

        /// <summary> 入場が届いて、退場がまだ届いていないか </summary>
        public bool IsEntered { get; set; }

        /// <summary> 背後にいる間に、インスタンスが再生成されたか </summary>
        public bool IsReloaded { get; set; }

        /// <summary> プレハブのキー。持たなければ null </summary>
        public string? PrefabKey { get; set; }

        /// <summary> この Screen が読み込んだプレハブ。生成する前に読み込み、インスタンスと一緒に手放す。無ければ null </summary>
        public PrefabHandle? PrefabHandle { get; set; }

        /// <summary> プレハブのインスタンスのルート。無ければ null </summary>
        public GameObject? Instance { get; set; }

        /// <summary> 背後にいるために、インスタンスがアンロードされているか </summary>
        public bool IsInstanceUnloaded { get; set; }

        public CancellationToken InstanceToken =>
            _instanceLifetime?.Token ?? new CancellationToken(true);

        public ScreenCore(ScreenBase owner)
        {
            Owner = owner;
        }

        public void AttachTo(SessionLayer layer)
        {
            Layer = layer;
            layer.Screen = this;
        }

        public void Detach(SessionLayer layer)
        {
            layer.Screen = null;
            Layer = null;
        }

        public void ReleasePrefabHandle()
        {
            PrefabProcedures.Release(PrefabHandle, PrefabKey);
            PrefabHandle = null;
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
                ExceptionGuard.Log($"{Label} の OnPrefabInstanceDestroy", exception);
            }

            var lifetime = _instanceLifetime;
            _instanceLifetime = null;
            ExceptionGuard.CancelSafely(lifetime, $"{Label} のインスタンスの寿命の通知");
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
                ExceptionGuard.Log($"{Label} の破棄", exception);
            }

            // 登録された処理が例外を投げても、閉じる手続きを止めない。止めると、Session がスタックに残る
            // 経緯: session-screen-layer / テスト: Exception_in_lifetime_callback_does_not_leave_session_stacked
            ExceptionGuard.CancelSafely(_lifetime, $"{Label} の寿命の通知");
        }
    }
}
