using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace Lilja.ScreenManagement
{
    /// <summary>
    /// ビューの読み込み、破棄、止める、復元の手続き。
    /// </summary>
    internal static partial class SessionProcedures
    {
        // 描画の順の数値の割り振り。Canvas の順は 32767 までなので、深さ・Layer・Canvas の数に上限がある。
        // 1つの Session が使う幅は 1000。その中の割り振りは次のとおり。
        //   0 〜 799    Layer（20枚）× 1つの Screen のビューの Canvas（40個）
        //   800 〜 999  空けてある。全部の Layer より手前で、上の Session より奥
        private const int OrdersPerSession = 1000;
        private const int OrdersPerLayer = 40;
        private const int MaxSessionDepth = 32;

        private static readonly List<BaseRaycaster> _raycasterBuffer = new(8);

        private const string PlaceholderSceneName = "ScreenManagementPlaceholder";

        private static readonly List<Canvas> _canvasBuffer = new(16);

        #region 1つの Screen のビュー

        private static UniTask PreloadViewAsync(
            SessionContext context,
            ScreenBase screen,
            CancellationToken cancellationToken
        )
        {
            var handle = screen.GetViewHandle();
            if (handle == null || screen.ViewState == ScreenViewState.Loaded)
            {
                return UniTask.CompletedTask;
            }
            handle.Initialize(screen.GetType());
            screen.MayHoldPreloadedAssets = true;
            return handle.PreloadAsync(context, cancellationToken);
        }

        /// <summary>
        /// ビューハンドルの解放を呼ぶ。例外はログに出して続ける。
        /// </summary>
        private static UniTask ReleaseHandleAsync(ScreenBase screen, IViewHandle handle, string label)
        {
            screen.MayHoldPreloadedAssets = false;
            return RunSafelyAsync(() => handle.UnloadAsync(CancellationToken.None), label);
        }

        /// <summary>
        /// ビューを読み込み、描画の順を付け、Screen に渡して、読み込みの後のフックを呼ぶ。
        /// 途中で失敗したら、読み込んだ物を片付けてから、原因を返す。
        /// </summary>
        private static async UniTask LoadViewAsync(
            SessionContext context,
            ScreenBase screen,
            CancellationToken cancellationToken
        )
        {
            var handle = screen.GetViewHandle();
            if (handle == null)
            {
                // ビューを持たない Screen
                screen.ViewState = ScreenViewState.Loaded;
                return;
            }

            handle.Initialize(screen.GetType());

            var loading = screen.InvokeOnViewLoading();
            try
            {
                await handle.LoadAsync(context, cancellationToken);
            }
            catch
            {
                // 読み込めなかった。読み込みの後のフックは呼んでいないので、対になるフックも呼ばない
                await ReleaseHandleAsync(screen, handle, $"{screen.GetType().Name} のビューの片付け");
                throw;
            }
            finally
            {
                loading?.Dispose();
            }

            screen.ViewState = ScreenViewState.Loaded;
            try
            {
                var roots = handle.RootObjects;
                var session = screen.Layer.Owner;
                var depth = context.Stack.IndexOf(session);

                ApplyCanvasOrder(screen, roots, depth);
                ViewInjectUtility.Inject(screen, roots);
                await screen.InvokeOnViewLoadedAsync(cancellationToken);
            }
            catch
            {
                await UnloadViewAsync(screen, false);
                throw;
            }

            ReleasePlaceholderSceneIfPossible();
        }

        /// <summary>
        /// ビューを破棄する。途中のフックが例外を投げても、ログに出して最後まで続ける。
        /// </summary>
        /// <param name="screen">対象の Screen</param>
        /// <param name="temporarily">上の Session の都合で降ろすのか（戻るときに作り直す）</param>
        private static async UniTask UnloadViewAsync(ScreenBase screen, bool temporarily)
        {
            var unloaded = temporarily
                ? ScreenViewState.TemporarilyUnloaded
                : ScreenViewState.NotLoaded;

            var handle = screen.GetViewHandle();
            if (screen.ViewState != ScreenViewState.Loaded)
            {
                if (!temporarily)
                {
                    // ビューは無いが、先読みしたアセットを握っていることがある。最後の片付けでは、それも手放す。
                    // 飛ばすと、先読みの後（初期化など）で失敗した Screen のアセットが、解放されないまま残る
                    // 経緯: session-screen-layer / テスト: Initialize_failure_releases_preloaded_assets
                    // 握っていないとき（上の Session の都合で降ろしてある間に閉じるとき、など）は、呼ばない。解放を重ねて呼ぶことになる
                    // 経緯: session-screen-layer / テスト: View_handle_is_released_once_when_closed_while_unloaded
                    if (handle != null && screen.MayHoldPreloadedAssets)
                    {
                        await ReleaseHandleAsync(
                            screen,
                            handle,
                            $"{screen.GetType().Name} の先読みしたアセットの解放"
                        );
                    }
                    screen.ViewState = ScreenViewState.NotLoaded;
                }
                return;
            }

            if (handle == null)
            {
                screen.ViewState = unloaded;
                return;
            }

            try
            {
                EnsurePlaceholderSceneIfLast();
            }
            catch (Exception exception)
            {
                Log("空のシーンの用意", exception);
            }

            try
            {
                screen.InvokeOnViewUnload();
            }
            catch (Exception exception)
            {
                Log($"{screen.GetType().Name} のビューを降ろす前のフック", exception);
            }

            try
            {
                ViewInjectUtility.Nullify(screen);
            }
            catch (Exception exception)
            {
                Log($"{screen.GetType().Name} のビューの参照の片付け", exception);
            }

            screen.DeactivatedRoots.Clear();
            screen.DisabledRaycasters.Clear();
            await ReleaseHandleAsync(screen, handle, $"{screen.GetType().Name} のビューの破棄");
            screen.ViewState = unloaded;
        }

        private static void ApplyCanvasOrder(ScreenBase screen, GameObject[] roots, int depth)
        {
            if (roots == null || roots.Length == 0)
            {
                return;
            }
            if (depth >= MaxSessionDepth)
            {
                throw new ScreenOperationException(
                    $"Session を {MaxSessionDepth} 段より深く重ねた状態では、ビューの描画の順を付けられません。"
                );
            }

            _canvasBuffer.Clear();
            foreach (var root in roots)
            {
                if (root != null)
                {
                    root.GetComponentsInChildren(true, _canvasBuffer);
                }
            }

            try
            {
                if (_canvasBuffer.Count > OrdersPerLayer)
                {
                    throw new ScreenOperationException(
                        $"{screen.GetType().Name} のビューに Canvas が {_canvasBuffer.Count} 個あります。1つの Screen のビューに置ける Canvas は {OrdersPerLayer} 個までです。"
                    );
                }

                // 元の順を保ったまま、この Screen に割り振られた範囲に並べ直す
                _canvasBuffer.Sort((a, b) => a.sortingOrder.CompareTo(b.sortingOrder));
                var baseOrder = depth * OrdersPerSession + screen.Layer.Index * OrdersPerLayer;
                for (var i = 0; i < _canvasBuffer.Count; i++)
                {
                    var canvas = _canvasBuffer[i];
                    if (canvas.renderMode == RenderMode.WorldSpace)
                    {
                        continue;
                    }
                    canvas.overrideSorting = true;
                    canvas.sortingOrder = baseOrder + i;
                }
            }
            finally
            {
                _canvasBuffer.Clear();
            }
        }

        #endregion

        #region Session ごとのビューの状態

        private static BelowMode EffectiveBelowMode(SessionContext context, SessionBase session)
        {
            if (context.AlwaysUnloadBelow)
            {
                return BelowMode.Unload;
            }

            var mode = session.GetBelowMode();

            // 上の Session（か、その上に呼ばれた Session）が見せる物を出すまでは、下を止めない。
            // 呼んだ時点で止めると、上のビューを読み込んでいる間、何も出ていない画面が見える
            // 経緯: session-screen-layer / テスト: Lower_view_stays_until_upper_session_shows_a_screen
            if (mode == BelowMode.Deactivate && !session.CoversBelow)
            {
                return BelowMode.KeepActive;
            }
            return mode;
        }

        /// <summary>
        /// この Session に、下を覆う効力を出す。この Session が下を隠す（止める、降ろす）なら、すぐ下の Session にも効力を出し、同じ判断を下へ続ける。
        /// 下の Session にも付けるのは、Screen を出さない Session をはさんだときのため。
        /// 付けないと、上で呼んだ Screen が閉じるたびに、Screen を出さない Session の下のビューが、見えたり作り直されたりする
        /// </summary>
        /// <returns>この呼び出しで、新しく効力を出した Session</returns>
        // 経緯: session-screen-layer / テスト: Lower_stays_hidden_between_screens_called_by_session_without_views
        private static List<SessionBase> MarkCoversBelow(SessionContext context, SessionBase session)
        {
            var marked = new List<SessionBase>();
            var stack = context.Stack;
            for (var i = stack.IndexOf(session); i >= 0; i--)
            {
                if (!stack[i].CoversBelow)
                {
                    stack[i].CoversBelow = true;
                    marked.Add(stack[i]);
                }

                // 下をそのまま重ねる Session は、下を隠さない。その下には、効力を伝えない。
                // 伝えると、Screen を出さない Session が、下をそのまま重ねる Screen（ポップアップなど）を呼んだときに、下が止まる
                // 経緯: session-screen-layer / テスト: Lower_stays_active_under_keep_active_screen_called_by_session_without_views
                if (EffectiveBelowMode(context, stack[i]) == BelowMode.KeepActive)
                {
                    break;
                }
            }
            return marked;
        }

        /// <summary>
        /// 先頭でない Session のビューの当たり判定を切り、先頭の Session のビューの当たり判定を戻す。
        /// 下に入力が抜けないようにするために、見えない板を置く方法は採らない。
        /// 板は、画面に直接描く UI として置くことになり、カメラに描く UI や 3D の物への入力より必ず先に当たる。上の Session 自身の入力まで遮る
        /// </summary>
        // 経緯: session-screen-layer / テスト: Input_reaches_camera_space_view_of_upper_session, Lower_session_gets_no_input_from_the_moment_upper_is_called
        private static void ApplyInputState(SessionContext context)
        {
            var stack = context.Stack;
            for (var i = 0; i < stack.Count; i++)
            {
                var isTop = i == stack.Count - 1;
                foreach (var layer in stack[i].LayerList)
                {
                    var screen = layer.CurrentScreen;
                    if (screen == null || screen.ViewState != ScreenViewState.Loaded)
                    {
                        continue;
                    }

                    if (isTop)
                    {
                        foreach (var raycaster in screen.DisabledRaycasters)
                        {
                            if (raycaster != null)
                            {
                                raycaster.enabled = true;
                            }
                        }
                        screen.DisabledRaycasters.Clear();
                        continue;
                    }

                    var roots = screen.GetViewHandle()?.RootObjects;
                    if (roots == null)
                    {
                        continue;
                    }
                    foreach (var root in roots)
                    {
                        if (root == null)
                        {
                            continue;
                        }

                        _raycasterBuffer.Clear();
                        root.GetComponentsInChildren(true, _raycasterBuffer);
                        foreach (var raycaster in _raycasterBuffer)
                        {
                            // 元から切ってあった物には触らない。全部を切って全部を戻すと、利用者が切っていた物まで入る
                            // 経緯: session-screen-layer / テスト: Covering_disables_enabled_raycasters_and_restores_only_those
                            if (raycaster.enabled)
                            {
                                raycaster.enabled = false;
                                screen.DisabledRaycasters.Add(raycaster);
                            }
                        }
                        _raycasterBuffer.Clear();
                    }
                }
            }

            // キーやパッドの決定は、当たり判定を通らず、選択中の物へ届く。覆われた Session の物が選択されていたら、外す
            if (!context.IsGuardingSelection)
            {
                context.LastAllowedSelection = null;
            }
            KeepSelectionOffCoveredViews(context);
            GuardSelectionAsync(context).Forget();
        }

        /// <summary>
        /// 覆われている Session のビューの物が選択されていたら、選択を、最後に見た覆われていない物へ戻す。無ければ、外す。
        /// </summary>
        private static void KeepSelectionOffCoveredViews(SessionContext context)
        {
            var eventSystem = EventSystem.current;
            // 選択を付け替えている最中（選択のイベントの中から Session を呼んだとき）は、触らない。次のフレームに見張りが拾う
            if (eventSystem == null || eventSystem.alreadySelecting)
            {
                return;
            }

            var selected = eventSystem.currentSelectedGameObject;
            if (selected == null || !IsInCoveredView(context, selected.transform))
            {
                context.LastAllowedSelection = selected;
                return;
            }

            var back = context.LastAllowedSelection;
            if (back == null || !back.activeInHierarchy || IsInCoveredView(context, back.transform))
            {
                back = null;
            }
            context.LastAllowedSelection = back;
            try
            {
                eventSystem.SetSelectedGameObject(back);
            }
            catch (Exception exception)
            {
                // 選択が変わったときの利用者の処理が例外を投げても、手続きを止めない
                Log("選択の付け替え", exception);
            }
        }

        private static bool IsInCoveredView(SessionContext context, Transform target)
        {
            var stack = context.Stack;
            for (var i = 0; i < stack.Count - 1; i++)
            {
                foreach (var layer in stack[i].LayerList)
                {
                    var screen = layer.CurrentScreen;
                    if (screen == null || screen.ViewState != ScreenViewState.Loaded)
                    {
                        continue;
                    }
                    var roots = screen.GetViewHandle()?.RootObjects;
                    if (roots == null)
                    {
                        continue;
                    }
                    foreach (var root in roots)
                    {
                        if (root != null && target.IsChildOf(root.transform))
                        {
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// Session が2つ以上積まれている間、覆われている Session のビューの物に選択が移っていないかを、毎フレーム見る。
        /// uGUI のキーやパッドでの移動は、Canvas や当たり判定に関係なく、近くの選べる物へ選択を移す。
        /// 下をそのまま動かしていると、選択が下の Session のボタンへ移り、決定が届く。積んだときに1回外すだけでは、防げない
        /// </summary>
        // 経緯: session-screen-layer / テスト: Selection_does_not_stay_on_lower_session_kept_active
        private static async UniTaskVoid GuardSelectionAsync(SessionContext context)
        {
            if (context.IsGuardingSelection || context.Stack.Count < 2)
            {
                return;
            }

            context.IsGuardingSelection = true;
            try
            {
                while (context.Stack.Count >= 2)
                {
                    // 決定は、EventSystem の Update で、選択中の物へ届く。それより前に見る
                    await UniTask.Yield(PlayerLoopTiming.Update);
                    KeepSelectionOffCoveredViews(context);
                }
            }
            catch (Exception exception)
            {
                Log("選択の見張り", exception);
            }
            finally
            {
                context.IsGuardingSelection = false;
                context.LastAllowedSelection = null;
            }
        }

        /// <summary>
        /// 積まれている Session を見て、それぞれのビューの状態（動かす、止める、降ろす）を、あるべき形に合わせる。
        /// 降ろす・止めるのは上の Session から、戻すのは下の Session から行う。
        /// </summary>
        private static async UniTask ReconcileAsync(SessionContext context)
        {
            try
            {
                await ReconcileViewsAsync(context);
            }
            finally
            {
                // ビューの状態を合わせる途中で失敗しても、入力の状態は合わせる
                ApplyInputState(context);
            }
        }

        private static async UniTask ReconcileViewsAsync(SessionContext context)
        {
            var stack = context.Stack;
            var count = stack.Count;
            if (count == 0)
            {
                ReleasePlaceholderSceneIfPossible();
                return;
            }

            // 上に載っている Session の選び方で、下の状態が決まる
            var desired = new SessionViewState[count];
            var unload = false;
            var deactivate = false;
            for (var i = count - 1; i >= 0; i--)
            {
                desired[i] =
                    unload ? SessionViewState.Unloaded
                    : deactivate ? SessionViewState.Inactive
                    : SessionViewState.Active;

                switch (EffectiveBelowMode(context, stack[i]))
                {
                    case BelowMode.Unload:
                        unload = true;
                        break;
                    case BelowMode.Deactivate:
                        deactivate = true;
                        break;
                }
            }

            // 降ろす・止めるのは、上の Session から。下から降ろすと、上のビューが頼っている物が先に消える
            // 経緯: session-screen-layer / テスト: Sessions_are_unloaded_from_top_and_restored_from_bottom
            for (var upper = count - 1; upper >= 0; upper--)
            {
                var session = stack[upper];
                if (desired[upper] == SessionViewState.Unloaded)
                {
                    if (session.ViewState != SessionViewState.Unloaded)
                    {
                        await UnloadSessionViewsAsync(session);
                        session.ViewState = SessionViewState.Unloaded;
                    }
                }
                else if (desired[upper] == SessionViewState.Inactive)
                {
                    if (session.ViewState == SessionViewState.Active)
                    {
                        SetSessionViewsActive(session, false);
                        session.ViewState = SessionViewState.Inactive;
                    }
                }
            }

            // 戻すのは、下の Session から。上から戻すと、下のビューが無いうちに上のビューができる
            // 経緯: session-screen-layer / テスト: Sessions_are_unloaded_from_top_and_restored_from_bottom
            for (var i = 0; i < count; i++)
            {
                var session = stack[i];
                if (desired[i] != SessionViewState.Active)
                {
                    // 止めたままでよい Session は、降ろしてあっても作り直さない
                    continue;
                }
                // すぐ閉じる Session のビューは、作り直さず、止めてあった物も動かさない。
                // 作り直しても、すぐ破棄することになる。動かすと、閉じる直前の画面が一瞬見える
                // 経緯: session-screen-layer / テスト: Screen_closed_while_unloaded_gets_view_unload_only_once, Canceled_lower_session_is_not_shown_again_before_closing
                if (session.IsEnding)
                {
                    continue;
                }

                if (session.ViewState == SessionViewState.Unloaded)
                {
                    await RestoreSessionViewsAsync(context, session);
                }
                else if (session.ViewState == SessionViewState.Inactive)
                {
                    SetSessionViewsActive(session, true);
                }
                session.ViewState = SessionViewState.Active;
            }

            ActivateTopScene(context);
            ReleasePlaceholderSceneIfPossible();
        }

        /// <summary>
        /// Session の全 Screen のビューを降ろす。手前の Layer から。
        /// </summary>
        private static async UniTask UnloadSessionViewsAsync(SessionBase session)
        {
            // 手前の Layer から降ろす。奥から降ろすと、手前のビューが頼っている物（DI のスコープの親など）が先に消える
            // 経緯: session-screen-layer / テスト: Unload_and_restore_follow_layer_order
            for (var i = session.LayerList.Count - 1; i >= 0; i--)
            {
                var screen = session.LayerList[i].CurrentScreen;
                if (screen != null)
                {
                    await UnloadViewAsync(screen, true);
                }
            }
        }

        /// <summary>
        /// 降ろしてあった Session の全 Screen のビューを作り直す。奥の Layer から。
        /// </summary>
        private static async UniTask RestoreSessionViewsAsync(
            SessionContext context,
            SessionBase session
        )
        {
            // 奥の Layer から作り直す。手前から作り直すと、手前のビューが、まだ無い奥のビューに頼ることになる
            // 経緯: session-screen-layer / テスト: Unload_and_restore_follow_layer_order
            for (var i = 0; i < session.LayerList.Count; i++)
            {
                var screen = session.LayerList[i].CurrentScreen;
                if (screen == null || screen.ViewState != ScreenViewState.TemporarilyUnloaded)
                {
                    continue;
                }

                try
                {
                    await LoadViewAsync(context, screen, session.LifetimeToken);
                    screen.IsViewReloaded = screen.GetViewHandle() != null;
                }
                catch (Exception exception)
                {
                    // 作り直せなかった。次に戻すときに、もう一度試す
                    screen.ViewState = ScreenViewState.TemporarilyUnloaded;
                    Log($"{screen.GetType().Name} のビューの復元", exception);
                }
            }
        }

        private static void SetSessionViewsActive(SessionBase session, bool active)
        {
            foreach (var layer in session.LayerList)
            {
                var screen = layer.CurrentScreen;
                if (screen == null || screen.ViewState != ScreenViewState.Loaded)
                {
                    continue;
                }

                if (active)
                {
                    foreach (var root in screen.DeactivatedRoots)
                    {
                        if (root != null)
                        {
                            root.SetActive(true);
                        }
                    }
                    screen.DeactivatedRoots.Clear();
                    continue;
                }

                var roots = screen.GetViewHandle()?.RootObjects;
                if (roots == null)
                {
                    continue;
                }
                foreach (var root in roots)
                {
                    // 元から非アクティブだった物には触らない。全部を止めて全部を戻すと、利用者が隠していた物まで出てくる
                    // 経緯: session-screen-layer / テスト: Deactivation_keeps_initially_inactive_objects_inactive
                    if (root != null && root.activeSelf)
                    {
                        root.SetActive(false);
                        screen.DeactivatedRoots.Add(root);
                    }
                }
            }
        }

        /// <summary>
        /// 見せられるビューが出ているかどうか。
        /// </summary>
        private static bool HasVisibleView(SessionBase session)
        {
            foreach (var layer in session.LayerList)
            {
                var screen = layer.CurrentScreen;
                if (screen == null || screen.ViewState != ScreenViewState.Loaded)
                {
                    continue;
                }
                var roots = screen.GetViewHandle()?.RootObjects;
                if (roots != null && roots.Length > 0)
                {
                    return true;
                }
            }
            return false;
        }

        #endregion

        #region シーン

        /// <summary>
        /// 先頭の Session がシーンのビューを出していれば、そのシーンをアクティブなシーンにする。
        /// 下の Session のシーンを残したまま上を閉じたときに、照明などの設定を下のシーンへ戻すため。
        /// </summary>
        private static void ActivateTopScene(SessionContext context)
        {
            var top = context.Top;
            if (top == null)
            {
                return;
            }

            foreach (var layer in top.LayerList)
            {
                var screen = layer.CurrentScreen;
                if (
                    screen != null
                    && screen.ViewState == ScreenViewState.Loaded
                    && screen.GetViewHandle() is SceneViewHandle handle
                    && handle.IsLoaded
                )
                {
                    if (SceneManager.GetActiveScene() != handle.Scene)
                    {
                        SceneManager.SetActiveScene(handle.Scene);
                    }
                    return;
                }
            }
        }

        /// <summary>
        /// 読み込み済みのシーンが最後の1つなら、空のシーンを作っておく。
        /// Unity は、最後の1つのシーンを破棄できないため。
        /// </summary>
        private static void EnsurePlaceholderSceneIfLast()
        {
            if (SceneManager.sceneCount > 1)
            {
                return;
            }
            var scene = SceneManager.GetSceneByName(PlaceholderSceneName);
            if (scene.IsValid() && scene.isLoaded)
            {
                return;
            }
            SceneManager.CreateScene(PlaceholderSceneName);
        }

        /// <summary>
        /// ほかに読み込み済みのシーンがあれば、空のシーンを片付ける。
        /// </summary>
        private static void ReleasePlaceholderSceneIfPossible()
        {
            var placeholder = SceneManager.GetSceneByName(PlaceholderSceneName);
            if (!placeholder.IsValid() || !placeholder.isLoaded)
            {
                return;
            }

            Scene other = default;
            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene != placeholder && scene.isLoaded)
                {
                    other = scene;
                    break;
                }
            }
            if (!other.IsValid())
            {
                return;
            }

            if (SceneManager.GetActiveScene() == placeholder)
            {
                SceneManager.SetActiveScene(other);
            }
            SceneManager.UnloadSceneAsync(placeholder);
        }

        #endregion
    }
}
