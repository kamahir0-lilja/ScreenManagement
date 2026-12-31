using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Lilja.ScreenManagement
{
    /// <summary> Session と Screen の操作の手続き。操作は1つずつ行う </summary>
    internal static partial class SessionProcedures
    {
        #region Session を呼ぶ・閉じる

        public static async UniTask<TResult> CallAsync<TResult>(
            SessionCore caller,
            SessionCall<TResult> call,
            CancellationToken cancellationToken
        )
        {
            ArgumentNullException.ThrowIfNull(call, "session");
            RequireCallable(caller);
            return await OpenAndRunAsync(caller.Context, call, cancellationToken);
        }

        public static async UniTask<TResult> RunRootAsync<TResult>(
            SessionContext context,
            SessionCall<TResult> call,
            CancellationToken cancellationToken
        )
        {
            ArgumentNullException.ThrowIfNull(call, "session");
            return await OpenAndRunAsync(context, call, cancellationToken);
        }

        private static void RequireCallable(SessionCore caller)
        {
            if (caller == null)
            {
                throw new ScreenOperationException(
                    "Layer に出ていない Screen からは、Session を呼べません。"
                );
            }

            RequireRunning(caller, "Session を呼ぶ");
            if (!caller.IsTop)
            {
                throw new ScreenOperationException(
                    "背後の Session からは、Session を呼べません。上に呼んだ Session が閉じてから呼んでください。"
                );
            }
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

            // 背後の Session が使っている通し番号の、続きから始める
            // 経緯: layer-serial-order / テスト: Canvas_order_follows_layer_serial_across_sessions
            var below = context.Top;
            var firstSerial = below == null ? 0 : below.FirstSerial + 1 + below.Layers.Count;
            // 経緯: layer-serial-order / テスト: Session_cannot_be_called_when_no_layer_serial_is_left
            RequireSerial(firstSerial);

            using (context.BeginOperation("Session を呼ぶ"))
            {
                session.Attach(context, below, firstSerial, cancellationToken);
                session.State = SessionState.Opening;
                try
                {
                    if (below != null)
                    {
                        await PauseAsync(below);
                    }

                    await TransitionOutAsync(
                        context,
                        session.Owner.GetTransition() ?? context.Transition
                    );
                    session.BelowMode = session.Owner.GetBelowMode();
                    context.Push(session);
                    await ReconcileAsync(context);
                    session.SceneName = call.GetSceneName();
                    await OpenFirstSceneAsync(context, session);
                }
                catch
                {
                    await CloseSceneAsync(session);
                    context.Remove(session);
                    session.State = SessionState.Closed;
                    session.CancelLifetime();
                    session.Detach();
                    await ReconcileAsync(context);
                    // シーンの読み込みを待つ間に、背後の Session もキャンセルされていたら、再開させない
                    // 経緯: session-scene / テスト: Lower_canceled_during_upper_scene_load_is_not_resumed
                    if (below != null && !below.IsEnding)
                    {
                        await ResumeAsync(below);
                    }

                    await TransitionInAsync(context);
                    throw;
                }

                session.State = SessionState.Running;
            }

            var result = default(TResult);
            ExceptionDispatchInfo error = null;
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
                    await TransitionInIfVisibleAsync(context);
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
            return result;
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
                for (var i = session.Layers.Count - 1; i >= 0; i--)
                {
                    await ExitScreenAsync(session.Layers[i].Screen, ScreenExitReason.Closed);
                }

                await RunSafelyAsync(
                    () =>
                        TransitionOutAsync(
                            context,
                            session.Owner.GetTransition() ?? context.Transition
                        ),
                    "画面を隠す演出"
                );
                for (var i = session.Layers.Count - 1; i >= 0; i--)
                {
                    RemoveScreen(session.Layers[i], true);
                }

                // 閉じて残してあった Screen も、ここで破棄する
                foreach (var screen in new List<ScreenCore>(session.OwnedScreens))
                {
                    screen.Dispose();
                }

                session.OwnedScreens.Clear();
                await CloseSceneAsync(session);
                // 経緯: session-scene / テスト: Preloaded_prefab_is_released_when_session_closes
                session.ReleasePreloads();
                context.Remove(session);
                session.State = SessionState.Closed;
                session.Detach();
                await ReconcileAsync(context);

                var top = context.Top;
                if (top == null)
                {
                    await TransitionInAsync(context);
                }
                // 背後の Session も閉じるなら、再開させない。すぐ閉じる Screen に、入場が届く
                // 経緯: session-screen-layer / テスト: Canceling_lower_session_closes_upper_sessions_first
                else if (!top.IsEnding)
                {
                    await ResumeAsync(top);
                    // 見せる物が無ければ、次を呼ぶまで隠したままにする
                    // 経緯: session-screen-layer / テスト: Cover_stays_while_top_session_shows_nothing
                    await TransitionInIfVisibleAsync(context);
                }
            }
        }

        #endregion

        #region Screen を出す・閉じる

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
                TransitionInLaterAsync(session).Forget();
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
            RequireOperable(session, "Screen を出す");
            ValidateAssignments(session, assignments);
            if (assignments.Length == 0)
            {
                return;
            }

            // 渡された順に関係なく、奥の Layer から扱う。手前の Screen が、奥の Screen に頼れるようにするため
            // 経緯: session-screen-layer / テスト: Batch_is_loaded_from_back_layer_regardless_of_argument_order
            var ordered = (ScreenAssignment[])assignments.Clone();
            Array.Sort(ordered, (x, y) => x.Layer.Index.CompareTo(y.Layer.Index));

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
                        await TransitionOutAsync(context, transition);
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
                        deactivating = await StartDeactivatingBelowAsync(context);
                    }

                    await OpenScreensAsync(session, ordered, opened);
                }
                catch
                {
                    await DiscardScreensAsync(ordered, opened, kept);
                    // 経緯: session-screen-layer / テスト: Failed_first_show_under_cover_does_not_leave_lower_stopped
                    if (deactivating != null && !session.HasVisibleContent)
                    {
                        await UndoDeactivatingBelowAsync(context, deactivating);
                    }

                    // 経緯: session-screen-layer / テスト: Failed_show_with_transition_lifts_the_cover
                    if (!wasHidden)
                    {
                        await TransitionInAsync(context);
                    }

                    throw;
                }

                if (session.HasVisibleContent)
                {
                    await StartDeactivatingBelowAsync(context);
                }

                await TransitionInAsync(context);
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
                await RestoreSessionAsync(session);
            }

            var acquiring = new UniTask<Exception>[ordered.Length];
            for (var i = 0; i < ordered.Length; i++)
            {
                acquiring[i] = TryAcquirePrefabAsync(session, ordered[i].Screen);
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

                await InstantiatePrefabAsync(screen);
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

        public static async UniTask CloseLayerAsync(ScreenLayer layer, bool dispose)
        {
            RequireOperable(layer.Session, "Screen を閉じる");
            if (layer.Screen == null)
            {
                return;
            }

            using (layer.Session.Context.BeginOperation("Screen を閉じる"))
            {
                await CloseScreenAsync(layer, dispose);
            }
        }

        /// <summary> 結果を受け取った Screen が、まだ出ていれば閉じる。操作できる時まで待つ </summary>
        public static async UniTask CloseScreenIfShownAsync(ScreenLayer layer, ScreenCore screen)
        {
            var session = layer.Session;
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

        private static async UniTask CloseScreenAsync(ScreenLayer layer, bool dispose)
        {
            await ExitScreenAsync(layer.Screen, ScreenExitReason.Closed);
            RemoveScreen(layer, dispose);
        }

        /// <summary> 退場を届ける。入場が届いていない Screen には届けない </summary>
        private static async UniTask ExitScreenAsync(ScreenCore screen, ScreenExitReason reason)
        {
            if (screen == null || !screen.IsEntered)
            {
                return;
            }

            screen.IsEntered = false;
            await RunSafelyAsync(
                () => screen.Owner.InvokeExitAsync(new ScreenExitContext(reason)),
                $"{screen.Label} の退場"
            );
        }

        /// <summary> インスタンスを破棄して、Layer から外す </summary>
        private static void RemoveScreen(ScreenLayer layer, bool dispose)
        {
            var screen = layer.Screen;
            if (screen == null)
            {
                return;
            }

            DestroyInstance(screen);
            screen.IsInstanceUnloaded = false;
            screen.IsReloaded = false;
            screen.Detach();
            if (dispose)
            {
                layer.Session.OwnedScreens.Remove(screen);
                screen.Dispose();
            }
        }

        #endregion

        #region 背後に回る・最前面に戻る

        /// <summary> 背後に回ることを、手前の Screen から順に、最後に Session 自身へ届ける </summary>
        // 経緯: session-scene / テスト: Session_is_notified_when_covered_and_uncovered
        private static async UniTask PauseAsync(SessionCore session)
        {
            for (var i = session.Layers.Count - 1; i >= 0; i--)
            {
                await ExitScreenAsync(session.Layers[i].Screen, ScreenExitReason.Paused);
            }

            session.IsPausedNotified = true;
            await RunSafelyAsync(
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
                await RunSafelyAsync(
                    () =>
                        session.Owner.InvokeOnResumedAsync(isSceneReloaded, session.LifetimeToken),
                    $"{session.Owner.Label} の OnResumedAsync"
                );
            }

            // 待っている間に Layer が足されても続けられるように、番号で回す
            for (var i = 0; i < session.Layers.Count; i++)
            {
                var screen = session.Layers[i].Screen;
                if (screen == null || screen.IsEntered)
                {
                    continue;
                }

                var context = new ScreenEnterContext(ScreenEnterReason.Resumed, screen.IsReloaded);
                screen.IsReloaded = false;
                screen.IsEntered = await RunSafelyAsync(
                    () => screen.Owner.InvokeEnterAsync(context, session.LifetimeToken),
                    $"{screen.Label} の入場"
                );
            }
        }

        #endregion

        #region 画面を隠す演出

        private static async UniTask TransitionOutAsync(
            SessionContext context,
            ITransition transition
        )
        {
            if (transition == null || context.HidingTransition != null)
            {
                return;
            }

            // 画面を見せる演出は、操作の外でも走る。途中なら、終わるのを待つ
            // 経緯: session-scene / テスト: Cover_waits_until_uncover_finishes
            if (context.TransitioningIn != null)
            {
                await context.TransitioningIn.Task;
            }

            await transition.OutAsync(CancellationToken.None);
            context.HidingTransition = transition;
        }

        private static async UniTask TransitionInAsync(SessionContext context)
        {
            var transition = context.HidingTransition;
            if (transition == null)
            {
                return;
            }

            var transitioningIn = new UniTaskCompletionSource();
            context.HidingTransition = null;
            context.TransitioningIn = transitioningIn;
            await RunSafelyAsync(
                () => transition.InAsync(CancellationToken.None),
                "画面を見せる演出"
            );
            context.TransitioningIn = null;
            transitioningIn.TrySetResult();
        }

        /// <summary> 最前面の Session に見せる物があれば、画面を見せる </summary>
        private static UniTask TransitionInIfVisibleAsync(SessionContext context)
        {
            var top = context.Top;
            return top != null && !top.IsEnding && top.HasVisibleContent
                ? TransitionInAsync(context)
                : UniTask.CompletedTask;
        }

        /// <summary> Screen を出すのに失敗した後、Session が続いていたら、画面を見せる </summary>
        private static async UniTaskVoid TransitionInLaterAsync(SessionCore session)
        {
            // 続くかどうかは、次のフレームまで分からない。待たずに見せると、すぐ閉じる Session の画面が一瞬見える
            // 経緯: session-scene / テスト: Cover_is_not_lifted_when_first_show_fails_and_session_ends
            await UniTask.Yield();
            var context = session.Context;
            if (context != null && context.Top == session && !context.IsOperating)
            {
                await TransitionInIfVisibleAsync(context);
            }
        }

        #endregion

        #region 検査

        /// <summary> Session が走っているかを確かめる。背後にいてもよい </summary>
        public static void RequireRunning(SessionCore session, string operation)
        {
            if (session.State == SessionState.Running)
            {
                return;
            }

            var isBefore =
                session.State == SessionState.Created || session.State == SessionState.Opening;
            throw new ScreenOperationException(
                isBefore
                    ? $"まだ呼ばれていない Session では、「{operation}」はできません。RunAsync の中で行ってください。"
                    : $"閉じた（または閉じている途中の）Session では、「{operation}」はできません。"
            );
        }

        /// <summary> Session が走っていて、最前面にいるかを確かめる </summary>
        // 経緯: session-screen-layer / テスト: Covered_session_rejects_operations
        public static void RequireOperable(SessionCore session, string operation)
        {
            RequireRunning(session, operation);
            if (!session.IsTop)
            {
                throw new ScreenOperationException(
                    $"背後の Session では、「{operation}」はできません。上に呼んだ Session が閉じてから行ってください。"
                );
            }
        }

        public static void RequireSerial(int serial)
        {
            if (serial > MaxSerial)
            {
                throw new ScreenOperationException(
                    $"描画の順を使い切りました。スタックにある Session のシーンと Layer は、合わせて {MaxSerial + 1} までです。"
                );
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

                if (layer.Session != session)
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

        #endregion

        #region 例外を外へ出さずに続ける

        internal static void CancelSafely(CancellationTokenSource source, string what)
        {
            try
            {
                source?.Cancel();
            }
            catch (Exception exception)
            {
                Log(what, exception);
            }
        }

        /// <returns> 例外なく終わったか </returns>
        private static async UniTask<bool> RunSafelyAsync(Func<UniTask> action, string what)
        {
            try
            {
                await action();
                return true;
            }
            catch (Exception exception)
            {
                Log(what, exception);
                return false;
            }
        }

        internal static void Log(string what, Exception exception)
        {
            // 閉じられたことによるキャンセルは、失敗ではない
            if (exception is OperationCanceledException)
            {
                return;
            }

            Debug.LogException(
                new InvalidOperationException(
                    $"[Lilja.ScreenManagement] {what}の途中で例外が発生しました。処理は続けます。",
                    exception
                )
            );
        }

        #endregion
    }
}
