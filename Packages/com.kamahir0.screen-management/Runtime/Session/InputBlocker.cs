#nullable enable
using System;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Lilja.ScreenManagement
{
    /// <summary> 背後の Session への入力（レイキャストと選択）を遮り、最前面に戻ったら元に戻す </summary>
    internal static class InputBlocker
    {
        /// <summary> 背後の Session のレイキャスターを無効にし、最前面の Session では元に戻す </summary>
        // 透明な板で遮る方法は使わない。上の Session の、カメラに描く UI や 3D の物への入力まで遮る
        // 経緯: session-screen-layer / テスト: Input_reaches_camera_space_view_of_upper_session
        public static void ApplyInputState(SessionContext context)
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
                ExceptionGuard.Log("選択の付け替え", exception);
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
    }
}
