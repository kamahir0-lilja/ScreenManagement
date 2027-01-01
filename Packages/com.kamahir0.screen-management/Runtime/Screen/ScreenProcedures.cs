using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using Cysharp.Threading.Tasks;

namespace Lilja.ScreenManagement
{
    /// <summary> Screen を Layer に出す・入れ替える・閉じる手続き </summary>
    internal static class ScreenProcedures
    {
        public static async UniTask ShowAsync(
            SessionCore session,
            ScreenAssignment[] assignments,
            ITransition transition
        )
        {
            try
            {
                await ShowCoreAsync(session, assignments, transition);
            }
            catch
            {
                // 利用者が例外を受け止めて続けたときに、画面を隠したままにしない
                // 経緯: session-scene / テスト: Cover_is_lifted_when_first_show_of_session_with_scene_fails
                TransitionProcedures.TransitionInLaterAsync(session).Forget();
                throw;
            }
        }

        private static async UniTask ShowCoreAsync(
            SessionCore session,
            ScreenAssignment[] assignments,
            ITransition transition
        )
        {
            ArgumentNullException.ThrowIfNull(assignments);
            session.RequireOperable("Screen を出す");
            ValidateAssignments(session, assignments);
            if (assignments.Length == 0)
            {
                return;
            }

            // 渡された順に関係なく、奥の Layer から扱う。手前の Screen が、奥の Screen に頼れるようにするため
            // 経緯: session-screen-layer / テスト: Batch_is_loaded_from_back_layer_regardless_of_argument_order
            var ordered = (ScreenAssignment[])assignments.Clone();
            Array.Sort(ordered, (x, y) => x.Layer.Number.CompareTo(y.Layer.Number));

            var context = session.Context;
            using (context.BeginOperation("Screen を出す"))
            {
                // 閉じて残してあった Screen は、出すのに失敗しても破棄しない
                // 経緯: session-screen-layer / テスト: Kept_screen_survives_failed_batch
                var kept = new HashSet<ScreenCore>(session.OwnedScreens);
                var opened = new List<ScreenCore>(ordered.Length);
                List<SessionCore> deactivating = null;
                var wasHidden = context.HidingTransition != null;
                try
                {
                    await PrepareScreensAsync(session, ordered);
                    await ExitPreviousScreensAsync(ordered);
                    try
                    {
                        await TransitionProcedures.TransitionOutAsync(context, transition);
                    }
                    finally
                    {
                        // 演出が失敗しても閉じる。退場だけ届いた Screen を、Layer に残さない
                        // 経緯: session-scene / テスト: Failed_cover_closes_the_screen_being_replaced
                        RemovePreviousScreens(ordered);
                    }

                    // 画面を隠している間なら、生成する前に、背後を非アクティブにする。カメラや音が、両方動かないようにするため
                    // 経緯: session-screen-layer / テスト: Lower_is_stopped_before_upper_view_loads_when_covered
                    if (context.HidingTransition != null && HasPrefab(ordered))
                    {
                        deactivating = await BelowSessionProcedures.StartDeactivatingBelowAsync(
                            context
                        );
                    }

                    await OpenScreensAsync(session, ordered, opened);
                }
                catch
                {
                    await DiscardScreensAsync(ordered, opened, kept);
                    // 経緯: session-screen-layer / テスト: Failed_first_show_under_cover_does_not_leave_lower_stopped
                    if (deactivating != null && !session.HasVisibleContent)
                    {
                        await BelowSessionProcedures.UndoDeactivatingBelowAsync(
                            context,
                            deactivating
                        );
                    }

                    // 経緯: session-screen-layer / テスト: Failed_show_with_transition_lifts_the_cover
                    if (!wasHidden)
                    {
                        await TransitionProcedures.TransitionInAsync(context);
                    }

                    throw;
                }

                if (session.HasVisibleContent)
                {
                    await BelowSessionProcedures.StartDeactivatingBelowAsync(context);
                }

                await TransitionProcedures.TransitionInAsync(context);
            }
        }

        private static void ValidateAssignments(SessionCore session, ScreenAssignment[] assignments)
        {
            for (var i = 0; i < assignments.Length; i++)
            {
                var layer = assignments[i].Layer;
                var screen = assignments[i].Screen;
                if (layer == null)
                {
                    throw new ArgumentException(
                        "[Lilja.ScreenManagement] 割り当てが空です。SessionLayer.With で作ってください。"
                    );
                }

                if (layer.Session != session.Owner)
                {
                    throw new ScreenOperationException("別の Session の Layer には、出せません。");
                }

                if (screen.IsDisposed)
                {
                    throw new ScreenOperationException(
                        $"破棄済みの Screen（{screen.Label}）は、出せません。"
                    );
                }

                if (screen.Layer != null && screen.Layer != layer)
                {
                    throw new ScreenOperationException(
                        $"{screen.Label} は、すでに別の Layer に出ています。先に閉じてください。"
                    );
                }

                for (var j = 0; j < i; j++)
                {
                    if (assignments[j].Layer == layer)
                    {
                        throw new ScreenOperationException(
                            "1回の操作で、同じ Layer に2つの Screen は出せません。"
                        );
                    }

                    if (assignments[j].Screen == screen)
                    {
                        throw new ScreenOperationException(
                            "1回の操作で、同じ Screen を2つの Layer には出せません。"
                        );
                    }
                }
            }
        }

        /// <summary> プレハブのキーを決め、アセットを先に読み込む </summary>
        // 前の Screen を閉じる前に行う。何も出ていない時間を短くするため
        private static async UniTask PrepareScreensAsync(
            SessionCore session,
            ScreenAssignment[] ordered
        )
        {
            foreach (var assignment in ordered)
            {
                // Layer に出る前に失敗しても、結果を待つ側が、この操作の終わりを待てるようにする
                // 経緯: session-screen-layer / テスト: Wait_started_before_show_resumes_after_operation_when_show_fails
                assignment.Screen.LastContext = session.Context;
                assignment.Screen.ResolvePrefabKey(assignment.GetPrefabKey);
            }

            // 最前面に戻るときにシーンを再生成できなかった Session なら、もう一度試す
            // 経緯: session-scene / テスト: Scene_is_reopened_on_next_show_after_failed_restore
            if (session.SceneState == SessionSceneState.Unloaded)
            {
                await BelowSessionProcedures.RestoreSessionAsync(session);
            }

            var acquiring = new UniTask<Exception>[ordered.Length];
            for (var i = 0; i < ordered.Length; i++)
            {
                acquiring[i] = ScreenInstances.TryAcquirePrefabAsync(session, ordered[i].Screen);
            }

            // 1つが失敗しても、全部の読み込みの終わりを待つ。待たないと、後から取れた参照が残る
            // 経緯: session-screen-layer / テスト: Preload_failure_disposes_screens_and_releases_preloaded_assets
            foreach (var exception in await UniTask.WhenAll(acquiring))
            {
                if (exception != null)
                {
                    ExceptionDispatchInfo.Capture(exception).Throw();
                }
            }
        }

        private static async UniTask OpenScreensAsync(
            SessionCore session,
            ScreenAssignment[] ordered,
            List<ScreenCore> opened
        )
        {
            foreach (var assignment in ordered)
            {
                var screen = assignment.Screen;
                if (screen.Layer != null)
                {
                    continue; // すでにこの Layer に出ている
                }

                screen.AttachTo(assignment.Layer);
                session.OwnedScreens.Add(screen);
                opened.Add(screen);
                screen.Owner.ResetResult();
                if (!screen.IsInitialized)
                {
                    await assignment.InitializeAsync(session.LifetimeToken);
                    screen.IsInitialized = true;
                }

                await ScreenInstances.InstantiatePrefabAsync(screen);
            }

            // 入場は、全部の Screen のインスタンスがそろってから届ける
            // 経緯: session-screen-layer / テスト: Cover_is_lifted_after_show_batch
            foreach (var screen in opened)
            {
                await screen.Owner.InvokeEnterAsync(
                    new ScreenEnterContext(ScreenEnterReason.Opened, false),
                    session.LifetimeToken
                );
                screen.IsEntered = true;
            }
        }

        /// <summary> 出すのに失敗した Screen を片付ける。残してあった Screen は、閉じた状態に戻す </summary>
        private static async UniTask DiscardScreensAsync(
            ScreenAssignment[] ordered,
            List<ScreenCore> opened,
            HashSet<ScreenCore> kept
        )
        {
            for (var i = ordered.Length - 1; i >= 0; i--)
            {
                var screen = ordered[i].Screen;
                if (opened.Contains(screen))
                {
                    await CloseScreenAsync(ordered[i].Layer, !kept.Contains(screen));
                }
                else if (screen.Layer == null)
                {
                    screen.ReleasePrefabReference();
                    if (!kept.Contains(screen))
                    {
                        screen.Dispose();
                    }
                }
            }
        }

        private static async UniTask ExitPreviousScreensAsync(ScreenAssignment[] ordered)
        {
            for (var i = ordered.Length - 1; i >= 0; i--)
            {
                if (ordered[i].Layer.Screen != ordered[i].Screen)
                {
                    await ExitScreenAsync(ordered[i].Layer.Screen, ScreenExitReason.Closed);
                }
            }
        }

        private static void RemovePreviousScreens(ScreenAssignment[] ordered)
        {
            for (var i = ordered.Length - 1; i >= 0; i--)
            {
                if (ordered[i].Layer.Screen != ordered[i].Screen)
                {
                    RemoveScreen(ordered[i].Layer, ordered[i].DisposePrevious);
                }
            }
        }

        private static bool HasPrefab(ScreenAssignment[] assignments)
        {
            foreach (var assignment in assignments)
            {
                if (assignment.Screen.PrefabKey != null)
                {
                    return true;
                }
            }

            return false;
        }

        public static async UniTask CloseLayerAsync(SessionLayer layer, bool dispose)
        {
            var session = layer.Session.Core;
            session.RequireOperable("Screen を閉じる");
            if (layer.Screen == null)
            {
                return;
            }

            using (session.Context.BeginOperation("Screen を閉じる"))
            {
                await CloseScreenAsync(layer, dispose);
            }
        }

        /// <summary> 結果を受け取った Screen が、まだ出ていれば閉じる。操作できる時まで待つ </summary>
        public static async UniTask CloseScreenIfShownAsync(SessionLayer layer, ScreenCore screen)
        {
            var session = layer.Session.Core;
            while (layer.Screen == screen && session.State == SessionState.Running)
            {
                if (session.IsTop && !session.Context.IsOperating)
                {
                    await CloseLayerAsync(layer, true);
                    return;
                }

                await UniTask.Yield();
            }
        }

        private static async UniTask CloseScreenAsync(SessionLayer layer, bool dispose)
        {
            await ExitScreenAsync(layer.Screen, ScreenExitReason.Closed);
            RemoveScreen(layer, dispose);
        }

        /// <summary> 退場を届ける。入場が届いていない Screen には届けない </summary>
        public static async UniTask ExitScreenAsync(ScreenCore screen, ScreenExitReason reason)
        {
            if (screen == null || !screen.IsEntered)
            {
                return;
            }

            screen.IsEntered = false;
            await ExceptionGuard.RunSafelyAsync(
                () => screen.Owner.InvokeExitAsync(new ScreenExitContext(reason)),
                $"{screen.Label} の退場"
            );
        }

        /// <summary> インスタンスを破棄して、Layer から外す </summary>
        public static void RemoveScreen(SessionLayer layer, bool dispose)
        {
            var screen = layer.Screen;
            if (screen == null)
            {
                return;
            }

            ScreenInstances.DestroyInstance(screen);
            screen.IsInstanceUnloaded = false;
            screen.IsReloaded = false;
            screen.Detach();
            if (dispose)
            {
                layer.Session.Core.OwnedScreens.Remove(screen);
                screen.Dispose();
            }
        }
    }
}
