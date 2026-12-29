using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine.SceneManagement;

namespace Lilja.ScreenManagement
{
    public static partial class Procedures
    {
        /// <summary>
        /// GameScreenGroup（画面グループ）に関する手続きモジュール。
        /// </summary>
        internal static class Group
        {
            /// <summary>
            /// 画面グループを起動し、初期画面を表示してグループの寿命が終了するまで非同期待機します。
            /// </summary>
            public static GameScreenGroupHandle CallAsync<TArgs>(
                GameScreenContext callerContext,
                GameScreenGroup calleeGroup,
                string initialScreenKey,
                TArgs initialScreenArgs,
                CancellationToken cancellationToken
            )
            {
                var handle = new GameScreenGroupHandle();
                CallAsyncInternal(
                        callerContext,
                        calleeGroup,
                        initialScreenKey,
                        initialScreenArgs,
                        handle,
                        cancellationToken
                    )
                    .Forget();
                return handle;
            }

            private static async UniTaskVoid CallAsyncInternal<TArgs>(
                GameScreenContext callerContext,
                GameScreenGroup calleeGroup,
                string initialScreenKey,
                TArgs initialScreenArgs,
                GameScreenGroupHandle handle,
                CancellationToken cancellationToken
            )
            {
                // グループ側のコンテキストとして、呼び出し元のコンテキスト参照を共有
                calleeGroup.Context = callerContext;

                IGameScreenInternal callerScreen = null;
                var list = callerContext.ActiveScreensInternal;
                if (list.Count > 0)
                {
                    callerScreen = list[^1];
                }

                // 呼び出し元の画面レイヤーを基準に、グループのレイヤーをインクリメント初期化する
                calleeGroup.Layer = callerScreen != null ? callerScreen.Layer + 1 : 0;

                ExceptionDispatchInfo signalException = null;
                var canceled = false;
                var callerPaused = false;
                var insertIndex = -1;

                try
                {
                    // 登録内容や初期画面のキーに誤りがあっても待機側が待ち続けないよう、try の中で解決する
                    calleeGroup.EnsureConfiguration();
                    var initialScreenType = calleeGroup.GetScreenType(initialScreenKey);

                    if (callerScreen != null)
                    {
                        callerPaused = true;
                        var transition = calleeGroup.OverrideTransition ?? callerContext.Transition;
                        await Screen.ExecuteExitWithTransitionAsync(
                            callerScreen,
                            ExitType.OnPause,
                            initialScreenType,
                            transition,
                            true,
                            cancellationToken
                        );
                    }

                    // 初回表示フローの完全分離
                    var initialScreenObj = calleeGroup.Create(initialScreenKey);
                    var initialScreen = (GameScreen<TArgs>)initialScreenObj;

                    initialScreen.Context = callerContext;
                    initialScreen.Layer = calleeGroup.Layer;
                    initialScreen.Group = calleeGroup;

                    insertIndex = list.Count;
                    calleeGroup.SetCurrent(initialScreenKey, initialScreenArgs, typeof(TArgs));
                    calleeGroup.CurrentScreen = initialScreen;

                    // 初期表示時はグループ全体の OverrideTransition を使用
                    ITransition customTransition = calleeGroup.OverrideTransition;

                    await Screen.PrepareAndOpenAsync(
                        callerContext,
                        initialScreen,
                        initialScreenArgs,
                        callerScreen?.GetType(),
                        customTransition,
                        cancellationToken
                    );

                    handle.SignalInitialScreenEntered();

                    var completionSource = calleeGroup.CompletionSource;
                    using (
                        cancellationToken.RegisterWithoutCaptureExecutionContext(() =>
                            completionSource.TrySetCanceled()
                        )
                    )
                    {
                        await completionSource.Task;
                    }
                }
                catch (OperationCanceledException)
                {
                    canceled = true;
                }
                catch (Exception exception)
                {
                    signalException = ExceptionDispatchInfo.Capture(exception);
                }

                // 以後、このグループは切り替えを受け付けない（開始に失敗した場合も含む）
                calleeGroup.MarkEnded();

                try
                {
                    // 外側の操作でまとめて閉じられている最中は、画面の破棄と呼び出し元の再開を外側に任せる
                    if (!calleeGroup.DroppedExternally)
                    {
                        Type previousScreenType = null;
                        if (list.Count > 0)
                        {
                            previousScreenType = list[^1].GetType();
                        }

                        // グループによって追加された画面があれば破棄
                        // グループ開始時のリストの状態に戻す
                        if (insertIndex >= 0 && insertIndex < list.Count)
                        {
                            var groupActiveScreen = list[insertIndex];
                            var nextType = callerScreen?.GetType();
                            await DropSubtreeAsync(
                                callerContext,
                                groupActiveScreen,
                                nextType,
                                calleeGroup.OverrideTransition,
                                CancellationToken.None
                            );
                        }

                        // 一時停止を始めていない呼び出し元（開始前に失敗した場合）には、再開を通知しない
                        if (callerScreen != null && callerPaused)
                        {
                            var transition =
                                calleeGroup.OverrideTransition ?? callerContext.Transition;
                            await Screen.ExecuteEnterWithTransitionAsync(
                                callerScreen,
                                EnterType.OnResume,
                                previousScreenType,
                                transition,
                                false,
                                CancellationToken.None
                            );
                        }
                    }
                }
                catch (Exception teardownException)
                {
                    UnityEngine.Debug.LogException(
                        new Exception(
                            $"[Lilja.ScreenManagement] 画面グループ '{calleeGroup.GetType().Name}' の終了後処理（ティアダウンまたは親画面の復元）中に例外が発生しました。",
                            teardownException
                        )
                    );
                }
                finally
                {
                    calleeGroup.CurrentScreen = null;

                    // 寿命の完了は、後片付け（画面の破棄と呼び出し元の再開）が終わってから通知する。
                    // 先に通知すると、待機側の続きが、グループの画面がまだスタックに残った状態で走ってしまう。
                    if (signalException != null)
                    {
                        handle.SignalGroupLifetimeFailed(signalException.SourceException);
                    }
                    else if (canceled)
                    {
                        handle.SignalGroupLifetimeCanceled();
                    }
                    else
                    {
                        handle.SignalGroupLifetimeCompleted();
                    }
                }
            }

            /// <summary>
            /// 画面グループが排他所有している現在のアクティブ画面を破棄し、新しい画面へ切り替えます。
            /// 現在の画面の上に別の画面が載っている場合は、それらもまとめて破棄します。
            /// </summary>
            public static async UniTask SwitchAsync<TArgs>(
                GameScreenGroup group,
                string key,
                TArgs args,
                CancellationToken cancellationToken
            )
            {
                var context = group.Context;
                await context.Gate.WaitAsync(cancellationToken);

                // 旧画面を破棄した後に失敗し、グループが画面を持たない状態になった場合の原因
                ExceptionDispatchInfo fatalException = null;
                var groupLostScreen = false;

                try
                {
                    if (context.IsClosing)
                    {
                        throw new InvalidOperationException(
                            "[Lilja.ScreenManagement] この画面グループはクローズ処理中です。"
                        );
                    }

                    if (group.IsEnded)
                    {
                        throw new InvalidOperationException(
                            "[Lilja.ScreenManagement] この画面グループは既に終了しているため、画面を切り替えられません。"
                        );
                    }

                    var nextScreenType = group.GetSwitchTargetType<TArgs>(key);
                    var list = context.ActiveScreensInternal;

                    // 切り替えるのは、スタックの最後の画面ではなく、このグループ自身の現在の画面。
                    // 上に別の画面（ダイアログや内側のグループなど）が載っていても、取り違えない。
                    var currentScreen = group.CurrentScreen;
                    var currentIndex = currentScreen != null ? list.IndexOf(currentScreen) : -1;

                    var previousScreenType = currentIndex >= 0 ? currentScreen.GetType() : null;
                    ITransition customTransition = group.OverrideTransitionMap.TryGetValue(
                        (previousScreenType, nextScreenType),
                        out var t
                    )
                        ? t
                        : null;
                    TempSceneUtility.TempSceneScope tempSceneScope = default;

                    try
                    {
                        if (currentIndex >= 0)
                        {
                            // 現在の画面と、その上に載っている画面をまとめて閉じる
                            var closingScreens = MarkSubtreeClosing(list, currentIndex);
                            var frontScreen = closingScreens[0];

                            // ここから先で失敗すると、グループは画面を持たない状態になる
                            group.CurrentScreen = null;
                            groupLostScreen = true;

                            // 1. まず CloseAsync を呼び、画面を完全に覆う（暗転完了を待つ）
                            try
                            {
                                var transition = customTransition ?? context.Transition;
                                await Screen.ExecuteExitWithTransitionAsync(
                                    frontScreen,
                                    ExitType.OnClose,
                                    nextScreenType,
                                    transition,
                                    true,
                                    cancellationToken
                                );
                            }
                            catch
                            {
                                // CloseAsync中に例外・キャンセルが発生した場合でも、
                                // ゾンビ画面がリストに残らないようにリストから削除し物理的に破棄する
                                await TeardownScreensAsync(
                                    list,
                                    closingScreens,
                                    CancellationToken.None
                                );
                                throw;
                            }

                            // 2. 画面が完全に覆われたので、ここで初めて TempScene 防衛を開始する
                            var needsTempScene = SceneManager.sceneCount <= 1;
                            if (needsTempScene)
                            {
                                tempSceneScope = TempSceneUtility.CreateTempSceneScope();
                            }

                            // 3. 旧画面を物理的にアンロード
                            await TeardownScreensAsync(
                                list,
                                closingScreens,
                                CancellationToken.None
                            );

                            // 旧画面を閉じている間にグループが終了していたら、次の画面は開かない
                            if (group.IsEnded)
                            {
                                throw new OperationCanceledException(
                                    "[Lilja.ScreenManagement] 切り替えの途中で画面グループが終了しました。"
                                );
                            }
                        }

                        var nextScreenObj = group.Create(key);
                        var nextScreen = (GameScreen<TArgs>)nextScreenObj;

                        nextScreen.Context = context;
                        nextScreen.Layer = group.Layer;
                        nextScreen.Group = group;

                        group.CurrentScreen = nextScreen;

                        try
                        {
                            await Screen.PrepareAndOpenAsync(
                                context,
                                nextScreen,
                                args,
                                previousScreenType,
                                customTransition,
                                cancellationToken
                            );

                            groupLostScreen = false;

                            // 新シーンが正常にアクティブになったので、ここで TempScene を破棄する
                            tempSceneScope.Dispose();
                            tempSceneScope = default;
                        }
                        catch
                        {
                            group.CurrentScreen = null;
                            tempSceneScope.Dispose();
                            throw;
                        }
                    }
                    finally
                    {
                        // 異常系での破棄漏れ防止
                        tempSceneScope.Dispose();
                    }
                }
                catch (Exception exception) when (groupLostScreen)
                {
                    fatalException = ExceptionDispatchInfo.Capture(exception);
                    throw;
                }
                finally
                {
                    context.Gate.Release();

                    // 画面を持たないグループを残さない。グループを終了させ、原因を呼び出し元へ返す。
                    // 待機側の続きがこの中で走るため、Gate を解放してから通知する。
                    if (fatalException != null)
                    {
                        group.EndAfterFailedSwitch(fatalException.SourceException);
                    }
                }
            }

            /// <summary>
            /// 指定された画面から始まるサブツリーを安全に破棄し、先祖を復元します。
            /// 画面側の退場処理や破棄処理が例外を投げても、ログに出して最後まで続行します。
            /// </summary>
            public static async UniTask DropSubtreeAsync(
                GameScreenContext context,
                IGameScreenInternal rootScreen,
                Type nextScreenType,
                ITransition overrideTransition,
                CancellationToken cancellationToken
            )
            {
                var list = context.ActiveScreensInternal;
                var index = list.IndexOf(rootScreen);
                if (index < 0)
                {
                    return;
                }

                // 破棄対象の全画面を Closing マーク
                var closingScreens = MarkSubtreeClosing(list, index);
                var frontScreen = closingScreens[0];

                try
                {
                    var transition = overrideTransition ?? context.Transition;
                    await Screen.ExecuteExitWithTransitionAsync(
                        frontScreen,
                        ExitType.OnClose,
                        nextScreenType,
                        transition,
                        true,
                        cancellationToken
                    );
                }
                catch (Exception exception)
                {
                    // 退場処理が失敗しても、破棄・先祖の復元・呼び出し元の再開まで必ず行う
                    LogCloseException(frontScreen, "退場処理", exception);
                }

                var previousScreenType = frontScreen.GetType();
                TempSceneUtility.TempSceneScope tempSceneScope = default;

                try
                {
                    var needsTempScene = SceneManager.sceneCount <= 1;
                    if (needsTempScene)
                    {
                        tempSceneScope = TempSceneUtility.CreateTempSceneScope();
                    }

                    // 起点画面から末尾画面までの破棄チェーンをクリーンアップしてリストから削除
                    await TeardownScreensAsync(list, closingScreens, cancellationToken);

                    // 破棄後に親が残っていれば復元
                    if (list.Count > 0)
                    {
                        var parentToRestore = list[^1];
                        await Screen.RestoreAncestorsAsync(
                            context,
                            parentToRestore,
                            previousScreenType,
                            cancellationToken
                        );
                    }

                    tempSceneScope.Dispose();
                    tempSceneScope = default;
                }
                finally
                {
                    tempSceneScope.Dispose();
                }
            }

            /// <summary>
            /// 指定位置から末尾までの画面を Closing マークし、上にある画面から順に並べて返します。
            /// </summary>
            private static List<IGameScreenInternal> MarkSubtreeClosing(
                List<IGameScreenInternal> list,
                int index
            )
            {
                var closingScreens = new List<IGameScreenInternal>(list.Count - index);
                for (var i = list.Count - 1; i >= index; i--)
                {
                    list[i].IsClosing = true;
                    closingScreens.Add(list[i]);
                }
                return closingScreens;
            }

            /// <summary>
            /// 指定された画面を順に物理破棄し、リストから取り除きます。
            /// 破棄した画面を現在の画面として持つ、まだ終了していないグループには、外から閉じられたことを伝えます。
            /// </summary>
            private static async UniTask TeardownScreensAsync(
                List<IGameScreenInternal> list,
                List<IGameScreenInternal> closingScreens,
                CancellationToken cancellationToken
            )
            {
                foreach (var screen in closingScreens)
                {
                    var ownerGroup = screen.OwnerGroup;
                    try
                    {
                        await Screen.TeardownAsync(screen, cancellationToken);
                    }
                    catch (Exception exception)
                    {
                        LogCloseException(screen, "破棄処理", exception);
                    }
                    finally
                    {
                        // 破棄の途中で待機側の続きが走り、リストが書き換わることがあるため、位置ではなく参照で取り除く
                        list.Remove(screen);
                    }

                    ownerGroup?.NotifyScreenDropped(screen);
                }
            }

            private static void LogCloseException(
                IGameScreenInternal screen,
                string phase,
                Exception exception
            )
            {
                if (exception is OperationCanceledException)
                {
                    return;
                }

                UnityEngine.Debug.LogException(
                    new Exception(
                        $"[Lilja.ScreenManagement] 画面 '{screen.GetType().Name}' を閉じる途中の{phase}で例外が発生しました。閉じる処理は続行します。",
                        exception
                    )
                );
            }

            private static async UniTask TeardownAsyncInternal(
                GameScreenContext context,
                IGameScreenInternal screen,
                Type nextScreenType,
                ITransition overrideTransition,
                CancellationToken cancellationToken
            )
            {
                screen.IsClosing = true;
                try
                {
                    var transition = overrideTransition ?? context.Transition;
                    await Screen.ExecuteExitWithTransitionAsync(
                        screen,
                        ExitType.OnClose,
                        nextScreenType,
                        transition,
                        true,
                        cancellationToken
                    );
                }
                finally
                {
                    var list = context.ActiveScreensInternal;
                    list.Remove(screen);
                    await Screen.TeardownAsync(screen, cancellationToken);
                }
            }
        }
    }
}
