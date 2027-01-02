#nullable enable
using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading;
using Cysharp.Threading.Tasks;
using Unity.Scripting.LifecycleManagement;

namespace Lilja.ScreenManagement
{
    /// <summary> Session を呼ぶ・閉じる手続き。背後に回ることと、最前面に戻ることも届ける </summary>
    internal static partial class SessionProcedures
    {
        /// <summary> 動いているルート </summary>
        // Resources.UnloadUnusedAssets を、async の中で直接 await すると、その流れだけが持つ物は、使われていないと見なされて
        // 消える。ルートごと、static からたどれるようにして、使っているプレハブを残す
        // 経緯: keep-used-prefabs-alive / テスト: Running_roots_are_held_until_they_end, Used_prefabs_are_reachable_from_running_roots
        // Unity 7 の既定では、再生に入るときにコードを読み直さない。前の再生のルートが残らないように、Unity に空へ戻させる。
        // 型を partial にするのは、この属性のため
        // 経緯: keep-used-prefabs-alive / テスト: Running_roots_are_cleared_between_plays
        [AutoStaticsCleanup]
        private static readonly List<SessionContext> _runningRoots = new();

        // テストが、中を読むために使う
        internal static IReadOnlyList<SessionContext> RunningRoots => _runningRoots;

        public static async UniTask<TResult> CallAsync<TResult>(
            SessionCore? caller,
            SessionCall<TResult>? call,
            CancellationToken cancellationToken
        )
        {
            ArgumentNullException.ThrowIfNull(call, "session");
            var context = RequireCallable(caller);
            return await OpenAndRunAsync(context, call, cancellationToken);
        }

        public static async UniTask<TResult> RunRootAsync<TResult>(
            SessionContext context,
            SessionCall<TResult>? call,
            CancellationToken cancellationToken
        )
        {
            ArgumentNullException.ThrowIfNull(call, "session");
            _runningRoots.Add(context);
            try
            {
                return await OpenAndRunAsync(context, call, cancellationToken);
            }
            finally
            {
                _runningRoots.Remove(context);
            }
        }

        /// <summary> Session を呼べるかを確かめる </summary>
        /// <returns> 呼ぶ先のコンテキスト </returns>
        private static SessionContext RequireCallable(SessionCore? caller)
        {
            if (caller == null)
            {
                throw new ScreenOperationException(
                    "Layer に出ていない Screen からは、Session を呼べません。"
                );
            }

            caller.RequireRunning("Session を呼ぶ");
            if (!caller.IsTop)
            {
                throw new ScreenOperationException(
                    "背後の Session からは、Session を呼べません。上に呼んだ Session が閉じてから呼んでください。"
                );
            }

            return caller.Context;
        }

        private static async UniTask<TResult> OpenAndRunAsync<TResult>(
            SessionContext context,
            SessionCall<TResult> call,
            CancellationToken cancellationToken
        )
        {
            var session = call.Session;
            if (session.State != SessionState.Created)
            {
                throw new ScreenOperationException(
                    "Session は使い捨てです。同じ実体を2回呼ぶことはできません。"
                );
            }

            cancellationToken.ThrowIfCancellationRequested();

            var below = context.Top;
            // 経緯: unify-session-layer / テスト: Canvas_order_follows_layer_number_across_sessions
            var sceneLayer = below?.FrontLayer.Next ?? default;
            // 操作を始める前に見る。重ねられる段が残っていなければ、背後の Session に何も届かないうちに断る
            // 経緯: unify-session-layer / テスト: Session_cannot_be_called_when_no_layer_number_is_left
            CanvasOrder.RequireWithinLimit(sceneLayer);

            using (context.BeginOperation("Session を呼ぶ"))
            {
                session.Attach(context, below, sceneLayer, cancellationToken);
                session.State = SessionState.Opening;
                try
                {
                    if (below != null)
                    {
                        await PauseAsync(below);
                    }

                    await TransitionProcedures.TransitionOutAsync(
                        context,
                        session.Owner.GetTransition() ?? context.Transition
                    );
                    session.BelowMode = session.Owner.GetBelowMode();
                    context.Push(session);
                    await BelowSessionProcedures.ReconcileAsync(context);
                    session.SceneName = call.GetSceneName();
                    await OpenFirstSceneAsync(context, session);
                }
                catch
                {
                    await SceneProcedures.CloseSceneAsync(session);
                    context.Remove(session);
                    session.State = SessionState.Closed;
                    session.CancelLifetime();
                    session.Detach();
                    await BelowSessionProcedures.ReconcileAsync(context);
                    // 経緯: keep-cover-after-failed-call / テスト: Cover_stays_when_scene_load_fails_over_session_showing_nothing, Cover_stays_until_lower_closes_when_both_are_canceled_during_scene_load, Cover_is_lifted_when_session_ends_after_failed_scene_load
                    await ReturnToTopAsync(context);
                    throw;
                }

                session.State = SessionState.Running;
            }

            var result = default(TResult);
            ExceptionDispatchInfo? error = null;
            try
            {
                // 利用者のコードがトークンを見ていなくても、閉じられたら待つのをやめる
                // 経緯: session-screen-layer / テスト: Cancel_closes_session_even_if_its_code_ignores_the_token
                var run = call.RunAsync(session.LifetimeToken)
                    .AttachExternalCancellation(session.LifetimeToken);

                // Screen を出さずに待ち始めたなら、ここで画面を見せる。シーンだけの Session が、隠れたままになるため。
                // 一度も待たずに終わったなら、見せない。すぐ閉じるので、画面が一瞬だけ見える
                // 経緯: session-scene / テスト: Cover_is_lifted_when_session_with_scene_shows_no_screen, Cover_is_not_lifted_when_session_with_scene_ends_without_waiting
                if (!run.Status.IsCompleted() && !context.IsOperating)
                {
                    await TransitionProcedures.TransitionInIfVisibleAsync(context);
                }

                result = await run;
            }
            catch (Exception exception)
            {
                error = ExceptionDispatchInfo.Capture(exception);
            }

            // 別のスレッドでキャンセルされると、ここへはそのスレッドで来る
            // 経緯: session-screen-layer / テスト: Cancel_from_another_thread_closes_on_main_thread
            await UniTask.SwitchToMainThread(CancellationToken.None);
            await CloseSessionAsync(context, session);

            error?.Throw();
            // 例外が無ければ、RunAsync の返した値が入っている
            return result!;
        }

        private static async UniTask OpenFirstSceneAsync(
            SessionContext context,
            SessionCore session
        )
        {
            var hasAsset = !string.IsNullOrEmpty(session.SceneName);
            List<SessionCore>? deactivating = null;
            // 画面を隠している間なら、読み込む前に、背後を非アクティブにする。カメラや音が、両方動かないようにするため
            // 経緯: session-scene / テスト: Lower_is_stopped_before_upper_scene_loads_when_covered
            if (hasAsset && context.HidingTransition != null)
            {
                deactivating = await BelowSessionProcedures.StartDeactivatingBelowAsync(context);
            }

            try
            {
                await SceneProcedures.OpenSceneAsync(context, session);
            }
            catch
            {
                // 経緯: session-scene / テスト: Failed_scene_load_under_cover_does_not_leave_lower_stopped
                if (deactivating != null)
                {
                    await BelowSessionProcedures.UndoDeactivatingBelowAsync(context, deactivating);
                }

                throw;
            }

            if (hasAsset)
            {
                await BelowSessionProcedures.StartDeactivatingBelowAsync(context);
            }
        }

        private static async UniTask CloseSessionAsync(SessionContext context, SessionCore session)
        {
            session.State = SessionState.Closing;

            // 上の Session が残っている間は、閉じない。先に閉じると、上の Session が頼る物が消える
            // 経緯: session-screen-layer / テスト: Covered_session_finishes_after_upper_closes
            while (context.Top != session || context.IsOperating)
            {
                await UniTask.Yield();
            }

            using (context.BeginOperation("Session を閉じる"))
            {
                session.CancelLifetime();

                // 退場は、画面を隠す前に届ける。隠した後では、退場の演出が見えない
                // 経緯: session-screen-layer / テスト: Cover_is_lifted_after_show_batch
                for (var i = session.Screens.Count - 1; i >= 0; i--)
                {
                    await ScreenProcedures.ExitScreenAsync(
                        session.Screens[i].Core,
                        ScreenExitReason.Closed
                    );
                }

                await ExceptionGuard.RunSafelyAsync(
                    () =>
                        TransitionProcedures.TransitionOutAsync(
                            context,
                            session.Owner.GetTransition() ?? context.Transition
                        ),
                    "画面を隠す演出"
                );
                for (var i = session.Screens.Count - 1; i >= 0; i--)
                {
                    ScreenProcedures.RemoveScreen(session, session.Screens[i].Core);
                }

                await SceneProcedures.CloseSceneAsync(session);
                // 経緯: session-scene / テスト: Preloaded_prefab_is_released_when_session_closes
                session.ReleasePreloads();
                context.Remove(session);
                session.State = SessionState.Closed;
                session.Detach();
                await BelowSessionProcedures.ReconcileAsync(context);
                await ReturnToTopAsync(context);
            }
        }

        /// <summary> 上の Session が無くなった後に、最前面に戻った Session を再開し、画面を見せる </summary>
        private static async UniTask ReturnToTopAsync(SessionContext context)
        {
            var top = context.Top;
            if (top == null)
            {
                await TransitionProcedures.TransitionInAsync(context);
            }
            // 背後の Session も閉じるなら、再開させない。すぐ閉じる Screen に、入場が届く
            // 経緯: session-screen-layer / テスト: Canceling_lower_session_closes_upper_sessions_first
            // 経緯: session-scene / テスト: Lower_canceled_during_upper_scene_load_is_not_resumed
            else if (!top.IsEnding)
            {
                // 再開の途中の画面が見えないように、見せる前に終える
                // 経緯: keep-cover-after-failed-call / テスト: Cover_is_lifted_when_scene_load_fails_over_session_showing_a_screen
                await ResumeAsync(top);
                // 見せる物が無ければ、次を呼ぶまで隠したままにする
                // 経緯: session-screen-layer / テスト: Cover_stays_while_top_session_shows_nothing
                await TransitionProcedures.TransitionInIfVisibleAsync(context);
            }
        }

        /// <summary> 背後に回ることを、手前の Screen から順に、最後に Session 自身へ届ける </summary>
        // 経緯: session-scene / テスト: Session_is_notified_when_covered_and_uncovered
        private static async UniTask PauseAsync(SessionCore session)
        {
            for (var i = session.Screens.Count - 1; i >= 0; i--)
            {
                await ScreenProcedures.ExitScreenAsync(
                    session.Screens[i].Core,
                    ScreenExitReason.Paused
                );
            }

            session.IsPausedNotified = true;
            await ExceptionGuard.RunSafelyAsync(
                session.Owner.InvokeOnPausedAsync,
                $"{session.Owner.Label} の OnPausedAsync"
            );
        }

        /// <summary> 最前面に戻ったことを、Session 自身に届けてから、奥の Screen から順に届ける </summary>
        // 経緯: session-scene / テスト: Session_is_notified_when_covered_and_uncovered
        private static async UniTask ResumeAsync(SessionCore session)
        {
            if (session.IsPausedNotified)
            {
                var isSceneReloaded = session.IsSceneReloaded;
                session.IsPausedNotified = false;
                session.IsSceneReloaded = false;
                await ExceptionGuard.RunSafelyAsync(
                    () =>
                        session.Owner.InvokeOnResumedAsync(isSceneReloaded, session.LifetimeToken),
                    $"{session.Owner.Label} の OnResumedAsync"
                );
            }

            foreach (var owner in session.Screens)
            {
                var screen = owner.Core;
                if (screen.IsEntered)
                {
                    continue;
                }

                var context = new ScreenEnterContext(ScreenEnterReason.Resumed, screen.IsReloaded);
                screen.IsReloaded = false;
                screen.IsEntered = await ExceptionGuard.RunSafelyAsync(
                    () => screen.Owner.InvokeEnterAsync(context, session.LifetimeToken),
                    $"{screen.Label} の入場"
                );
            }
        }
    }
}
