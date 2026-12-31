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
    /// Session のシーンと、Screen のプレハブから生成した物を、読み込む・止める・降ろす・作り直す手続き。
    /// </summary>
    internal static partial class SessionProcedures
    {
        // 描画の順の数値の割り振り。Canvas の順は 32767 までなので、深さ・Layer・Canvas の数に上限がある。
        // 1つの Session が使う幅は 1000。その中の割り振りは次のとおり。
        //   0 〜 39     Session のシーンに元からある Canvas（40個）
        //   40 〜 799   Layer（19枚）× 1つの Screen のプレハブの Canvas（40個）
        //   800 〜 999  空けてある。全部の Layer より手前で、上の Session より奥
        private const int OrdersPerSession = 1000;
        private const int OrdersPerLayer = 40;
        private const int MaxSessionDepth = 32;

        private const string PlaceholderSceneName = "ScreenManagementPlaceholder";

        // 1回の処理の中だけで使う、使い回しの入れ物。使った後は必ず空にする（Play をまたいで物を握らないため）
        private static readonly List<BaseRaycaster> _raycasterBuffer = new(8);
        private static readonly List<Canvas> _canvasBuffer = new(16);
        private static readonly List<GameObject> _rootBuffer = new(8);

        #region Session のシーン

        /// <summary>
        /// 呼ばれた Session の、最初のシーンを用意する。
        /// </summary>
        private static async UniTask OpenFirstSceneAsync(SessionContext context, SessionBase session)
        {
            var sceneName = session.GetSceneName();
            var hasAsset = !string.IsNullOrEmpty(sceneName);

            List<SessionBase> stoppedEarly = null;
            if (hasAsset && context.Cover != null)
            {
                // 画面を覆っている間は、シーンを読み込む前に、下を止める。
                // 読み込んでから止めると、上と下のシーン（カメラや音の受け口）が、しばらく両方動く
                // 経緯: session-scene / テスト: Lower_is_stopped_before_upper_scene_loads_when_covered
                stoppedEarly = MarkCoversBelow(context, session);
                await RunSafelyAsync(() => ReconcileAsync(context), "下を止める");
            }

            try
            {
                await OpenSceneAsync(context, session, sceneName, session.LifetimeToken);
            }
            catch
            {
                // 先に下を止めたのに、シーンを読み込めなかった。止めたままにすると、Screen を出さない Session をはさんでいるときに、一番下が止まったままになる
                // 経緯: session-scene / テスト: Failed_scene_load_under_cover_does_not_leave_lower_stopped
                if (stoppedEarly != null)
                {
                    await RestoreStoppedEarlyAsync(context, stoppedEarly);
                }

                throw;
            }

            if (hasAsset && !session.CoversBelow)
            {
                // シーンという見せる物が出たので、下を止める（止める、を選んでいる場合）
                // 経緯: session-scene / テスト: Lower_is_stopped_when_upper_scene_is_loaded
                MarkCoversBelow(context, session);
                await RunSafelyAsync(() => ReconcileAsync(context), "下を止める");
            }
        }

        /// <summary>
        /// Session のシーンを用意する。名前があればアセットを追加で読み込み、無ければ空のシーンを作る。
        /// </summary>
        private static async UniTask OpenSceneAsync(
            SessionContext context,
            SessionBase session,
            string sceneName,
            CancellationToken cancellationToken
        )
        {
            var depth = context.Stack.IndexOf(session);
            if (depth >= MaxSessionDepth)
            {
                throw new ScreenOperationException(
                    $"Session を {MaxSessionDepth} 段より深く重ねることはできません。"
                );
            }

            var loading = session.InvokeOnSceneLoading();
            try
            {
                if (string.IsNullOrEmpty(sceneName))
                {
                    // 作るだけの空のシーン。アクティブにはしない。アクティブにすると、照明の設定がこのシーンの物（既定値）に変わる
                    session.SetScene(SceneManager.CreateScene(context.NextSceneName(session)), null);
                }
                else
                {
                    var loader = context.SceneLoader;
                    var scene = await loader.LoadSceneAsync(sceneName, cancellationToken);
                    if (!scene.IsValid() || !scene.isLoaded)
                    {
                        throw new InvalidOperationException(
                            $"[Lilja.ScreenManagement] シーン '{sceneName}' を読み込めませんでした。"
                        );
                    }

                    session.SetScene(scene, loader);
                }
            }
            finally
            {
                loading?.Dispose();
            }

            try
            {
                if (session.IsSceneAsset)
                {
                    ApplyCanvasOrder(
                        $"{session.GetType().Name} のシーン",
                        session.Scene.GetRootGameObjects(),
                        depth,
                        0
                    );
                }

                await session.InvokeOnSceneLoadedAsync(cancellationToken);
            }
            catch
            {
                await RunSafelyAsync(
                    () => CloseSceneAsync(context, session),
                    $"{session.GetType().Name} のシーンの片付け"
                );
                throw;
            }

            ActivateTopScene(context);
            ReleasePlaceholderSceneIfPossible();
        }

        /// <summary>
        /// Session のシーンを降ろす。中に残っている物は、シーンと一緒に破棄される。
        /// </summary>
        private static async UniTask CloseSceneAsync(SessionContext context, SessionBase session)
        {
            if (!session.HasScene)
            {
                session.ClearScene();
                return;
            }

            // 降ろすと、読み込まれているシーンが1つも無くなる場合がある。Unity は最後の1つを降ろせないので、先に空のシーンを置く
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
                session.InvokeOnSceneUnload();
            }
            catch (Exception exception)
            {
                Log($"{session.GetType().Name} の、シーンを降ろす前のフック", exception);
            }

            var scene = session.Scene;
            // 降ろすのは、読み込んだ読み込み口に頼む。開いている間に、コンテキストの読み込み口が差し替えられることがある
            // 経緯: session-scene / テスト: Scene_is_unloaded_by_the_loader_that_loaded_it
            var loader = session.SceneLoader;
            session.ClearScene();
            if (loader != null)
            {
                // 途中で止めると、半端に降ろされたシーンが残る。最後まで待つ
                await loader.UnloadSceneAsync(scene, CancellationToken.None);
            }
            else
            {
                var unload = SceneManager.UnloadSceneAsync(scene);
                if (unload != null)
                {
                    await unload.ToUniTask();
                }
            }
        }

        #endregion

        #region Screen のプレハブ

        /// <summary>
        /// Screen のプレハブのアセットを握る。生成はしない。出す操作の最初に、まとめて呼ぶ。
        /// </summary>
        private static async UniTask AcquirePrefabAsync(
            SessionContext context,
            ScreenBase screen,
            CancellationToken cancellationToken
        )
        {
            var key = screen.GetPrefabKey();
            if (key == null || screen.Hold != null || screen.PrefabState == ScreenPrefabState.Loaded)
            {
                return;
            }

            screen.Hold = await context.Assets.AcquireAsync(key, cancellationToken);
        }

        /// <summary>
        /// Screen のプレハブから、所属する Session のシーンに生成する。
        /// </summary>
        private static async UniTask LoadPrefabAsync(
            SessionContext context,
            ScreenBase screen,
            CancellationToken cancellationToken
        )
        {
            var key = screen.GetPrefabKey();
            if (key == null)
            {
                // プレハブを持たない Screen
                screen.PrefabState = ScreenPrefabState.Loaded;
                return;
            }

            var session = screen.Slot.Owner;
            await AcquirePrefabAsync(context, screen, cancellationToken);

            IDisposable loading = null;
            GameObject instance = null;
            try
            {
                loading = screen.InvokeOnPrefabLoading();
                // 所属する Session のシーンに、直接生成する。生成してから移すと、Awake の時点では別のシーンにいることになる
                // 経緯: session-scene / テスト: Prefab_is_instantiated_into_session_scene
                instance = UnityEngine.Object.Instantiate(
                    screen.Hold.Prefab,
                    new InstantiateParameters { scene = session.Scene }
                );
                // 生成を囲む処理の片付けは、生成した物を Screen から見える状態にしてから行う
                screen.PrefabRoot = instance;
                loading?.Dispose();
            }
            catch
            {
                // 生成できなかった（か、生成を囲む処理の片付けが失敗した）。生成の後のフックは呼んでいないので、対になるフックも呼ばない。
                // 生成した物があれば、残さない
                // 経緯: session-scene / テスト: Loading_scope_dispose_failure_destroys_the_instance
                if (instance != null)
                {
                    screen.PrefabRoot = null;
                    session.Retire(instance);
                    UnityEngine.Object.Destroy(instance);
                }
                else
                {
                    try
                    {
                        loading?.Dispose();
                    }
                    catch (Exception exception)
                    {
                        Log($"{screen.GetType().Name} の、生成を囲む処理の片付け", exception);
                    }
                }

                screen.ReleaseHold();
                throw;
            }

            screen.PrefabState = ScreenPrefabState.Loaded;
            try
            {
                ApplyCanvasOrder(
                    $"{screen.GetType().Name} のプレハブ",
                    new[] { screen.PrefabRoot },
                    context.Stack.IndexOf(session),
                    screen.Slot.Index + 1
                );
                await screen.InvokeOnPrefabLoadedAsync(cancellationToken);
            }
            catch
            {
                UnloadPrefab(screen, false);
                throw;
            }
        }

        /// <summary>
        /// Screen のプレハブから生成した物を破棄し、アセットの握りを手放す。
        /// </summary>
        /// <param name="screen">対象の Screen</param>
        /// <param name="temporarily">上の Session の都合で降ろすなら true。閉じるなら false</param>
        private static void UnloadPrefab(ScreenBase screen, bool temporarily)
        {
            var unloaded = temporarily
                ? ScreenPrefabState.TemporarilyUnloaded
                : ScreenPrefabState.NotLoaded;

            if (screen.PrefabState != ScreenPrefabState.Loaded)
            {
                if (!temporarily)
                {
                    // 生成した物は無いが、出す操作の途中で先に読んだアセットを握っていることがある。最後の片付けでは、それも手放す。
                    // 飛ばすと、先に読んだ後（初期化など）で失敗した Screen のアセットが、解放されないまま残る
                    // 経緯: session-screen-layer / テスト: Initialize_failure_releases_preloaded_assets
                    screen.ReleaseHold();
                    screen.PrefabState = ScreenPrefabState.NotLoaded;
                }

                return;
            }

            if (screen.PrefabRoot != null)
            {
                try
                {
                    screen.InvokeOnPrefabUnload();
                }
                catch (Exception exception)
                {
                    Log($"{screen.GetType().Name} の、プレハブから生成した物を破棄する前のフック", exception);
                }

                // 破棄は、フレームの終わりまで遅れる。それまでの間、Session の部品として返さないように、覚えておく
                // 経緯: session-scene / テスト: Session_does_not_receive_parts_of_screen_just_closed
                screen.Slot?.Owner.Retire(screen.PrefabRoot);
                UnityEngine.Object.Destroy(screen.PrefabRoot);
                screen.PrefabRoot = null;
            }
            else if (screen.IsLoadedNotified)
            {
                // 生成した物が、外から先に破棄されていた。対になるフックだけは届ける
                try
                {
                    screen.InvokeOnPrefabUnload();
                }
                catch (Exception exception)
                {
                    Log($"{screen.GetType().Name} の、プレハブから生成した物を破棄する前のフック", exception);
                }
            }

            screen.ReleaseHold();
            screen.PrefabState = unloaded;
        }

        /// <summary>
        /// 渡した物の中の Canvas に、決まった範囲の描画の順を付ける。
        /// </summary>
        /// <param name="owner">例外の文面に出す、持ち主の名前</param>
        /// <param name="roots">Canvas を探すルート</param>
        /// <param name="depth">Session の深さ</param>
        /// <param name="range">Session の中の範囲の番号。0 が Session のシーン、1 以上が Layer</param>
        private static void ApplyCanvasOrder(string owner, GameObject[] roots, int depth, int range)
        {
            if (roots == null || roots.Length == 0)
            {
                return;
            }

            _canvasBuffer.Clear();
            try
            {
                foreach (var root in roots)
                {
                    if (root == null)
                    {
                        continue;
                    }

                    root.GetComponentsInChildren(true, _rootCanvasBuffer);
                    _canvasBuffer.AddRange(_rootCanvasBuffer);
                    _rootCanvasBuffer.Clear();
                }

                if (_canvasBuffer.Count > OrdersPerLayer)
                {
                    throw new ScreenOperationException(
                        $"{owner}に Canvas が {_canvasBuffer.Count} 個あります。1つの範囲に置ける Canvas は {OrdersPerLayer} 個までです。"
                    );
                }

                // 元の順を保ったまま、割り振られた範囲に並べ直す
                _canvasBuffer.Sort((a, b) => a.sortingOrder.CompareTo(b.sortingOrder));
                var baseOrder = depth * OrdersPerSession + range * OrdersPerLayer;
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

        private static readonly List<Canvas> _rootCanvasBuffer = new(16);

        #endregion

        #region Session ごとの状態

        /// <summary>
        /// この Session を呼んだときの、下の扱い。
        /// </summary>
        private static BelowMode EffectiveBelowMode(SessionContext context, SessionBase session)
        {
            if (context.AlwaysUnloadBelow)
            {
                return BelowMode.Unload;
            }

            var mode = session.GetBelowMode();
            // 上の Session（か、その上に呼ばれた Session）が見せる物を出すまでは、下を止めない。
            // 呼んだ時点で止めると、上を読み込んでいる間、何も出ていない画面が見える
            // 経緯: session-screen-layer / テスト: Lower_view_stays_until_upper_session_shows_a_screen
            if (mode == BelowMode.Deactivate && !session.CoversBelow)
            {
                return BelowMode.KeepActive;
            }

            return mode;
        }

        /// <summary>
        /// この Session に、下を覆う効力を出す。下の Session にも、下を隠さない Session に当たるまで、伝える。
        /// 伝えないと、Screen を出さない Session をはさんだときに、上で呼んだ Screen が閉じるたびに、下が見えたり作り直されたりする。
        /// 新しく効力を出した Session を返す（何も見せられなかったときに、元に戻すため）。
        /// </summary>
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
        /// 入力の状態を、今の積み方に合わせる。先頭でない Session のシーンの中の当たり判定を切り、先頭に戻ったら元に戻す。
        /// 板を置いて遮る方法は、使わない。板は画面に直接描く UI なので、カメラに描く UI や 3D の物への入力より先に当たり、上の Session 自身の入力まで遮る。
        /// </summary>
        // 経緯: session-screen-layer / テスト: Input_reaches_camera_space_view_of_upper_session, Lower_session_gets_no_input_from_the_moment_upper_is_called
        private static void ApplyInputState(SessionContext context)
        {
            var stack = context.Stack;
            for (var i = 0; i < stack.Count; i++)
            {
                var session = stack[i];
                if (i == stack.Count - 1)
                {
                    foreach (var raycaster in session.DisabledRaycasters)
                    {
                        if (raycaster != null)
                        {
                            raycaster.enabled = true;
                        }
                    }

                    session.DisabledRaycasters.Clear();
                    continue;
                }

                if (!session.HasScene)
                {
                    continue;
                }

                _rootBuffer.Clear();
                session.Scene.GetRootGameObjects(_rootBuffer);
                foreach (var root in _rootBuffer)
                {
                    _raycasterBuffer.Clear();
                    root.GetComponentsInChildren(true, _raycasterBuffer);
                    foreach (var raycaster in _raycasterBuffer)
                    {
                        // 元から切ってあった物には触らない。全部を切って全部を戻すと、利用者が切っていた物まで入る
                        // 経緯: session-screen-layer / テスト: Covering_disables_enabled_raycasters_and_restores_only_those
                        if (raycaster.enabled)
                        {
                            raycaster.enabled = false;
                            session.DisabledRaycasters.Add(raycaster);
                        }
                    }

                    _raycasterBuffer.Clear();
                }

                _rootBuffer.Clear();
            }

            // キーやパッドの決定は、当たり判定を通らず、選択中の物へ届く。覆われた Session の物が選択されていたら、外す
            if (!context.IsGuardingSelection)
            {
                context.LastAllowedSelection = null;
            }

            KeepSelectionOffCoveredScenes(context);
            GuardSelectionAsync(context).Forget();
        }

        /// <summary>
        /// 選択が、覆われた Session のシーンの物にあれば、外す。直前の、覆われていない物の選択へ戻す。
        /// </summary>
        private static void KeepSelectionOffCoveredScenes(SessionContext context)
        {
            var eventSystem = EventSystem.current;
            // 選択を付け替えている最中（選択のイベントの中から Session を呼んだとき）は、触らない。次のフレームに見張りが拾う
            if (eventSystem == null || eventSystem.alreadySelecting)
            {
                return;
            }

            var selected = eventSystem.currentSelectedGameObject;
            if (selected == null || !IsInCoveredScene(context, selected))
            {
                context.LastAllowedSelection = selected;
                return;
            }

            var back = context.LastAllowedSelection;
            if (back == null || !back.activeInHierarchy || IsInCoveredScene(context, back))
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

        private static bool IsInCoveredScene(SessionContext context, GameObject target)
        {
            var scene = target.scene;
            var stack = context.Stack;
            for (var i = 0; i < stack.Count - 1; i++)
            {
                if (stack[i].HasScene && stack[i].Scene == scene)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Session が2つ以上積まれている間、選択を見張る。
        /// キーやパッドの移動は、当たり判定を切った物へも選択を移す。下をそのまま動かしている Session では、下の物が自分で選択することもある。
        /// 移った選択を外さないと、決定が下の物へ届く。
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
                    KeepSelectionOffCoveredScenes(context);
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
        /// 全部の Session の状態を、今の積み方に合わせる。
        /// </summary>
        private static async UniTask ReconcileAsync(SessionContext context)
        {
            try
            {
                await ReconcileScenesAsync(context);
            }
            finally
            {
                // 状態を合わせる途中で失敗しても、入力の状態は合わせる
                ApplyInputState(context);
            }
        }

        private static async UniTask ReconcileScenesAsync(SessionContext context)
        {
            var stack = context.Stack;
            var count = stack.Count;
            if (count == 0)
            {
                // Session が1つも無くなった。アクティブなシーンを、呼ぶ前の物に戻す
                ActivateTopScene(context);
                ReleasePlaceholderSceneIfPossible();
                return;
            }

            // 上に載っている Session の選び方で、下の状態が決まる
            var desired = new SessionSceneState[count];
            var unload = false;
            var deactivate = false;
            for (var i = count - 1; i >= 0; i--)
            {
                desired[i] =
                    unload ? SessionSceneState.Unloaded
                    : deactivate ? SessionSceneState.Inactive
                    : SessionSceneState.Active;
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

            // 降ろす・止めるのは、上の Session から。下から降ろすと、上が頼っている物が先に消える
            // 経緯: session-screen-layer / テスト: Sessions_are_unloaded_from_top_and_restored_from_bottom
            for (var upper = count - 1; upper >= 0; upper--)
            {
                var session = stack[upper];
                if (desired[upper] == SessionSceneState.Unloaded)
                {
                    if (session.SceneState != SessionSceneState.Unloaded)
                    {
                        await UnloadSessionAsync(context, session);
                        session.SceneState = SessionSceneState.Unloaded;
                    }
                }
                else if (desired[upper] == SessionSceneState.Inactive)
                {
                    if (session.SceneState == SessionSceneState.Active)
                    {
                        SetSessionActive(session, false);
                        session.SceneState = SessionSceneState.Inactive;
                    }
                }
            }

            // 戻すのは、下の Session から。上から戻すと、下が無いうちに上ができる
            // 経緯: session-screen-layer / テスト: Sessions_are_unloaded_from_top_and_restored_from_bottom
            for (var i = 0; i < count; i++)
            {
                var session = stack[i];
                if (desired[i] != SessionSceneState.Active)
                {
                    // 止めたままでよい Session は、降ろしてあっても作り直さない
                    continue;
                }

                // すぐ閉じる Session は、作り直さず、止めてあった物も動かさない。
                // 作り直しても、すぐ破棄することになる。動かすと、閉じる直前の画面が一瞬見える
                // 経緯: session-screen-layer / テスト: Screen_closed_while_unloaded_gets_view_unload_only_once, Canceled_lower_session_is_not_shown_again_before_closing
                if (session.IsEnding)
                {
                    continue;
                }

                if (session.SceneState == SessionSceneState.Unloaded)
                {
                    if (!await RestoreSessionAsync(context, session))
                    {
                        // シーンを作り直せなかった。降ろしたままにして、次に戻すときに、もう一度試す
                        continue;
                    }
                }
                else if (session.SceneState == SessionSceneState.Inactive)
                {
                    SetSessionActive(session, true);
                }

                session.SceneState = SessionSceneState.Active;
            }

            ActivateTopScene(context);
            ReleasePlaceholderSceneIfPossible();
        }

        /// <summary>
        /// Session を降ろす。Screen のプレハブから生成した物を破棄してから、シーンを降ろす。
        /// </summary>
        private static async UniTask UnloadSessionAsync(SessionContext context, SessionBase session)
        {
            // 手前の Layer から降ろす。奥から降ろすと、手前が頼っている物（DI のスコープの親など）が先に消える
            // 経緯: session-screen-layer / テスト: Unload_and_restore_follow_layer_order
            for (var i = session.LayerList.Count - 1; i >= 0; i--)
            {
                var screen = session.LayerList[i].CurrentScreen;
                if (screen != null)
                {
                    UnloadPrefab(screen, true);
                }
            }

            // シーンは、中の Screen の物を全部破棄してから降ろす。シーンごと破棄すると、破棄の順が保証されない
            // 経緯: session-scene / テスト: Scene_is_unloaded_after_prefabs_and_restored_before_them
            await RunSafelyAsync(
                () => CloseSceneAsync(context, session),
                $"{session.GetType().Name} のシーンを降ろす"
            );
        }

        /// <summary>
        /// 降ろしてあった Session を作り直す。シーンを先に用意し、Screen のプレハブから生成し直す。
        /// シーンを用意できなかったら、false を返す。
        /// </summary>
        private static async UniTask<bool> RestoreSessionAsync(SessionContext context, SessionBase session)
        {
            try
            {
                // シーンを先に作り直す。プレハブから生成する先で、中の Screen が頼る物（DI のスコープの親など）の置き場でもある
                // 経緯: session-scene / テスト: Scene_is_unloaded_after_prefabs_and_restored_before_them
                await OpenSceneAsync(context, session, session.GetSceneName(), session.LifetimeToken);
            }
            catch (Exception exception)
            {
                Log($"{session.GetType().Name} のシーンの復元", exception);
                return false;
            }

            session.IsSceneReloaded = true;
            await RestoreScreensAsync(context, session, null);
            return true;
        }

        /// <summary>
        /// 戻るときにシーンを作り直せなかった Session の、シーンと Screen の物を、用意し直す。シーンを用意できなければ、例外を投げる。
        /// </summary>
        private static async UniTask ReopenSessionAsync(
            SessionContext context,
            SessionBase session,
            HashSet<ScreenBase> leaving
        )
        {
            await OpenSceneAsync(context, session, session.GetSceneName(), session.LifetimeToken);

            // 降ろした状態から、戻った状態にする。戻さないと、次に Session を整えるときに、もう一度シーンを読み込み、今のシーンが残る
            // 経緯: session-scene / テスト: Reopened_scene_is_not_loaded_again_when_upper_session_returns
            session.SceneState = SessionSceneState.Active;
            session.IsSceneReloaded = true;
            await RestoreScreensAsync(context, session, leaving);
            ActivateTopScene(context);
        }

        /// <summary>
        /// 降ろしてあった Screen の物を、プレハブから生成し直す。<paramref name="skip"/> の Screen は、降ろしたままにする。
        /// </summary>
        private static async UniTask RestoreScreensAsync(
            SessionContext context,
            SessionBase session,
            HashSet<ScreenBase> skip
        )
        {
            // 奥の Layer から作り直す。手前から作り直すと、手前が、まだ無い奥の物に頼ることになる
            // 経緯: session-screen-layer / テスト: Unload_and_restore_follow_layer_order
            for (var i = 0; i < session.LayerList.Count; i++)
            {
                var screen = session.LayerList[i].CurrentScreen;
                if (screen == null || screen.PrefabState != ScreenPrefabState.TemporarilyUnloaded)
                {
                    continue;
                }
                if (skip != null && skip.Contains(screen))
                {
                    continue;
                }

                try
                {
                    await LoadPrefabAsync(context, screen, session.LifetimeToken);
                    screen.IsReloaded = screen.PrefabRoot != null;
                }
                catch (Exception exception)
                {
                    // 作り直せなかった。降ろしてある状態に戻す
                    screen.PrefabState = ScreenPrefabState.TemporarilyUnloaded;
                    Log($"{screen.GetType().Name} の、プレハブから生成した物の復元", exception);
                }
            }
        }

        /// <summary>
        /// Session のシーンのルートを、止める・戻す。
        /// </summary>
        private static void SetSessionActive(SessionBase session, bool active)
        {
            if (active)
            {
                foreach (var root in session.DeactivatedRoots)
                {
                    if (root != null)
                    {
                        root.SetActive(true);
                    }
                }

                session.DeactivatedRoots.Clear();
                return;
            }

            if (!session.HasScene)
            {
                return;
            }

            _rootBuffer.Clear();
            session.Scene.GetRootGameObjects(_rootBuffer);
            foreach (var root in _rootBuffer)
            {
                // 元から非アクティブだった物には触らない。全部を止めて全部を戻すと、利用者が隠していた物まで出てくる
                // 経緯: session-screen-layer / テスト: Deactivation_keeps_initially_inactive_objects_inactive
                if (root.activeSelf)
                {
                    root.SetActive(false);
                    session.DeactivatedRoots.Add(root);
                }
            }

            _rootBuffer.Clear();
        }

        /// <summary>
        /// Session が、見せる物を出しているか。アセットから読み込んだシーンか、Screen のプレハブから生成した物があれば、出している。
        /// </summary>
        private static bool HasVisibleContent(SessionBase session)
        {
            if (session.HasScene && session.IsSceneAsset)
            {
                return true;
            }

            foreach (var layer in session.LayerList)
            {
                var screen = layer.CurrentScreen;
                if (
                    screen != null
                    && screen.PrefabState == ScreenPrefabState.Loaded
                    && screen.PrefabRoot != null
                )
                {
                    return true;
                }
            }

            return false;
        }

        #endregion

        #region アクティブなシーンと、空のシーン

        /// <summary>
        /// アクティブなシーンを決める。上から見て、最初に見つかった、アセットから読み込んだシーンにする。
        /// 基盤が作った空のシーンは、アクティブにしない。アクティブにすると、照明の設定が既定値に変わる。
        /// </summary>
        // 経緯: session-scene / テスト: Created_scene_is_not_made_active
        private static void ActivateTopScene(SessionContext context)
        {
            var stack = context.Stack;
            for (var i = stack.Count - 1; i >= 0; i--)
            {
                var session = stack[i];
                if (!session.HasScene || !session.IsSceneAsset)
                {
                    continue;
                }

                var active = SceneManager.GetActiveScene();
                if (active != session.Scene)
                {
                    // 最初にアクティブなシーンを変えるときに、元のシーンを覚えておく
                    if (!context.HasOriginalActiveScene)
                    {
                        context.OriginalActiveScene = active;
                        context.HasOriginalActiveScene = true;
                    }

                    SceneManager.SetActiveScene(session.Scene);
                }

                return;
            }

            // アセットのシーンを持つ Session が無くなった。呼ぶ前にアクティブだったシーンに戻す。
            // 戻さないと、Unity が選んだシーン（一覧の先頭）がアクティブのままになり、照明の設定が、呼ぶ前と変わる
            // 経緯: session-scene / テスト: Active_scene_returns_to_original_when_scene_sessions_close
            if (context.HasOriginalActiveScene)
            {
                var original = context.OriginalActiveScene;
                context.HasOriginalActiveScene = false;
                context.OriginalActiveScene = default;
                if (original.IsValid() && original.isLoaded && SceneManager.GetActiveScene() != original)
                {
                    SceneManager.SetActiveScene(original);
                }
            }
        }

        /// <summary>
        /// 最後の1つのシーンを降ろそうとしているなら、先に空のシーンを置く。Unity は、最後の1つのシーンを降ろせない。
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
        /// ほかにシーンがあれば、置いておいた空のシーンを降ろす。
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
