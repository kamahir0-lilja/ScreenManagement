#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace Lilja.ScreenManagement
{
    /// <summary> Session の内部の状態。利用者が継承する <see cref="SessionBase"/> から分けて持つ </summary>
    internal sealed class SessionCore
    {
        private readonly List<SessionLayer> _layers = new();
        private readonly List<Preload> _preloads = new();
        private readonly List<GameObject> _rootBuffer = new();

        // 破棄を頼んだインスタンス。フレームの終わりまでは、シーンに残っている
        private readonly List<GameObject> _dyingInstances = new();

        // _lifetime は、Session を閉じた後もトークンを読めるように、破棄しないで残す
        private CancellationTokenSource? _lifetime;
        private CancellationTokenSource? _sceneLifetime;
        private CancellationToken _callerToken;
        private CancellationToken _belowToken;
        private CancellationTokenRegistration _callerRegistration;
        private CancellationTokenRegistration _belowRegistration;

        /// <summary> この状態の持ち主。利用者が書いた Session </summary>
        public SessionBase Owner { get; }

        /// <summary> 属しているコンテキスト。呼ばれる前は null </summary>
        public SessionContext? Context { get; private set; }

        public SessionState State { get; set; }

        [MemberNotNullWhen(true, nameof(Context))]
        public bool IsTop => Context != null && Context.Top == this;

        /// <summary> 閉じている途中か、これから閉じることが決まっているか </summary>
        // キャンセルの通知が届く順は決まっていないので、状態だけでなく、トークンも直接見る
        public bool IsEnding =>
            State == SessionState.Closing
            || State == SessionState.Closed
            // 経緯: session-screen-layer / テスト: Cancel_does_not_resume_lower_session_when_upper_was_called_later
            || _callerToken.IsCancellationRequested
            // 経緯: session-screen-layer / テスト: Cancel_does_not_resume_middle_session_of_three
            || _belowToken.IsCancellationRequested;

        public CancellationToken LifetimeToken => _lifetime?.Token ?? CancellationToken.None;

        /// <summary> シーンが載る Layer の番号。Screen は出せないので、<see cref="SessionLayer"/> は作らない </summary>
        public int SceneLayerNumber { get; private set; }

        /// <summary> 足した Layer。奥から手前の順 </summary>
        public ReadOnlyCollection<SessionLayer> Layers { get; }

        /// <summary> この Session の、一番手前の Layer の番号 </summary>
        public int FrontLayerNumber => Layers.Count > 0 ? Layers[^1].Number : SceneLayerNumber;

        /// <summary> シーンのアセットの名前。空のシーンなら null </summary>
        public string? SceneName { get; set; }

        public Scene Scene { get; private set; }

        /// <summary> 今のシーンを読み込んだローダー。基盤が作った空のシーンなら null </summary>
        public ISceneLoader? SceneLoader { get; private set; }

        public bool HasScene => Scene.IsValid() && Scene.isLoaded;

        /// <summary> シーンのアセットを読み込んであるか。基盤が作った空のシーンなら false </summary>
        public bool HasSceneAsset => HasScene && SceneLoader != null;

        public CancellationToken SceneToken => _sceneLifetime?.Token ?? new CancellationToken(true);

        public SessionSceneState SceneState { get; set; }

        public BelowMode BelowMode { get; set; }

        /// <summary> 背後にいる間に、シーンが再生成されたか </summary>
        public bool IsSceneReloaded { get; set; }

        /// <summary> 背後の Session に <see cref="BelowMode.Deactivate"/> を効かせ始めたか </summary>
        public bool IsDeactivatingBelow { get; set; }

        /// <summary> 背後に回った通知を届けて、戻った通知をまだ届けていないか </summary>
        public bool IsPausedNotified { get; set; }

        /// <summary> 基盤が非アクティブにしたルート。戻すときは、これだけを戻す </summary>
        public List<GameObject> DeactivatedRoots { get; } = new();

        /// <summary> 基盤が無効にしたレイキャスター。戻すときは、これだけを戻す </summary>
        public List<BaseRaycaster> DisabledRaycasters { get; } = new();

        /// <summary> 見せる物（シーンのアセットか、Screen のインスタンス）があるか </summary>
        public bool HasVisibleContent
        {
            get
            {
                if (HasSceneAsset)
                {
                    return true;
                }

                foreach (var layer in Layers)
                {
                    if (layer.Screen != null && layer.Screen.Instance != null)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        public SessionCore(SessionBase owner)
        {
            Owner = owner;
            // 書き込める型に戻せないように、包んで見せる
            Layers = new ReadOnlyCollection<SessionLayer>(_layers);
        }

        /// <summary> 呼ばれた Session を、コンテキストと、背後の Session の寿命につなぐ </summary>
        public void Attach(
            SessionContext context,
            SessionCore? below,
            int sceneLayerNumber,
            CancellationToken callerToken
        )
        {
            Context = context;
            SceneLayerNumber = sceneLayerNumber;
            _callerToken = callerToken;
            _belowToken = below?.LifetimeToken ?? CancellationToken.None;
            _lifetime = new CancellationTokenSource();
            _callerRegistration = callerToken.Register(CancelLifetime);
            // 背後の Session が閉じるときは、トークンを渡されていなくても、上から順に閉じる
            // 経緯: session-screen-layer / テスト: Canceling_lower_session_closes_upper_sessions_first
            _belowRegistration = _belowToken.Register(CancelLifetime);
        }

        public void Detach()
        {
            _callerRegistration.Dispose();
            _belowRegistration.Dispose();
        }

        public void CancelLifetime() =>
            ExceptionGuard.CancelSafely(_lifetime, "Session の終了の通知");

        public void SetScene(Scene scene, ISceneLoader? loader)
        {
            Scene = scene;
            SceneLoader = loader;
        }

        public void ClearScene()
        {
            SetScene(default, null);
            _dyingInstances.Clear();
            DeactivatedRoots.Clear();
            DisabledRaycasters.Clear();
        }

        public UniTask NotifySceneLoadedAsync(CancellationToken cancellationToken)
        {
            _sceneLifetime = new CancellationTokenSource();
            return Owner.InvokeOnSceneLoadedAsync(cancellationToken);
        }

        /// <summary> シーンをアンロードする直前のフック。直後のフックを届けていなければ、届けない </summary>
        public void NotifySceneUnload()
        {
            if (_sceneLifetime == null)
            {
                return;
            }

            try
            {
                Owner.InvokeOnSceneUnload();
            }
            catch (Exception exception)
            {
                ExceptionGuard.Log($"{Owner.Label} の OnSceneUnload", exception);
            }

            var lifetime = _sceneLifetime;
            _sceneLifetime = null;
            ExceptionGuard.CancelSafely(lifetime, $"{Owner.Label} のシーンの寿命の通知");
            lifetime.Dispose();
        }

        /// <summary> 走っているかを確かめる。背後にいてもよい </summary>
        [MemberNotNull(nameof(Context))]
        public void RequireRunning(string operation)
        {
            if (Context != null && State == SessionState.Running)
            {
                return;
            }

            var isBefore = State == SessionState.Created || State == SessionState.Opening;
            throw new ScreenOperationException(
                isBefore
                    ? $"まだ呼ばれていない Session では、「{operation}」はできません。RunAsync の中で行ってください。"
                    : $"閉じた（または閉じている途中の）Session では、「{operation}」はできません。"
            );
        }

        /// <summary> 走っていて、最前面にいるかを確かめる </summary>
        // 経緯: session-screen-layer / テスト: Covered_session_rejects_operations
        [MemberNotNull(nameof(Context))]
        public void RequireOperable(string operation)
        {
            RequireRunning(operation);
            if (!IsTop)
            {
                throw new ScreenOperationException(
                    $"背後の Session では、「{operation}」はできません。上に呼んだ Session が閉じてから行ってください。"
                );
            }
        }

        public SessionLayer AddLayer()
        {
            RequireOperable("Layer を足す");
            var layer = new SessionLayer(Context.GetNextLayerNumber());
            _layers.Add(layer);
            return layer;
        }

        /// <summary> 自分が足した Layer かを確かめる </summary>
        // 外すと、最前面の Session が、背後の Session の Layer を渡して、その Screen を閉じられる
        // 経緯: define-screen-lifetime / テスト: Layer_of_other_session_is_rejected
        public void RequireOwnLayer(SessionLayer layer)
        {
            ArgumentNullException.ThrowIfNull(layer);
            if (!_layers.Contains(layer))
            {
                throw new ScreenOperationException(
                    "この Session が足した Layer ではありません。出す、閉じる、ができるのは、自分が足した Layer だけです。"
                );
            }
        }

        public T Require<T>()
            where T : class
        {
            if (!HasScene)
            {
                throw new ScreenOperationException(
                    $"{Owner.Label} のシーンが、ありません。OnSceneLoaded から OnSceneUnload までの間に使ってください。"
                );
            }

            T? component = null;
            Scene.GetRootGameObjects(_rootBuffer);
            foreach (var root in _rootBuffer)
            {
                // Screen のインスタンスは、同じシーンにあるが、持ち主が違う
                if (IsScreenInstance(root))
                {
                    continue;
                }

                component = root.GetComponentInChildren(typeof(T), true) as T;
                if (component != null)
                {
                    break;
                }
            }

            _rootBuffer.Clear();
            return component
                ?? throw new ScreenOperationException(
                    $"{Owner.Label} のシーンの中に、{typeof(T).Name} が見つかりません。"
                );
        }

        /// <summary> これから破棄するインスタンスを覚える </summary>
        public void AddDyingInstance(GameObject instance)
        {
            _dyingInstances.RemoveAll(dying => dying == null);
            _dyingInstances.Add(instance);
        }

        public IDisposable PreloadPrefabs(string[] prefabKeys)
        {
            ArgumentNullException.ThrowIfNull(prefabKeys);
            foreach (var key in prefabKeys)
            {
                if (string.IsNullOrEmpty(key))
                {
                    throw new ArgumentException(
                        "[Lilja.ScreenManagement] プレハブのキーが空です。",
                        nameof(prefabKeys)
                    );
                }
            }

            RequireRunning("先読み");
            var preload = new Preload(this, Context.PrefabLoader, prefabKeys);
            _preloads.Add(preload);
            return preload;
        }

        public void ReleasePreloads()
        {
            foreach (var preload in _preloads.ToArray())
            {
                preload.Dispose();
            }
        }

        private bool IsScreenInstance(GameObject root)
        {
            foreach (var layer in Layers)
            {
                if (layer.Screen != null && layer.Screen.Instance == root)
                {
                    return true;
                }
            }

            // 閉じたばかりの Screen のインスタンスも、フレームの終わりまではシーンに残っている
            // 経緯: session-scene / テスト: Session_does_not_receive_parts_of_screen_just_closed
            return _dyingInstances.Contains(root);
        }

        /// <summary> 1回の先読みで読み込んだプレハブの束。Dispose すると、途中の読み込みをキャンセルし、読み込んだ分を解放する </summary>
        private sealed class Preload : IDisposable
        {
            private readonly SessionCore _session;
            private readonly Dictionary<string, PrefabHandle> _handles = new();
            private readonly CancellationTokenSource _lifetime = new();

            public Preload(SessionCore session, IPrefabLoader loader, string[] keys)
            {
                _session = session;
                foreach (var key in new HashSet<string>(keys))
                {
                    LoadAsync(loader, key).Forget();
                }
            }

            public void Dispose()
            {
                ExceptionGuard.CancelSafely(_lifetime, "先読みの終了の通知");
                foreach (var (key, handle) in _handles)
                {
                    PrefabProcedures.Release(handle, key);
                }

                _handles.Clear();
                _session._preloads.Remove(this);
            }

            private async UniTaskVoid LoadAsync(IPrefabLoader loader, string key)
            {
                try
                {
                    _handles[key] = await PrefabProcedures.LoadAsync(loader, key, _lifetime.Token);
                }
                catch (Exception exception)
                {
                    ExceptionGuard.Log($"プレハブ '{key}' の先読み", exception);
                }
            }
        }
    }
}
