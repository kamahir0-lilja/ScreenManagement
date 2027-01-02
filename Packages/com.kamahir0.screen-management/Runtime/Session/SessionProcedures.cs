#nullable enable
using System;
using System.Collections.Generic;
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
            // 呼べるかより先に見る。StartAsync の途中で閉じることが決まった Session が、次を呼ぼうとしたときに、失敗ではなくキャンセルで終わる
            // 経緯: session-hooks-and-complete / テスト: Call_from_closing_session_with_its_token_is_canceled
            cancellationToken.ThrowIfCancellationRequested();
            var context = RequireCallable(caller);
            return await OpenAndWaitAsync(context, call, cancellationToken);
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
                return await OpenAndWaitAsync(context, call, cancellationToken);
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

        private static async UniTask<TResult> OpenAndWaitAsync<TResult>(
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
                session.Attach(
                    context,
                    below,
                    sceneLayer,
                    () => call.Completion.TrySetCanceled(session.LifetimeToken),
                    cancellationToken
                );
                session.State = SessionState.Opening;
                try
                {
                    if (below != null)
                    {
                        await ExitSessionAsync(below, ExitReason.Paused);
                    }

                    await TransitionProcedures.TransitionOutAsync(
                        context,
                        session.Owner.GetTransition() ?? context.Transition
                    );
                    session.BelowMode = session.Owner.GetBelowMode();
                    context.Push(session);
                    await BelowSessionProcedures.ReconcileAsync(context);
                    await PrepareSessionAsync(context, call);
                }
                catch
                {
                    // 利用者のフックは、別のスレッドで終わることがある
                    // 経緯: session-hooks-and-complete / テスト: Failure_on_another_thread_is_cleaned_up_on_main_thread
                    await UniTask.SwitchToMainThread(CancellationToken.None);
                    await SceneProcedures.CloseSceneAsync(session);
                    context.Remove(session);
                    session.Dispose();
                    await BelowSessionProcedures.ReconcileAsync(context);
                    // 経緯: keep-cover-after-failed-call / テスト: Cover_stays_when_scene_load_fails_over_session_showing_nothing, Cover_stays_until_lower_closes_when_both_are_canceled_during_scene_load, Cover_is_lifted_when_session_ends_after_failed_scene_load
                    await ReturnToTopAsync(context);
                    throw;
                }

                session.State = SessionState.Running;
            }

            // 始める前に、待ち始めておく。始めている間に閉じることが決まっても、その場で閉じ始めるため。遅れると、画面が一瞬だけ見える
            // 経緯: session-scene / テスト: Cover_is_not_lifted_when_session_with_scene_ends_without_waiting
            var closing = CloseWhenCompletedAsync(context, call);
            // 経緯: session-hooks-and-complete / テスト: Completing_before_start_closes_without_showing
            if (!call.IsCompleted)
            {
                StartSessionAsync(context, call).Forget();
            }

            return await closing;
        }

        /// <summary> 初期化し、シーンを用意して、入場を届ける。途中で閉じることが決まったら、残りは行わない </summary>
        // 経緯: session-hooks-and-complete / テスト: Completing_before_start_closes_without_showing
        private static async UniTask PrepareSessionAsync<TResult>(
            SessionContext context,
            SessionCall<TResult> call
        )
        {
            var session = call.Session;
            try
            {
                // 通信などで長くかかることがある。利用者のコードがトークンを見ていなくても、閉じられたら待つのをやめる
                // 経緯: session-hooks-and-complete / テスト: Session_can_be_canceled_from_another_thread_while_initializing
                await call.InitializeAsync(session.LifetimeToken)
                    .AttachExternalCancellation(session.LifetimeToken);
            }
            // 終わり方は、もう決まっている。先に Complete していたら、結果の方を届ける
            // 経緯: session-hooks-and-complete / テスト: First_of_complete_and_cancel_decides_the_end
            catch (OperationCanceledException) when (call.IsCompleted) { }

            // 経緯: session-hooks-and-complete / テスト: Initialize_ending_on_another_thread_continues_on_main_thread
            await UniTask.SwitchToMainThread(CancellationToken.None);
            if (call.IsCompleted)
            {
                return;
            }

            session.SceneName = call.GetSceneName();
            await OpenFirstSceneAsync(context, session);
            if (call.IsCompleted)
            {
                return;
            }

            await session.Owner.InvokeEnterAsync(
                new EnterContext(EnterReason.Opened, false),
                session.LifetimeToken
            );
            session.IsEntered = true;
        }

        /// <summary> Session を始める。終わっても、Session は閉じない </summary>
        private static async UniTaskVoid StartSessionAsync<TResult>(
            SessionContext context,
            SessionCall<TResult> call
        )
        {
            var session = call.Session;
            try
            {
                await session.Owner.InvokeStartAsync(session.LifetimeToken);
            }
            catch (Exception exception)
            {
                // 呼んだ側へ届ける。もう閉じることが決まっていたら、届け先が無いので、ログに出す
                // 経緯: session-hooks-and-complete / テスト: Exception_in_start_closes_session_and_restores_below, Exception_in_start_after_complete_is_logged
                if (!call.Completion.TrySetException(exception))
                {
                    ExceptionGuard.Log($"{session.Owner.Label} の StartAsync", exception);
                }

                return;
            }

            await UniTask.SwitchToMainThread(CancellationToken.None);
            session.IsReadyToShow = true;
            // 操作の途中なら、その操作が終わるときに見せる
            // 経緯: session-scene / テスト: Cover_is_lifted_when_session_with_scene_shows_no_screen
            if (!context.IsOperating)
            {
                await TransitionProcedures.TransitionInIfVisibleAsync(context);
            }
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

        /// <summary> 終わり方が決まるのを待って、閉じる </summary>
        private static async UniTask<TResult> CloseWhenCompletedAsync<TResult>(
            SessionContext context,
            SessionCall<TResult> call
        )
        {
            try
            {
                return await call.Completion.Task;
            }
            finally
            {
                // 別のスレッドでキャンセルされると、ここへはそのスレッドで来る
                // 経緯: session-screen-layer / テスト: Cancel_from_another_thread_closes_on_main_thread
                await UniTask.SwitchToMainThread(CancellationToken.None);
                await CloseSessionAsync(context, call.Session);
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
                await ExitSessionAsync(session, ExitReason.Closed);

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
                session.Dispose();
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

        /// <summary> 退場を、手前の Screen から順に、最後に Session 自身へ届ける。入場が届いていない物には届けない </summary>
        // 経緯: session-scene / テスト: Session_is_notified_when_covered_and_uncovered
        private static async UniTask ExitSessionAsync(SessionCore session, ExitReason reason)
        {
            for (var i = session.Screens.Count - 1; i >= 0; i--)
            {
                await ScreenProcedures.ExitScreenAsync(session.Screens[i].Core, reason);
            }

            if (session.IsEntered)
            {
                session.IsEntered = false;
                await ExceptionGuard.RunSafelyAsync(
                    () => session.Owner.InvokeExitAsync(new ExitContext(reason)),
                    $"{session.Owner.Label} の退場"
                );
            }
        }

        /// <summary> 最前面に戻ったことを、Session 自身に届けてから、奥の Screen から順に届ける </summary>
        // 経緯: session-scene / テスト: Session_is_notified_when_covered_and_uncovered
        private static async UniTask ResumeAsync(SessionCore session)
        {
            if (!session.IsEntered)
            {
                var context = new EnterContext(EnterReason.Resumed, session.IsSceneReloaded);
                session.IsSceneReloaded = false;
                session.IsEntered = await ExceptionGuard.RunSafelyAsync(
                    () => session.Owner.InvokeEnterAsync(context, session.LifetimeToken),
                    $"{session.Owner.Label} の入場"
                );
            }

            foreach (var owner in session.Screens)
            {
                var screen = owner.Core;
                if (screen.IsEntered)
                {
                    continue;
                }

                var context = new EnterContext(EnterReason.Resumed, screen.IsReloaded);
                screen.IsReloaded = false;
                screen.IsEntered = await ExceptionGuard.RunSafelyAsync(
                    () => screen.Owner.InvokeEnterAsync(context, session.LifetimeToken),
                    $"{screen.Label} の入場"
                );
            }
        }
    }
}
