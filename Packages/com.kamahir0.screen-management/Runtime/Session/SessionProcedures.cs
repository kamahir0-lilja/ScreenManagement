using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Lilja.ScreenManagement
{
    /// <summary>
    /// Session と Screen の操作の手続き。
    /// 操作は1つずつ行う。操作の途中に別の操作が来たら、待たせずに例外にする。
    /// </summary>
    internal static partial class SessionProcedures
    {
        #region Session を呼ぶ・閉じる

        public static async UniTask<TResult> CallAsync<TArgs, TResult>(
            SessionBase<TArgs, TResult> session,
            ISessionCaller caller,
            TArgs args,
            CancellationToken cancellationToken
        )
        {
            if (session == null)
            {
                throw new ArgumentNullException(nameof(session));
            }
            if (caller is not ISessionCallerInternal callerInternal)
            {
                throw new ArgumentException(
                    "[Lilja.ScreenManagement] 呼ぶ側には、Session か Screen を渡してください。一番下の Session は、SessionRoot.RunAsync で呼びます。",
                    nameof(caller)
                );
            }

            var context =
                callerInternal.CallerContext
                ?? throw new ScreenOperationException(
                    "呼ぶ側が、まだどのコンテキストにも属していません。Layer に出ていない Screen からは呼べません。"
                );
            RequireCallable(context, callerInternal);
            return await OpenAndRunAsync(session, context, args, cancellationToken);
        }

        /// <summary>
        /// 一番下の Session（ルート）を呼ぶ。コンテキストに、何も積まれていないときだけ呼べる。
        /// </summary>
        public static async UniTask<TResult> RunRootAsync<TArgs, TResult>(
            SessionBase<TArgs, TResult> session,
            SessionContext context,
            TArgs args,
            CancellationToken cancellationToken
        )
        {
            if (session == null)
            {
                throw new ArgumentNullException(nameof(session));
            }

            // 積まれている Session の上に、外から割り込ませない。上に呼べるのは、先頭の Session と、その Screen だけ
            // 経緯: session-root / テスト: Root_cannot_be_run_on_context_with_sessions
            if (context.Top != null)
            {
                throw new ScreenOperationException(
                    "このコンテキストには、すでに Session が積まれています。上に呼ぶときは、先頭の Session か Screen から呼んでください。"
                );
            }

            return await OpenAndRunAsync(session, context, args, cancellationToken);
        }

        private static async UniTask<TResult> OpenAndRunAsync<TArgs, TResult>(
            SessionBase<TArgs, TResult> session,
            SessionContext context,
            TArgs args,
            CancellationToken cancellationToken
        )
        {
            if (session.State != SessionState.Created)
            {
                throw new ScreenOperationException(
                    "Session は使い捨てです。同じ実体を2回呼ぶことはできません。"
                );
            }

            cancellationToken.ThrowIfCancellationRequested();

            // Layer の通し番号の、この Session の最初の番号。下の Session が使っている番号の続きから始める。
            // 覆われている Session は Layer を足せないので、上の Session が開いている間、下の番号は増えない
            // 経緯: layer-serial-order / テスト: Canvas_order_follows_layer_serial_across_sessions
            var below = context.Top;
            var layerBase = below == null ? 0 : below.LayerBase + 1 + below.LayerList.Count;

            // Session のシーンにも、通し番号が1つ要る。使い切っていたら、呼べない。下を止めたり、覆ったりする前に、断る
            // 経緯: layer-serial-order / テスト: Session_cannot_be_called_when_no_layer_serial_is_left
            if (layerBase > MaxLayerSerial)
            {
                throw new ScreenOperationException(
                    $"Layer の通し番号を使い切りました。積まれている Session のシーンと Layer は、合わせて {MaxLayerSerial + 1} までです。"
                );
            }

            using (context.BeginOperation("Session を呼ぶ"))
            {
                var lower = context.Top;
                session.LayerBase = layerBase;
                session.Attach(
                    context,
                    cancellationToken,
                    lower?.LifetimeToken ?? CancellationToken.None
                );
                session.State = SessionState.Opening;
                try
                {
                    // 下の Session に退場を届けてから、覆う
                    if (lower != null)
                    {
                        await PauseAsync(lower);
                    }
                    await CoverAsync(context, session.GetTransition() ?? context.Transition);
                    context.Stack.Add(session);
                    await ReconcileAsync(context);
                    // Session のシーンを用意する。Screen のプレハブから生成した物の置き場になる
                    await OpenFirstSceneAsync(context, session);
                }
                catch
                {
                    // 開けなかった。シーンができていたら降ろし、積んでいたら外し、下を元に戻してから、原因を返す
                    await RunSafelyAsync(
                        () => CloseSceneAsync(context, session),
                        $"{session.GetType().Name} のシーンの片付け"
                    );
                    session.ReleasePreloads();
                    context.Stack.Remove(session);
                    session.State = SessionState.Closed;
                    session.CancelLifetime();
                    session.DetachLifetime();
                    await RunSafelyAsync(() => ReconcileAsync(context), "下の復元");
                    // 下の Session も閉じている途中なら、再開させない。上のシーンの読み込みを待つ間に、下がキャンセルされた場合に当たる
                    // 経緯: session-scene / テスト: Lower_canceled_during_upper_scene_load_is_not_resumed
                    if (lower != null && context.Top == lower && !lower.IsEnding)
                    {
                        await ResumeAsync(lower);
                    }
                    await UncoverSafelyAsync(context);
                    throw;
                }
                session.State = SessionState.Running;
            }

            var result = default(TResult);
            ExceptionDispatchInfo error = null;
            try
            {
                // 利用者のコードがトークンを見ていなくても、閉じられたら待つのをやめる。外すと、キャンセルしても閉じない
                // 経緯: session-screen-layer / テスト: Cancel_closes_session_even_if_its_code_ignores_the_token
                var run = session
                    .InvokeRunAsync(args, session.LifetimeToken)
                    .AttachExternalCancellation(session.LifetimeToken);

                // 中身が、最初の待ちに入った。アセットのシーンという見せる物があり、Screen を出す操作の途中でもなければ、ここで覆いを外す。
                // 外さないと、シーンだけを見せる Session は、閉じるまで覆われたままになる。
                // 中身が最初に Screen を出しているなら、その操作が終わるときに外れるので、ここでは外さない。
                // 中身が、1度も待たずに終わっているなら、外さない。外すと、すぐ閉じるために覆い直すことになり、画面が一瞬見える
                // 経緯: session-scene / テスト: Cover_is_lifted_when_session_with_scene_shows_no_screen, Cover_stays_until_first_show_ends_when_session_with_scene_shows_a_screen, Cover_is_not_lifted_when_session_with_scene_ends_without_waiting
                if (!run.Status.IsCompleted() && !context.IsOperating)
                {
                    await UncoverIfVisibleAsync(context);
                }

                result = await run;
            }
            catch (Exception exception)
            {
                error = ExceptionDispatchInfo.Capture(exception);
            }

            // 別のスレッドでキャンセルされると、ここへはそのスレッドで来る。閉じる手続きは、メインスレッドで行う
            // 経緯: session-screen-layer / テスト: Cancel_from_another_thread_closes_on_main_thread
            await UniTask.SwitchToMainThread();

            await CloseSessionAsync(context, session);

            error?.Throw();
            return result;
        }

        private static void RequireCallable(SessionContext context, ISessionCallerInternal caller)
        {
            var callerSession = caller.CallerSession;
            if (callerSession == null)
            {
                throw new ScreenOperationException(
                    "呼ぶ側が、まだどの Session にも属していません。Layer に出ていない Screen からは呼べません。"
                );
            }

            if (callerSession.State != SessionState.Running)
            {
                throw new ScreenOperationException(
                    "閉じた（または閉じている途中の）Session からは、Session を呼べません。"
                );
            }
            if (context.Top != callerSession)
            {
                throw new ScreenOperationException(
                    "覆われている Session からは、Session を呼べません。上に呼んだ Session が閉じてから呼んでください。"
                );
            }
        }

        private static async UniTask CloseSessionAsync(SessionContext context, SessionBase session)
        {
            session.State = SessionState.Closing;

            // 上に Session が残っている間は、閉じない。別の操作の途中も待つ。
            // 先に閉じると、上の Session が、破棄された Screen の結果を待ち続けることになる
            // 経緯: session-screen-layer / テスト: Covered_session_finishes_after_upper_closes
            while (context.Top != session || context.IsOperating)
            {
                await UniTask.Yield();
            }

            using (context.BeginOperation("Session を閉じる"))
            {
                session.CancelLifetime();

                try
                {
                    // 中の Screen に、手前の Layer から退場を届ける。それから覆い、覆っている間に破棄する。
                    // 退場を破棄の手続きに任せると、覆った後に届くので、退場の演出が見えなくなる
                    // 経緯: session-screen-layer / テスト: Cover_is_lifted_after_show_batch
                    for (var i = session.LayerList.Count - 1; i >= 0; i--)
                    {
                        await ExitScreenAsync(session.LayerList[i].CurrentScreen);
                    }
                    await CoverSafelyAsync(context, session.GetTransition() ?? context.Transition);
                    for (var i = session.LayerList.Count - 1; i >= 0; i--)
                    {
                        await TeardownScreenAsync(session.LayerList[i], true);
                    }

                    // 閉じるだけで残してあった Screen も、ここで破棄する
                    if (session.OwnedScreens.Count > 0)
                    {
                        var kept = new List<ScreenBase>(session.OwnedScreens);
                        session.OwnedScreens.Clear();
                        foreach (var screen in kept)
                        {
                            screen.DisposeInternal();
                        }
                    }
                }
                catch (Exception exception)
                {
                    // 片付けの途中で想定外の例外が出ても、積んだままにはしない。残すと、下の Session が先頭に戻れなくなる
                    Log("Session を閉じる手続き", exception);
                }

                // 中の Screen の物を全部破棄してから、シーンを降ろす。先読みした物も、ここで手放す
                // 経緯: session-scene / テスト: Session_scene_is_unloaded_when_session_closes, Preloaded_prefab_is_released_when_session_closes
                await RunSafelyAsync(
                    () => CloseSceneAsync(context, session),
                    $"{session.GetType().Name} のシーンを降ろす"
                );
                session.ReleasePreloads();

                context.Stack.Remove(session);
                session.State = SessionState.Closed;
                session.DetachLifetime();

                await RunSafelyAsync(() => ReconcileAsync(context), "下の復元");

                var top = context.Top;
                if (top == null)
                {
                    await UncoverSafelyAsync(context);
                }
                // 下の Session も閉じている途中なら、再開させない。再開させると、すぐ閉じる Screen に入場が届く
                // 経緯: session-screen-layer / テスト: Canceling_lower_session_closes_upper_sessions_first
                else if (!top.IsEnding)
                {
                    await ResumeAsync(top);

                    // 次に見せる物があるときだけ、覆いを外す。
                    // 見せる物を出していない Session が先頭の間は、覆ったままにする。外すと、次を呼ぶまでの間、何も無い画面が見える
                    // 経緯: session-screen-layer / テスト: Cover_stays_while_top_session_shows_nothing
                    if (HasVisibleContent(top))
                    {
                        await UncoverSafelyAsync(context);
                    }
                }
            }
        }

        #endregion

        #region Screen を出す・閉じる

        /// <summary>
        /// 走っている Session か（覆われていてもよい）を確かめる。Screen の顔ぶれを変えない操作に使う。
        /// </summary>
        public static void RequireRunning(SessionBase session, string operation)
        {
            if (session.State != SessionState.Running)
            {
                throw new ScreenOperationException(
                    session.State == SessionState.Created || session.State == SessionState.Opening
                        ? $"まだ呼ばれていない Session では、「{operation}」はできません。RunAsync の中で行ってください。"
                        : $"閉じた（または閉じている途中の）Session では、「{operation}」はできません。"
                );
            }
        }

        public static void RequireOperable(SessionBase session, string operation)
        {
            switch (session.State)
            {
                case SessionState.Running:
                    break;
                case SessionState.Created:
                case SessionState.Opening:
                    throw new ScreenOperationException(
                        $"まだ呼ばれていない Session では、「{operation}」はできません。RunAsync の中で行ってください。"
                    );
                default:
                    throw new ScreenOperationException(
                        $"閉じた（または閉じている途中の）Session では、「{operation}」はできません。"
                    );
            }

            // 覆われている間は、顔ぶれを変えさせない。緩めると、上の Session を呼んで待っている Screen が、待っている間に破棄されうる
            // 経緯: session-screen-layer / テスト: Covered_session_rejects_operations
            if (!session.IsTop)
            {
                throw new ScreenOperationException(
                    $"覆われている Session では、「{operation}」はできません。上に呼んだ Session が閉じてから行ってください。"
                );
            }
        }

        public static async UniTask ShowAsync(
            SessionBase session,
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
                // 出せなかった。それでも、見せる物（アセットのシーンや、前から出ている Screen の物）があるなら、覆いを外す。
                // 外さないと、中身が失敗を受け止めて続けたときに、次に出し終えるまで、画面が覆われたままになる
                // 経緯: session-scene / テスト: Cover_is_lifted_when_first_show_of_session_with_scene_fails
                UncoverLaterAsync(session).Forget();
                throw;
            }
        }

        /// <summary>
        /// 出すのに失敗した後、中身がまだ続いていたら、覆いを外す。
        /// </summary>
        private static async UniTaskVoid UncoverLaterAsync(SessionBase session)
        {
            var context = session?.Context;
            if (context == null || context.Cover == null)
            {
                return;
            }

            // 中身が失敗を受け止めて続けるかどうかは、失敗した時点では分からない。次のフレームまで待って、確かめる。
            // 待たずに外すと、受け止めずに終わる Session で、覆いを外した直後に、閉じるために覆い直すことになる
            // 経緯: session-scene / テスト: Cover_is_not_lifted_when_first_show_fails_and_session_ends
            await UniTask.Yield();

            // 中身が次の操作を始めていたら、その操作に任せる。操作の外で外すので、外している途中に中身が覆おうとしたら、覆う側が待つ
            if (context.IsOperating || context.Top != session)
            {
                return;
            }

            await UncoverIfVisibleAsync(context);
        }

        private static async UniTask ShowCoreAsync(
            SessionBase session,
            ScreenAssignment[] assignments,
            ITransition transition
        )
        {
            if (assignments == null)
            {
                throw new ArgumentNullException(nameof(assignments));
            }
            RequireOperable(session, "Screen を出す");
            ValidateAssignments(session, assignments);
            if (assignments.Length == 0)
            {
                return;
            }

            // 渡された順に関係なく、奥の Layer から扱う。手前の Screen の物が、奥の Screen の物に頼れるようにするため
            // 経緯: session-screen-layer / テスト: Batch_is_loaded_from_back_layer_regardless_of_argument_order
            var ordered = (ScreenAssignment[])assignments.Clone();
            Array.Sort(ordered, (x, y) => x.Layer.Index.CompareTo(y.Layer.Index));

            var context = session.Context;
            using (context.BeginOperation("Screen を出す"))
            {
                var token = session.LifetimeToken;

                // 閉じるだけで残してあった Screen は、この操作が失敗しても破棄しない。寿命は、Session を書く人が決める
                // 経緯: session-screen-layer / テスト: Kept_screen_survives_failed_batch
                var kept = new HashSet<ScreenBase>();
                var showsPrefab = false;
                foreach (var assignment in ordered)
                {
                    if (session.OwnedScreens.Contains(assignment.Screen))
                    {
                        kept.Add(assignment.Screen);
                    }

                    // Layer に載る前に失敗して破棄されても、結果を待っている側の続きを、この操作の後に走らせる
                    // 経緯: session-screen-layer / テスト: Wait_started_before_show_resumes_after_operation_when_show_fails
                    assignment.Screen.NoteContext(context);

                    if (assignment.Screen.GetPrefabKey() != null)
                    {
                        showsPrefab = true;
                    }
                }

                // 降ろしたままになっている（戻るときに、シーンを作り直せなかった）なら、出す前に、もう一度用意する。
                // 用意しないと、生成した物が Session のシーンの外に出て、止める対象にも、入力を切る対象にもならない
                // 経緯: session-scene / テスト: Scene_is_reopened_on_next_show_after_failed_restore
                if (session.SceneState == SessionSceneState.Unloaded)
                {
                    try
                    {
                        await ReopenSessionAsync(context, session);
                    }
                    catch
                    {
                        DiscardUnshown(session, ordered, kept);
                        throw;
                    }
                }

                // アセットを先に読んでおく。入れ替えのときに、何も出ていない時間を短くするため
                await PreloadAllAsync(context, session, ordered, kept, token);

                // 出ていく Screen に、手前から退場を届ける。覆う演出があれば覆い、それから破棄する
                for (var i = ordered.Length - 1; i >= 0; i--)
                {
                    var previous = ordered[i].Layer.CurrentScreen;
                    if (previous != ordered[i].Screen)
                    {
                        await ExitScreenAsync(previous);
                    }
                }
                var coveredHere = false;
                if (transition != null && context.Cover == null)
                {
                    try
                    {
                        await CoverAsync(context, transition);
                    }
                    catch
                    {
                        // 覆えなかった。退場を届けた Screen は、閉じる。残すと、退場したままの Screen が、Layer に載り続ける
                        // 経緯: session-scene / テスト: Failed_cover_closes_the_screen_being_replaced
                        for (var i = ordered.Length - 1; i >= 0; i--)
                        {
                            var layer = ordered[i].Layer;
                            if (layer.CurrentScreen != ordered[i].Screen)
                            {
                                await TeardownScreenAsync(layer, ordered[i].DisposePrevious);
                            }
                        }

                        // 出そうとした Screen を片付けて、先に取ったアセットへの参照を手放す
                        // 経緯: session-scene / テスト: Failed_cover_releases_acquired_assets
                        DiscardUnshown(session, ordered, kept);
                        throw;
                    }

                    coveredHere = true;
                }
                for (var i = ordered.Length - 1; i >= 0; i--)
                {
                    var layer = ordered[i].Layer;
                    if (layer.CurrentScreen != ordered[i].Screen)
                    {
                        await TeardownScreenAsync(layer, ordered[i].DisposePrevious);
                    }
                }

                List<SessionBase> stoppedEarly = null;
                // プレハブを持つ Screen を出さないなら、先に止めない。見せる物が無いのに、下が消える
                // 経緯: session-screen-layer / テスト: Lower_stays_active_when_first_screen_under_cover_has_no_view
                if (!session.CoversBelow && context.Cover != null && showsPrefab)
                {
                    // 画面を覆っている間に出すときは、プレハブから生成する前に、下を止める。
                    // 出し終えてから止めると、上と下の物（カメラや音の受け口）が、しばらく両方動く
                    // 経緯: session-screen-layer / テスト: Lower_is_stopped_before_upper_view_loads_when_covered
                    stoppedEarly = MarkCoversBelow(context, session);
                    await RunSafelyAsync(() => ReconcileAsync(context), "下を止める");
                }

                var opened = new List<ScreenBase>(ordered.Length);
                try
                {
                    // 奥の Layer から順に、初期化して、プレハブから生成する。入場は、ここではまだ届けない。
                    // 生成と入場を1つのループにまとめると、ほかの Layer の物が無いうちに入場が届く
                    // 経緯: session-screen-layer / テスト: Cover_is_lifted_after_show_batch
                    foreach (var assignment in ordered)
                    {
                        var screen = assignment.Screen;
                        if (assignment.Layer.CurrentScreen == screen)
                        {
                            // すでにこの Layer に出ている
                            continue;
                        }

                        screen.AttachTo(assignment.Layer);
                        session.OwnedScreens.Add(screen);
                        opened.Add(screen);
                        screen.ResetResult();

                        if (!screen.IsInitialized)
                        {
                            await assignment.Initialize(token);
                            screen.IsInitialized = true;
                        }
                        await LoadPrefabAsync(context, screen, token);
                    }

                    // 全部の Screen の物が揃ってから、入場を届ける
                    foreach (var screen in opened)
                    {
                        await screen.InvokeEnterAsync(
                            new ScreenEnterContext(ScreenEnterReason.Opened, false),
                            token
                        );
                        screen.IsEntered = true;
                    }
                }
                catch
                {
                    // 出すのに失敗した。この操作で出そうとした Screen は、全部片付ける。
                    // 初めて出そうとした Screen は破棄し、残してあった Screen は閉じた状態に戻す
                    for (var i = opened.Count - 1; i >= 0; i--)
                    {
                        var screen = opened[i];
                        if (screen.Slot != null)
                        {
                            // 経緯: session-screen-layer / テスト: Kept_screen_survives_view_load_failure_in_batch
                            await CloseScreenAsync(screen.Slot, !kept.Contains(screen));
                        }
                    }
                    DiscardUnshown(session, ordered, kept);

                    // 先に下を止めたのに、何も出せなかった。止めたままにすると、覆いを外した後、何も出ていない画面になる
                    // 経緯: session-screen-layer / テスト: Failed_first_show_under_cover_does_not_leave_lower_stopped
                    if (stoppedEarly != null && !HasVisibleContent(session))
                    {
                        await RestoreStoppedEarlyAsync(context, stoppedEarly);
                    }

                    // この操作で覆った分は、外す。外さないと、次に出し終えるまで、画面が覆われたままになる
                    // 経緯: session-screen-layer / テスト: Failed_show_with_transition_lifts_the_cover
                    if (coveredHere)
                    {
                        await UncoverSafelyAsync(context);
                    }
                    throw;
                }

                if (!session.CoversBelow && HasVisibleContent(session))
                {
                    // 見せる物が出たので、下を止める（止める、を選んでいる場合）
                    MarkCoversBelow(context, session);
                    await RunSafelyAsync(() => ReconcileAsync(context), "下を止める");
                }
                await UncoverSafelyAsync(context);
            }
        }

        /// <summary>
        /// 見せる物が出る前に先に止めた下を、元に戻す。
        /// </summary>
        private static async UniTask RestoreStoppedEarlyAsync(
            SessionContext context,
            List<SessionBase> stoppedEarly
        )
        {
            foreach (var stopped in stoppedEarly)
            {
                stopped.CoversBelow = false;
            }
            await RunSafelyAsync(() => ReconcileAsync(context), "下を戻す");
        }

        /// <summary>
        /// 出そうとしている全部の Screen のアセットを、並べて先に読む。
        /// 1つでも失敗したら、全部の読み込みが終わるのを待ってから、出そうとした Screen を片付けて、原因を返す。
        /// 片付けないと、先読みできた分のアセットへの参照を持ったままになり、Screen も破棄されない
        /// </summary>
        // 経緯: session-screen-layer / テスト: Preload_failure_disposes_screens_and_releases_preloaded_assets
        private static async UniTask PreloadAllAsync(
            SessionContext context,
            SessionBase session,
            ScreenAssignment[] ordered,
            HashSet<ScreenBase> kept,
            CancellationToken cancellationToken
        )
        {
            ExceptionDispatchInfo failure = null;

            async UniTask PreloadOneAsync(ScreenBase screen)
            {
                try
                {
                    await AcquirePrefabAsync(context, screen, cancellationToken);
                }
                catch (Exception exception)
                {
                    failure ??= ExceptionDispatchInfo.Capture(exception);
                }
            }

            var preloads = new List<UniTask>(ordered.Length);
            foreach (var assignment in ordered)
            {
                preloads.Add(PreloadOneAsync(assignment.Screen));
            }
            await UniTask.WhenAll(preloads);

            if (failure == null)
            {
                return;
            }
            DiscardUnshown(session, ordered, kept);
            failure.Throw();
        }

        /// <summary>
        /// 出そうとして、まだ Layer に載っていない Screen を片付ける。先読みしたアセットを手放し、Screen を破棄する。
        /// 閉じるだけで残してあった Screen は、アセットを手放すだけで、破棄しない。
        /// </summary>
        private static void DiscardUnshown(
            SessionBase session,
            ScreenAssignment[] ordered,
            HashSet<ScreenBase> kept
        )
        {
            foreach (var assignment in ordered)
            {
                var screen = assignment.Screen;
                if (screen.Slot != null || screen.IsDisposed)
                {
                    continue;
                }

                // 先に取ったアセットへの参照を手放す
                screen.ReleasePrefabReference();
                if (kept.Contains(screen))
                {
                    continue;
                }
                session.OwnedScreens.Remove(screen);
                screen.DisposeInternal();
            }
        }

        private static void ValidateAssignments(SessionBase session, ScreenAssignment[] assignments)
        {
            for (var i = 0; i < assignments.Length; i++)
            {
                var layer = assignments[i].Layer;
                var screen = assignments[i].Screen;
                if (layer == null || screen == null)
                {
                    throw new ArgumentException(
                        "[Lilja.ScreenManagement] 割り当てが空です。SessionLayer.With で作ってください。"
                    );
                }
                if (layer.Owner != session)
                {
                    throw new ScreenOperationException("別の Session の Layer には、出せません。");
                }
                if (screen.IsDisposed)
                {
                    throw new ScreenOperationException(
                        $"破棄済みの Screen（{screen.GetType().Name}）は、出せません。"
                    );
                }
                if (screen.Slot != null && screen.Slot != layer)
                {
                    throw new ScreenOperationException(
                        $"{screen.GetType().Name} は、すでに別の Layer に出ています。先に閉じてください。"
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

        public static async UniTask CloseLayerAsync(ScreenLayer layer, bool dispose)
        {
            var session = layer.Owner;
            RequireOperable(session, "Screen を閉じる");
            if (layer.CurrentScreen == null)
            {
                return;
            }

            using (session.Context.BeginOperation("Screen を閉じる"))
            {
                await CloseScreenAsync(layer, dispose);
            }
        }

        /// <summary>
        /// 結果を受け取った後の後片付け。その Screen がまだその Layer に出ていれば、閉じて破棄する。
        /// Session が閉じ始めていれば、Session を閉じる手続きに任せる。
        /// </summary>
        public static async UniTask CloseScreenIfShownAsync(ScreenLayer layer, ScreenBase screen)
        {
            var session = layer.Owner;
            var context = session.Context;

            while (true)
            {
                if (layer.CurrentScreen != screen || session.State != SessionState.Running)
                {
                    return;
                }
                if (session.IsTop && !context.IsOperating)
                {
                    break;
                }
                // 覆われている間と、別の操作の途中は、終わるまで待つ
                await UniTask.Yield();
            }

            using (context.BeginOperation("Screen を閉じる"))
            {
                await CloseScreenAsync(layer, true);
            }
        }

        /// <summary>
        /// Layer に載っている Screen を閉じる。退場、プレハブから生成した物の破棄、（破棄するなら）Screen の破棄の順。
        /// 途中のフックが例外を投げても、ログに出して最後まで続ける。
        /// </summary>
        private static async UniTask CloseScreenAsync(ScreenLayer layer, bool dispose)
        {
            await ExitScreenAsync(layer.CurrentScreen);
            await TeardownScreenAsync(layer, dispose);
        }

        /// <summary>
        /// 閉じる Screen に退場を届ける。入場が届いていない（覆われて一時停止している）Screen には届けない。
        /// </summary>
        private static async UniTask ExitScreenAsync(ScreenBase screen)
        {
            if (screen == null || !screen.IsEntered)
            {
                return;
            }

            screen.IsEntered = false;
            try
            {
                await screen.InvokeExitAsync(
                    new ScreenExitContext(ScreenExitReason.Closed),
                    CancellationToken.None
                );
            }
            catch (Exception exception)
            {
                Log($"{screen.GetType().Name} の退場", exception);
            }
        }

        /// <summary>
        /// Layer に載っている Screen の、プレハブから生成した物を破棄し、Layer から外す。破棄するなら、Screen も破棄する。
        /// </summary>
        private static async UniTask TeardownScreenAsync(ScreenLayer layer, bool dispose)
        {
            var screen = layer.CurrentScreen;
            if (screen == null)
            {
                return;
            }

            screen.IsEntered = false;
            UnloadPrefab(screen, false);
            screen.Detach();

            if (dispose)
            {
                layer.Owner.OwnedScreens.Remove(screen);
                screen.DisposeInternal();
            }
        }

        #endregion

        #region 一時停止と再開

        /// <summary>
        /// 覆われる Session の全 Screen に、退場を届ける。手前の Layer から。
        /// </summary>
        private static async UniTask PauseAsync(SessionBase session)
        {
            for (var i = session.LayerList.Count - 1; i >= 0; i--)
            {
                var screen = session.LayerList[i].CurrentScreen;
                if (screen == null || !screen.IsEntered)
                {
                    continue;
                }

                screen.IsEntered = false;
                try
                {
                    await screen.InvokeExitAsync(
                        new ScreenExitContext(ScreenExitReason.Paused),
                        CancellationToken.None
                    );
                }
                catch (Exception exception)
                {
                    Log($"{screen.GetType().Name} の一時停止", exception);
                }
            }

            // 中の Screen に届けてから、Session 自身に届ける。内側から先に止める
            // 経緯: session-scene / テスト: Session_is_notified_when_covered_and_uncovered
            if (!session.IsCoveredNotified)
            {
                session.IsCoveredNotified = true;
                try
                {
                    await session.InvokeOnCoveredAsync();
                }
                catch (Exception exception)
                {
                    Log($"{session.GetType().Name} の、覆われた通知", exception);
                }
            }
        }

        /// <summary>
        /// 先頭に戻った Session の全 Screen に、入場を届ける。奥の Layer から。
        /// </summary>
        private static async UniTask ResumeAsync(SessionBase session)
        {
            // Session 自身に届けてから、中の Screen に届ける。外側から先に動かす
            // 経緯: session-scene / テスト: Session_is_notified_when_covered_and_uncovered
            if (session.IsCoveredNotified)
            {
                session.IsCoveredNotified = false;
                var sceneReloaded = session.IsSceneReloaded;
                session.IsSceneReloaded = false;
                try
                {
                    await session.InvokeOnUncoveredAsync(sceneReloaded, session.LifetimeToken);
                }
                catch (Exception exception)
                {
                    Log($"{session.GetType().Name} の、戻った通知", exception);
                }
            }

            foreach (var layer in session.LayerList)
            {
                var screen = layer.CurrentScreen;
                if (screen == null || screen.IsEntered)
                {
                    continue;
                }

                var reloaded = screen.IsReloaded;
                screen.IsReloaded = false;
                try
                {
                    await screen.InvokeEnterAsync(
                        new ScreenEnterContext(ScreenEnterReason.Resumed, reloaded),
                        session.LifetimeToken
                    );
                    screen.IsEntered = true;
                }
                catch (Exception exception)
                {
                    Log($"{screen.GetType().Name} の再開", exception);
                }
            }
        }

        #endregion

        #region 演出

        private static async UniTask CoverAsync(SessionContext context, ITransition transition)
        {
            if (transition == null || context.Cover != null)
            {
                return;
            }

            // 覆いを外している途中なら、外し終わるのを待つ。
            // Session を呼んだときの覆いは、操作の外で外すので、外している途中に、中身が次の操作を始めることがある
            // 経緯: session-scene / テスト: Cover_waits_until_uncover_finishes
            while (context.Uncovering != null)
            {
                await context.Uncovering.Task;
            }

            await transition.OutAsync(CancellationToken.None);
            context.Cover = transition;
        }

        private static UniTask CoverSafelyAsync(SessionContext context, ITransition transition)
        {
            return RunSafelyAsync(() => CoverAsync(context, transition), "画面を覆う演出");
        }

        private static async UniTask UncoverSafelyAsync(SessionContext context)
        {
            var transition = context.Cover;
            if (transition == null)
            {
                return;
            }
            context.Cover = null;
            var uncovering = new UniTaskCompletionSource();
            context.Uncovering = uncovering;
            await RunSafelyAsync(
                () => transition.InAsync(CancellationToken.None),
                "画面の覆いを外す演出"
            );
            context.Uncovering = null;
            uncovering.TrySetResult();
        }

        /// <summary>
        /// 先頭の Session に見せる物があれば、覆いを外す。
        /// 見せる物を出していない Session が先頭の間は、覆ったままにする。外すと、次を出すまでの間、何も無い画面が見える。
        /// </summary>
        private static UniTask UncoverIfVisibleAsync(SessionContext context)
        {
            var top = context.Top;
            if (context.Cover == null || top == null || top.IsEnding || !HasVisibleContent(top))
            {
                return UniTask.CompletedTask;
            }

            return UncoverSafelyAsync(context);
        }

        #endregion

        #region 共通

        private static async UniTask RunSafelyAsync(Func<UniTask> action, string what)
        {
            try
            {
                await action();
            }
            catch (Exception exception)
            {
                Log(what, exception);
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
                new Exception(
                    $"[Lilja.ScreenManagement] {what}の途中で例外が発生しました。処理は続けます。",
                    exception
                )
            );
        }

        #endregion
    }
}
