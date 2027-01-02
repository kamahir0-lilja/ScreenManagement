#nullable enable
using System.Collections.Generic;
using Cysharp.Threading.Tasks;

namespace Lilja.ScreenManagement
{
    /// <summary> 背後の Session を、非アクティブにする・アンロードする・再生成する手続き </summary>
    internal static class BelowSessionProcedures
    {
        /// <summary> 最前面の Session の背後の全部に、BelowMode.Deactivate を効かせ始める </summary>
        /// <returns> 新しく効かせ始めた Session </returns>
        // 途中の Session にも効かせる。効かせないと、Screen を出さない Session をはさんだときに、
        // 上で呼んだ Screen が閉じるたびに、一番下が見える
        // 経緯: session-screen-layer / テスト: Lower_stays_hidden_between_screens_called_by_session_without_views
        public static async UniTask<List<SessionCore>> StartDeactivatingBelowAsync(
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

        public static async UniTask UndoDeactivatingBelowAsync(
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
        public static async UniTask ReconcileAsync(SessionContext context)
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
                    await ReactivateSessionAsync(context, stack[i]);
                }
            }

            SceneProcedures.ActivateTopScene(context);
            SceneProcedures.ReleasePlaceholderScene();
            InputBlocker.ApplyInputState(context);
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
                        ScreenInstances.DestroyInstance(screen);
                        screen.IsInstanceUnloaded = true;
                    }
                }

                // 経緯: session-scene / テスト: Scene_is_unloaded_after_prefabs_and_restored_before_them
                await SceneProcedures.CloseSceneAsync(session);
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

        private static async UniTask ReactivateSessionAsync(
            SessionContext context,
            SessionCore session
        )
        {
            if (session.SceneState == SessionSceneState.Unloaded)
            {
                await ExceptionGuard.RunSafelyAsync(
                    () => RestoreSessionAsync(context, session),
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
        // 最前面に戻るときに失敗した Session で、次に Screen を出すときの、やり直しにも使う
        public static async UniTask RestoreSessionAsync(SessionContext context, SessionCore session)
        {
            // 経緯: session-scene / テスト: Scene_is_unloaded_after_prefabs_and_restored_before_them
            await SceneProcedures.OpenSceneAsync(context, session);
            session.SceneState = SessionSceneState.Active;
            session.IsSceneReloaded = true;
            // 待っている間に Layer が足されても続けられるように、番号で回す
            for (var i = 0; i < session.Layers.Count; i++)
            {
                var layer = session.Layers[i];
                var screen = layer.Screen;
                if (screen == null || !screen.IsInstanceUnloaded)
                {
                    continue;
                }

                var isRestored = await ExceptionGuard.RunSafelyAsync(
                    () => ScreenInstances.InstantiatePrefabAsync(context, session, layer, screen),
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
    }
}
