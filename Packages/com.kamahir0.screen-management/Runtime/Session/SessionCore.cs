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
        private readonly List<ScreenBase> _screens = new();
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

        /// <summary> シーンが載る Layer。Screen は、これより手前に出す </summary>
        public Layer SceneLayer { get; private set; }

        /// <summary> 出ている Screen。奥から手前の順 </summary>
        public ReadOnlyCollection<ScreenBase> Screens { get; }

        /// <summary> 出す操作の途中の Screen。途中でなければ null </summary>
        // Screens に入るのは、読み込みの後。それまでの間も、読み込んだプレハブをたどれるように、ここに持つ
        // 経緯: keep-used-prefabs-alive / テスト: Used_prefabs_are_reachable_from_running_roots
        public ScreenAssignment[]? OpeningScreens { get; set; }

        /// <summary> この Session の、一番手前の Layer。Screen が出ていなければ、シーンの Layer </summary>
        public Layer FrontLayer => _screens is [.., { Layer: { } front }] ? front : SceneLayer;

        public Layer NextLayer
        {
            get
            {
                RequireRunning("NextLayer を読む");
                return FrontLayer.Next;
            }
        }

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

        /// <summary> 入場が届いて、退場がまだ届いていないか </summary>
        public bool IsEntered { get; set; }

        /// <summary> 画面を隠す演出を、外してよいか。最初の Screen が出るか、StartAsync が終わると、true になる </summary>
        public bool IsReadyToShow { get; set; }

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

                foreach (var screen in _screens)
                {
                    if (screen.HasPrefabInstance)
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
            Screens = new ReadOnlyCollection<ScreenBase>(_screens);
        }

        /// <summary> 呼ばれた Session を、コンテキストと、背後の Session の寿命につなぐ </summary>
        public void Attach(
            SessionContext context,
            SessionCore? below,
            Layer sceneLayer,
            Action cancelCompletion,
            CancellationToken callerToken
        )
        {
            // 利用者のコードがトークンを見ていなくても、閉じられたら待つのをやめる
            // 経緯: session-screen-layer / テスト: Cancel_closes_session_even_if_its_code_ignores_the_token
            // 終わり方を、トークンで知らせるより先に決める。後にすると、知らせを受けて走った後始末の Complete が、先に効く
            // 経緯: session-hooks-and-complete / テスト: First_of_complete_and_cancel_decides_the_end
            void Cancel()
            {
                cancelCompletion();
                CancelLifetime();
            }

            Context = context;
            SceneLayer = sceneLayer;
            _callerToken = callerToken;
            _belowToken = below?.LifetimeToken ?? CancellationToken.None;
            _lifetime = new CancellationTokenSource();
            _callerRegistration = callerToken.Register(Cancel);
            // 背後の Session が閉じるときは、トークンを渡されていなくても、上から順に閉じる
            // 経緯: session-screen-layer / テスト: Canceling_lower_session_closes_upper_sessions_first
            _belowRegistration = _belowToken.Register(Cancel);
        }

        /// <summary> 閉じ終わりにする。呼ばれた Session に、1回だけ行う </summary>
        public void Dispose()
        {
            State = SessionState.Closed;
            CancelLifetime();
            _callerRegistration.Dispose();
            _belowRegistration.Dispose();
            try
            {
                Owner.InvokeDisposeCore();
            }
            catch (Exception exception)
            {
                ExceptionGuard.Log($"{Owner.Label} の破棄", exception);
            }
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
                    ? $"まだ始まっていない Session では、「{operation}」はできません。StartAsync の中か、その後で行ってください。"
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

        /// <summary> 自分のシーンより手前の段かを確かめる </summary>
        // 外すと、背後の Session に出ている段や、値を入れ忘れた Layer に出せて、背後の画面やシーンの後ろに隠れる
        // 経緯: layer-as-position / テスト: Layer_of_other_session_is_rejected, Unset_layer_is_rejected
        public void RequireInFrontOfScene(Layer layer)
        {
            if (layer.Number <= SceneLayer.Number)
            {
                throw new ScreenOperationException(
                    "この Session のシーンより手前の Layer ではありません。別の Session の Layer か、値を入れていない Layer です。この Session の NextLayer か、そこから Next でたどった Layer を渡してください。"
                );
            }
        }

        /// <returns> その Layer に出ている Screen。無ければ null </returns>
        public ScreenCore? FindScreen(Layer layer)
        {
            foreach (var screen in _screens)
            {
                if (screen.Layer == layer)
                {
                    return screen.Core;
                }
            }

            return null;
        }

        /// <summary> Screen を、出ている物の一覧に入れる。奥から手前の順を保つ </summary>
        public void AddScreen(ScreenCore screen, Layer layer)
        {
            var index = _screens.Count;
            while (index > 0 && _screens[index - 1].Layer?.Number > layer.Number)
            {
                index--;
            }

            _screens.Insert(index, screen.Owner);
            screen.Session = this;
            screen.Layer = layer;
        }

        public void RemoveScreen(ScreenCore screen)
        {
            _screens.Remove(screen.Owner);
            screen.Session = null;
            screen.Layer = null;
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
            foreach (var screen in _screens)
            {
                if (screen.Core.Instance == root)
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
