#nullable enable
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
            ITransition? transition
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
            ITransition? transition
        )
        {
            ArgumentNullException.ThrowIfNull(assignments);
            session.RequireOperable("Screen を出す");
            ValidateAssignments(session, assignments);
            if (assignments.Length == 0)
            {
                return;
            }

            // もう出ている Screen は、ここで外す。引数を使わず、失敗しても片付けず、そのまま残すため
            // 経緯: define-screen-lifetime / テスト: Shown_screen_stays_when_passed_again, Shown_screen_survives_failed_batch
            var ordered = Array.FindAll(assignments, x => x.Screen.Layer == null);
            // 渡された順に関係なく、奥の Layer から扱う。手前の Screen が、奥の Screen に頼れるようにするため
            // 経緯: session-screen-layer / テスト: Batch_is_loaded_from_back_layer_regardless_of_argument_order
            Array.Sort(ordered, (x, y) => x.Layer.Number.CompareTo(y.Layer.Number));

            var context = session.Context;
            using (context.BeginOperation("Screen を出す"))
            {
                List<SessionCore>? deactivating = null;
                var wasHidden = context.HidingTransition != null;
                session.OpeningScreens = ordered;
                try
                {
                    await PrepareScreensAsync(context, session, ordered);
                    await ExitPreviousScreensAsync(session, ordered);
                    try
                    {
                        await TransitionProcedures.TransitionOutAsync(context, transition);
                    }
                    finally
                    {
                        // 演出が失敗しても閉じる。退場だけ届いた Screen を、Layer に残さない
                        // 経緯: session-scene / テスト: Failed_cover_closes_the_screen_being_replaced
                        RemovePreviousScreens(session, ordered);
                    }

                    // 画面を隠している間なら、生成する前に、背後を非アクティブにする。カメラや音が、両方動かないようにするため
                    // 経緯: session-screen-layer / テスト: Lower_is_stopped_before_upper_view_loads_when_covered
                    if (context.HidingTransition != null && HasPrefab(ordered))
                    {
                        deactivating = await BelowSessionProcedures.StartDeactivatingBelowAsync(
                            context
                        );
                    }

                    await OpenScreensAsync(context, session, ordered);
                }
                catch
                {
                    await DiscardScreensAsync(session, ordered);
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
                finally
                {
                    session.OpeningScreens = null;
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
                if (screen == null)
                {
                    throw new ArgumentException(
                        "[Lilja.ScreenManagement] 割り当てが空です。Layer.With で作ってください。"
                    );
                }

                session.RequireInFrontOfScene(layer);
                CanvasOrder.RequireWithinLimit(layer);
                if (screen.IsDisposed)
                {
                    throw new ScreenOperationException(
                        $"破棄済みの Screen（{screen.Label}）は、出せません。"
                    );
                }

                // 2つのルートを動かすと、別の Session に、同じ段がある
                // 経緯: layer-as-position / テスト: Shown_screen_cannot_be_shown_in_another_root
                if (screen.Layer != null && (screen.Layer != layer || screen.Session != session))
                {
                    throw new ScreenOperationException(
                        $"{screen.Label} は、すでに別の所に出ています。出ている Screen は、ほかの Layer や Session へ移せません。"
                    );
                }

                for (var j = 0; j < i; j++)
                {
                    if (assignments[j].Layer == layer)
                    {
                        throw new ScreenOperationException(
                            "1回の操作で、同じ Layer に2つの Screen は出せません。NextLayer は、Screen を出すまで同じ段を返します。手前の段は、Next でたどってください。"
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
            SessionContext context,
            SessionCore session,
            ScreenAssignment[] ordered
        )
        {
            foreach (var assignment in ordered)
            {
                // 読み込みに使うので、Layer に出る前に決める。出す前に失敗しても、結果を待つ側が、この操作の終わりを待てる
                // 経緯: session-screen-layer / テスト: Wait_started_before_show_resumes_after_operation_when_show_fails
                assignment.Screen.Session = session;
                assignment.Screen.PrefabKey = assignment.GetPrefabKey();
            }

            // 最前面に戻るときにシーンを再生成できなかった Session なら、もう一度試す
            // 経緯: session-scene / テスト: Scene_is_reopened_on_next_show_after_failed_restore
            if (session.SceneState == SessionSceneState.Unloaded)
            {
                await BelowSessionProcedures.RestoreSessionAsync(context, session);
            }

            var loading = new UniTask<Exception?>[ordered.Length];
            for (var i = 0; i < ordered.Length; i++)
            {
                loading[i] = ScreenInstances.TryLoadPrefabAsync(
                    context,
                    session,
                    ordered[i].Screen
                );
            }

            // 1つが失敗しても、全部の読み込みの終わりを待つ。待たないと、後から読み込めた分が残る
            // 経緯: remove-prefab-refcount / テスト: Failed_batch_releases_the_asset_loaded_later
            foreach (var exception in await UniTask.WhenAll(loading))
            {
                if (exception != null)
                {
                    ExceptionDispatchInfo.Capture(exception).Throw();
                }
            }
        }

        private static async UniTask OpenScreensAsync(
            SessionContext context,
            SessionCore session,
            ScreenAssignment[] ordered
        )
        {
            foreach (var assignment in ordered)
            {
                var screen = assignment.Screen;
                session.AddScreen(screen, assignment.Layer);
                await assignment.InitializeAsync(session.LifetimeToken);
                await ScreenInstances.InstantiatePrefabAsync(
                    context,
                    session,
                    assignment.Layer,
                    screen
                );
            }

            // 入場は、全部の Screen のインスタンスがそろってから届ける
            // 経緯: session-screen-layer / テスト: Cover_is_lifted_after_show_batch
            foreach (var assignment in ordered)
            {
                var screen = assignment.Screen;
                await screen.Owner.InvokeEnterAsync(
                    new ScreenEnterContext(ScreenEnterReason.Opened, false),
                    session.LifetimeToken
                );
                screen.IsEntered = true;
            }
        }

        /// <summary> 出すのに失敗した Screen を片付ける </summary>
        private static async UniTask DiscardScreensAsync(
            SessionCore session,
            ScreenAssignment[] ordered
        )
        {
            for (var i = ordered.Length - 1; i >= 0; i--)
            {
                var screen = ordered[i].Screen;
                if (screen.Layer != null)
                {
                    await CloseScreenAsync(session, screen);
                }
                else
                {
                    screen.ReleasePrefabHandle();
                    screen.Dispose();
                }
            }
        }

        private static async UniTask ExitPreviousScreensAsync(
            SessionCore session,
            ScreenAssignment[] ordered
        )
        {
            for (var i = ordered.Length - 1; i >= 0; i--)
            {
                await ExitScreenAsync(
                    session.FindScreen(ordered[i].Layer),
                    ScreenExitReason.Closed
                );
            }
        }

        private static void RemovePreviousScreens(SessionCore session, ScreenAssignment[] ordered)
        {
            for (var i = ordered.Length - 1; i >= 0; i--)
            {
                RemoveScreen(session, session.FindScreen(ordered[i].Layer));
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

        public static async UniTask CloseLayerAsync(SessionCore session, Layer layer)
        {
            session.RequireOperable("Screen を閉じる");
            session.RequireInFrontOfScene(layer);
            var screen = session.FindScreen(layer);
            if (screen == null)
            {
                return;
            }

            using (session.Context.BeginOperation("Screen を閉じる"))
            {
                await CloseScreenAsync(session, screen);
            }
        }

        /// <summary> 結果を受け取った Screen が、まだ出ていれば閉じる。操作できる時まで待つ </summary>
        public static async UniTask CloseScreenIfShownAsync(SessionCore session, ScreenCore screen)
        {
            while (screen.Layer is { } layer && session.State == SessionState.Running)
            {
                if (session.IsTop && !session.Context.IsOperating)
                {
                    await CloseLayerAsync(session, layer);
                    return;
                }

                await UniTask.Yield();
            }
        }

        private static async UniTask CloseScreenAsync(SessionCore session, ScreenCore screen)
        {
            await ExitScreenAsync(screen, ScreenExitReason.Closed);
            RemoveScreen(session, screen);
        }

        /// <summary> 退場を届ける。入場が届いていない Screen には届けない </summary>
        public static async UniTask ExitScreenAsync(ScreenCore? screen, ScreenExitReason reason)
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

        /// <summary> 出ている Screen を、一覧から外して破棄する。インスタンスも破棄する </summary>
        public static void RemoveScreen(SessionCore session, ScreenCore? screen)
        {
            if (screen == null)
            {
                return;
            }

            ScreenInstances.DestroyInstance(screen);
            session.RemoveScreen(screen);
            screen.Dispose();
        }
    }
}
