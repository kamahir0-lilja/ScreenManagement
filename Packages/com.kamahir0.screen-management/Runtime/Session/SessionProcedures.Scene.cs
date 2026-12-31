using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Lilja.ScreenManagement
{
    /// <summary> シーンとインスタンスを、読み込む・非アクティブにする・アンロードする・再生成する手続き </summary>
    internal static partial class SessionProcedures
    {
        // Canvas の描画の順は「通し番号 × 100 + その中での順」。Unity の上限が 32767 なので、通し番号は 326 まで。
        // 通し番号は、スタックの下から順に、Session のシーンと Layer に1つずつ付ける
        internal const int OrdersPerSerial = 100;
        internal const int MaxSerial = 326;

        private const string PlaceholderSceneName = "ScreenManagementPlaceholder";

        #region Session のシーン

        private static async UniTask OpenFirstSceneAsync(
            SessionContext context,
            SessionCore session
        )
        {
            var hasAsset = !string.IsNullOrEmpty(session.SceneName);
            List<SessionCore> deactivating = null;
            // 画面を隠している間なら、読み込む前に、背後を非アクティブにする。カメラや音が、両方動かないようにするため
            // 経緯: session-scene / テスト: Lower_is_stopped_before_upper_scene_loads_when_covered
            if (hasAsset && context.HidingTransition != null)
            {
                deactivating = await StartDeactivatingBelowAsync(context);
            }

            try
            {
                await OpenSceneAsync(session);
            }
            catch
            {
                // 経緯: session-scene / テスト: Failed_scene_load_under_cover_does_not_leave_lower_stopped
                if (deactivating != null)
                {
                    await UndoDeactivatingBelowAsync(context, deactivating);
                }

                throw;
            }

            if (hasAsset)
            {
                await StartDeactivatingBelowAsync(context);
            }
        }

        private static async UniTask OpenSceneAsync(SessionCore session)
        {
            var context = session.Context;
            if (string.IsNullOrEmpty(session.SceneName))
            {
                var name = SessionContext.NextSceneName(session.Owner.Label);
                session.SetScene(SceneManager.CreateScene(name), null);
            }
            else
            {
                var scene = await context.SceneLoader.LoadSceneAsync(
                    session.SceneName,
                    session.LifetimeToken
                );
                if (!scene.IsValid() || !scene.isLoaded)
                {
                    throw new InvalidOperationException(
                        $"[Lilja.ScreenManagement] シーン '{session.SceneName}' を読み込めませんでした。"
                    );
                }

                session.SetScene(scene, context.SceneLoader);
            }

            try
            {
                if (session.HasSceneAsset)
                {
                    ApplyCanvasOrder(
                        $"{session.Owner.Label} のシーン",
                        session.Scene.GetRootGameObjects(),
                        session.FirstSerial
                    );
                }

                await session.NotifySceneLoadedAsync(session.LifetimeToken);
            }
            catch
            {
                await CloseSceneAsync(session);
                throw;
            }

            ActivateTopScene(context);
            ReleasePlaceholderScene();
        }

        private static async UniTask CloseSceneAsync(SessionCore session)
        {
            if (!session.HasScene)
            {
                session.ClearScene();
                return;
            }

            session.NotifySceneUnload();
            var scene = session.Scene;
            var loader = session.SceneLoader;
            session.ClearScene();
            await RunSafelyAsync(
                async () =>
                {
                    AddPlaceholderSceneIfLast();
                    if (loader != null)
                    {
                        // 途中で止めると、半端にアンロードされたシーンが残る
                        await loader.UnloadSceneAsync(scene, CancellationToken.None);
                    }
                    else if (SceneManager.UnloadSceneAsync(scene) is { } operation)
                    {
                        await operation.ToUniTask();
                    }
                },
                $"{session.Owner.Label} のシーンのアンロード"
            );
        }

        #endregion

        #region Screen のインスタンス

        /// <returns> 読み込みに失敗したときの例外。成功なら null </returns>
        private static async UniTask<Exception> TryAcquirePrefabAsync(
            SessionCore session,
            ScreenCore screen
        )
        {
            try
            {
                await AcquirePrefabAsync(session, screen);
                return null;
            }
            catch (Exception exception)
            {
                return exception;
            }
        }

        private static async UniTask AcquirePrefabAsync(SessionCore session, ScreenCore screen)
        {
            if (screen.PrefabKey != null && screen.PrefabReference == null)
            {
                screen.PrefabReference = await session.Context.PrefabCache.AcquireAsync(
                    screen.PrefabKey,
                    session.LifetimeToken
                );
            }
        }

        private static async UniTask InstantiatePrefabAsync(ScreenCore screen)
        {
            if (screen.PrefabKey == null)
            {
                return;
            }

            var layer = screen.Layer;
            var session = layer.Session;
            await AcquirePrefabAsync(session, screen);
            try
            {
                // 生成してから移すと、Awake の時点では、別のシーンにいることになる
                // 経緯: session-scene / テスト: Prefab_is_instantiated_into_session_scene
                screen.Instance = Object.Instantiate(
                    screen.PrefabReference.Prefab,
                    new InstantiateParameters { scene = session.Scene }
                );
                ApplyCanvasOrder(
                    $"{screen.Label} のプレハブ",
                    new[] { screen.Instance },
                    session.FirstSerial + 1 + layer.Index
                );
                await screen.NotifyInstantiatedAsync(session.LifetimeToken);
            }
            catch
            {
                DestroyInstance(screen);
                throw;
            }
        }

        private static void DestroyInstance(ScreenCore screen)
        {
            screen.NotifyInstanceDestroy();
            if (screen.Instance != null)
            {
                screen.Layer.Session.AddDyingInstance(screen.Instance);
                Object.Destroy(screen.Instance);
            }

            screen.Instance = null;
            // 生成する前に失敗した Screen も、先に読み込んだアセットへの参照を持っている
            // 経緯: session-screen-layer / テスト: Initialize_failure_releases_preloaded_assets
            screen.ReleasePrefabReference();
        }

        /// <summary> Canvas に、元の順を保ったまま、通し番号の範囲の順を付ける </summary>
        // 経緯: layer-serial-order / テスト: Canvas_order_follows_layer_serial_across_sessions
        private static void ApplyCanvasOrder(string owner, GameObject[] roots, int serial)
        {
            var canvases = new List<Canvas>();
            foreach (var root in roots)
            {
                canvases.AddRange(root.GetComponentsInChildren<Canvas>(true));
            }

            if (canvases.Count > OrdersPerSerial)
            {
                throw new ScreenOperationException(
                    $"{owner}に Canvas が {canvases.Count} 個あります。1つのシーン、1つのプレハブに置ける Canvas は {OrdersPerSerial} 個までです。"
                );
            }

            canvases.Sort((x, y) => x.sortingOrder.CompareTo(y.sortingOrder));
            for (var i = 0; i < canvases.Count; i++)
            {
                if (canvases[i].renderMode != RenderMode.WorldSpace)
                {
                    canvases[i].overrideSorting = true;
                    canvases[i].sortingOrder = serial * OrdersPerSerial + i;
                }
            }
        }

        #endregion

        #region 背後の Session の状態

        /// <summary> 最前面の Session の背後の全部に、BelowMode.Deactivate を効かせ始める </summary>
        /// <returns> 新しく効かせ始めた Session </returns>
        // 途中の Session にも効かせる。効かせないと、Screen を出さない Session をはさんだときに、
        // 上で呼んだ Screen が閉じるたびに、一番下が見える
        // 経緯: session-screen-layer / テスト: Lower_stays_hidden_between_screens_called_by_session_without_views
        private static async UniTask<List<SessionCore>> StartDeactivatingBelowAsync(
            SessionContext context
        )
        {
            var started = new List<SessionCore>();
            foreach (var session in context.Stack)
            {
                if (!session.IsDeactivatingBelow)
                {
                    session.IsDeactivatingBelow = true;
                    started.Add(session);
                }
            }

            if (started.Count > 0)
            {
                await ReconcileAsync(context);
            }

            return started;
        }

        private static async UniTask UndoDeactivatingBelowAsync(
            SessionContext context,
            List<SessionCore> started
        )
        {
            foreach (var session in started)
            {
                session.IsDeactivatingBelow = false;
            }

            await ReconcileAsync(context);
        }

        /// <summary> 全部の Session の状態を、今のスタックに合わせる </summary>
        private static async UniTask ReconcileAsync(SessionContext context)
        {
            var stack = context.Stack;
            var desired = new SessionSceneState[stack.Count];
            var below = SessionSceneState.Active;
            for (var i = stack.Count - 1; i >= 0; i--)
            {
                desired[i] = below;
                if (stack[i].BelowMode == BelowMode.Unload)
                {
                    below = SessionSceneState.Unloaded;
                }
                // 見せる物を出すまでは、非アクティブにしない。読み込んでいる間、何も無い画面が見える
                // 経緯: session-screen-layer / テスト: Lower_view_stays_until_upper_session_shows_a_screen
                else if (below == SessionSceneState.Active && stack[i].IsDeactivatingBelow)
                {
                    below = SessionSceneState.Inactive;
                }
            }

            // アンロードと非アクティブは上の Session から、再生成はスタックの下の Session から行う。上の Session が、背後の物に頼れるようにするため
            // 経緯: session-screen-layer / テスト: Sessions_are_unloaded_from_top_and_restored_when_they_return_to_top
            for (var i = stack.Count - 1; i >= 0; i--)
            {
                await SuspendSessionAsync(stack[i], desired[i]);
            }

            for (var i = 0; i < stack.Count; i++)
            {
                // すぐ閉じる Session は戻さない。閉じる直前の画面が、一瞬見える
                // 経緯: session-screen-layer / テスト: Canceled_lower_session_is_not_shown_again_before_closing
                if (desired[i] == SessionSceneState.Active && !stack[i].IsEnding)
                {
                    await ReactivateSessionAsync(stack[i]);
                }
            }

            ActivateTopScene(context);
            ReleasePlaceholderScene();
            ApplyInputState(context);
        }

        private static async UniTask SuspendSessionAsync(
            SessionCore session,
            SessionSceneState desired
        )
        {
            if (
                desired == SessionSceneState.Unloaded
                && session.SceneState != SessionSceneState.Unloaded
            )
            {
                // インスタンスは手前の Layer から破棄し、シーンは最後にアンロードする。手前が、奥の物に頼れるようにするため
                // 経緯: session-screen-layer / テスト: Unload_and_restore_follow_layer_order
                for (var i = session.Layers.Count - 1; i >= 0; i--)
                {
                    var screen = session.Layers[i].Screen;
                    if (screen != null && screen.PrefabKey != null)
                    {
                        DestroyInstance(screen);
                        screen.IsInstanceUnloaded = true;
                    }
                }

                // 経緯: session-scene / テスト: Scene_is_unloaded_after_prefabs_and_restored_before_them
                await CloseSceneAsync(session);
                session.SceneState = SessionSceneState.Unloaded;
            }
            else if (
                desired == SessionSceneState.Inactive
                && session.SceneState == SessionSceneState.Active
            )
            {
                DeactivateRoots(session);
                session.SceneState = SessionSceneState.Inactive;
            }
        }

        private static async UniTask ReactivateSessionAsync(SessionCore session)
        {
            if (session.SceneState == SessionSceneState.Unloaded)
            {
                await RunSafelyAsync(
                    () => RestoreSessionAsync(session),
                    $"{session.Owner.Label} のシーンの再生成"
                );
            }
            else if (session.SceneState == SessionSceneState.Inactive)
            {
                foreach (var root in session.DeactivatedRoots)
                {
                    if (root != null)
                    {
                        root.SetActive(true);
                    }
                }

                session.DeactivatedRoots.Clear();
                session.SceneState = SessionSceneState.Active;
            }
        }

        /// <summary> シーンと、奥の Layer から順にインスタンスを再生成する。シーンに失敗したら例外 </summary>
        private static async UniTask RestoreSessionAsync(SessionCore session)
        {
            // 経緯: session-scene / テスト: Scene_is_unloaded_after_prefabs_and_restored_before_them
            await OpenSceneAsync(session);
            session.SceneState = SessionSceneState.Active;
            session.IsSceneReloaded = true;
            // 待っている間に Layer が足されても続けられるように、番号で回す
            for (var i = 0; i < session.Layers.Count; i++)
            {
                var screen = session.Layers[i].Screen;
                if (screen == null || !screen.IsInstanceUnloaded)
                {
                    continue;
                }

                var isRestored = await RunSafelyAsync(
                    () => InstantiatePrefabAsync(screen),
                    $"{screen.Label} のインスタンスの再生成"
                );
                screen.IsInstanceUnloaded = !isRestored;
                screen.IsReloaded = isRestored;
            }
        }

        private static void DeactivateRoots(SessionCore session)
        {
            if (!session.HasScene)
            {
                return;
            }

            foreach (var root in session.Scene.GetRootGameObjects())
            {
                // 元から非アクティブだった物は、戻すときに出さないように、覚えない
                // 経緯: session-screen-layer / テスト: Deactivation_keeps_initially_inactive_objects_inactive
                if (root.activeSelf)
                {
                    root.SetActive(false);
                    session.DeactivatedRoots.Add(root);
                }
            }
        }

        #endregion

        #region 背後の Session への入力

        /// <summary> 背後の Session のレイキャスターを無効にし、最前面の Session では元に戻す </summary>
        // 透明な板で遮る方法は使わない。上の Session の、カメラに描く UI や 3D の物への入力まで遮る
        // 経緯: session-screen-layer / テスト: Input_reaches_camera_space_view_of_upper_session
        private static void ApplyInputState(SessionContext context)
        {
            foreach (var session in context.Stack)
            {
                if (session.IsTop)
                {
                    foreach (var raycaster in session.DisabledRaycasters)
                    {
                        if (raycaster != null)
                        {
                            raycaster.enabled = true;
                        }
                    }

                    session.DisabledRaycasters.Clear();
                }
                else if (session.HasScene)
                {
                    DisableRaycasters(session);
                }
            }

            if (!context.IsGuardingSelection)
            {
                context.LastAllowedSelection = null;
            }

            KeepSelectionOnTop(context);
            GuardSelectionAsync(context).Forget();
        }

        private static void DisableRaycasters(SessionCore session)
        {
            foreach (var root in session.Scene.GetRootGameObjects())
            {
                foreach (var raycaster in root.GetComponentsInChildren<BaseRaycaster>(true))
                {
                    // 元から無効だった物は、戻すときに有効にしないように、覚えない
                    // 経緯: session-screen-layer / テスト: Covering_disables_enabled_raycasters_and_restores_only_those
                    if (raycaster.enabled)
                    {
                        raycaster.enabled = false;
                        session.DisabledRaycasters.Add(raycaster);
                    }
                }
            }
        }

        /// <summary> 背後の物が選択されていたら、最前面での直前の選択に戻す </summary>
        // キーやパッドの決定は、レイキャスターを通らずに、選択中の物へ届く
        private static void KeepSelectionOnTop(SessionContext context)
        {
            var eventSystem = EventSystem.current;
            // 選択のイベントの中から Session を呼んだとき。次のフレームに、見張りが直す
            if (eventSystem == null || eventSystem.alreadySelecting)
            {
                return;
            }

            var selected = eventSystem.currentSelectedGameObject;
            if (selected == null || !IsInBelowScene(context, selected))
            {
                context.LastAllowedSelection = selected;
                return;
            }

            var previous = context.LastAllowedSelection;
            if (
                previous == null
                || !previous.activeInHierarchy
                || IsInBelowScene(context, previous)
            )
            {
                previous = null;
            }

            context.LastAllowedSelection = previous;
            try
            {
                eventSystem.SetSelectedGameObject(previous);
            }
            catch (Exception exception)
            {
                Log("選択の付け替え", exception);
            }
        }

        private static bool IsInBelowScene(SessionContext context, GameObject target)
        {
            foreach (var session in context.Stack)
            {
                if (!session.IsTop && session.HasScene && session.Scene == target.scene)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary> 背後に Session がある間、選択を見張る </summary>
        // キーやパッドの移動は、レイキャスターが無効な物も選択する
        // 経緯: session-screen-layer / テスト: Selection_does_not_stay_on_lower_session_while_upper_is_loading
        private static async UniTaskVoid GuardSelectionAsync(SessionContext context)
        {
            if (context.IsGuardingSelection)
            {
                return;
            }

            context.IsGuardingSelection = true;
            while (context.Stack.Count > 1)
            {
                // 決定は EventSystem の Update で届くので、それより前に見る
                await UniTask.Yield(PlayerLoopTiming.Update);
                KeepSelectionOnTop(context);
            }

            context.IsGuardingSelection = false;
            context.LastAllowedSelection = null;
        }

        #endregion

        #region アクティブなシーンと、代わりの空のシーン

        /// <summary> 一番手前の、アセットから読み込んだシーンをアクティブにする。無ければ元に戻す </summary>
        // 基盤が作った空のシーンは、アクティブにしない。照明の設定が、既定値に変わる
        // 経緯: session-scene / テスト: Created_scene_is_not_made_active
        private static void ActivateTopScene(SessionContext context)
        {
            var active = SceneManager.GetActiveScene();
            for (var i = context.Stack.Count - 1; i >= 0; i--)
            {
                var session = context.Stack[i];
                if (session.HasSceneAsset)
                {
                    if (active != session.Scene)
                    {
                        context.OriginalActiveScene ??= active;
                        SceneManager.SetActiveScene(session.Scene);
                    }

                    return;
                }
            }

            // 戻さないと、Unity が選んだシーンがアクティブになり、照明の設定が、呼ぶ前と変わる
            // 経緯: session-scene / テスト: Active_scene_returns_to_original_when_scene_sessions_close
            if (context.OriginalActiveScene is { isLoaded: true } original && active != original)
            {
                SceneManager.SetActiveScene(original);
            }

            context.OriginalActiveScene = null;
        }

        // Unity は、最後の1つのシーンをアンロードできない
        private static void AddPlaceholderSceneIfLast()
        {
            if (SceneManager.sceneCount == 1)
            {
                SceneManager.CreateScene(PlaceholderSceneName);
            }
        }

        private static void ReleasePlaceholderScene()
        {
            var placeholder = SceneManager.GetSceneByName(PlaceholderSceneName);
            if (!placeholder.isLoaded)
            {
                return;
            }

            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var other = SceneManager.GetSceneAt(i);
                if (other != placeholder && other.isLoaded)
                {
                    if (SceneManager.GetActiveScene() == placeholder)
                    {
                        SceneManager.SetActiveScene(other);
                    }

                    SceneManager.UnloadSceneAsync(placeholder);
                    return;
                }
            }
        }

        #endregion
    }
}
