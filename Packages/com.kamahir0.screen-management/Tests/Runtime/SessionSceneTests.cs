#nullable enable
using System;
using System.Collections;
using System.Text.RegularExpressions;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Lilja.ScreenManagement.Tests
{
    /// <summary>
    /// Awake の時点で、自分がいたシーンの名前を覚えるコンポーネント。
    /// </summary>
    public sealed class AwakeSceneProbe : MonoBehaviour
    {
        public string? SceneAtAwake { get; private set; }

        private void Awake()
        {
            SceneAtAwake = gameObject.scene.name;
        }
    }

    /// <summary>
    /// Session のシーンと、その中に生成される Screen のプレハブの動作のテスト。
    /// </summary>
    public sealed class SessionSceneTests : ScreenManagementTestBase
    {
        /// <summary>
        /// 合図（release）が来たら閉じる Session を作る。始まるときに、渡した関数を呼ぶ。
        /// </summary>
        private static ScriptSession Waiting(
            UniTaskCompletionSource<string> release,
            Func<ScriptSession, UniTask>? onStart = null,
            BelowMode below = BelowMode.Deactivate,
            string? scene = null,
            EventLog? log = null,
            string name = "Session",
            ITransition? transition = null
        )
        {
            return new ScriptSession(
                async (session, _) =>
                {
                    release.Task.ContinueWith(session.Finish).Forget();
                    if (onStart != null)
                    {
                        await onStart(session);
                    }
                },
                below,
                transition,
                scene,
                log,
                name
            );
        }

        /// <summary> 画面を隠したまま、シーンの読み込みに失敗するか、読み込みの途中でキャンセルされる呼び出しを行う </summary>
        private static async UniTask CallFailingScene(ScriptSession caller, bool cancels)
        {
            var scenes = caller.Context!.Scenes();
            using var cancellation = new CancellationTokenSource();
            var gate = new UniTaskCompletionSource();
            scenes.Gates["Slow"] = gate;
            scenes.Failures["Broken"] = new InvalidOperationException("scene failed");
            var upper = Waiting(
                new UniTaskCompletionSource<string>(),
                scene: cancels ? "Slow" : "Broken"
            );
            var task = upper.CallAsync(caller, "u", cancellation.Token);
            if (cancels)
            {
                await UniTask.Yield();
                cancellation.Cancel();
                gate.TrySetResult();
            }

            await task;
        }

        private static bool IsLoaded(Scene scene)
        {
            return scene.IsValid() && scene.isLoaded;
        }

        [UnityTest]
        public IEnumerator Session_without_scene_declaration_gets_an_empty_scene() =>
            UniTask.ToCoroutine(async () =>
            {
                var context = TestContext.Create();
                var release = new UniTaskCompletionSource<string>();
                var session = Waiting(release);
                Assert.IsFalse(IsLoaded(session.Scene), "呼ぶ前は、シーンは無い");

                var task = session.CallAsync(context, "a");
                await TestAsync.Until(
                    () => context.Sessions.Count == 1 && !context.IsOperating,
                    "開始"
                );

                var scene = session.Scene;
                Assert.IsTrue(IsLoaded(scene), "シーンを宣言しない Session にも、シーンがある");
                Assert.AreEqual(0, scene.rootCount, "基盤が作ったシーンは、空");
                Assert.AreNotEqual(scene, SceneManager.GetActiveScene());

                release.TrySetResult("end");
                await TestAsync.Result(task, "結果");

                Assert.IsFalse(IsLoaded(scene), "閉じると、作ったシーンもアンロードされる");
            });

        [UnityTest]
        public IEnumerator Two_contexts_can_hold_sessions_at_the_same_time() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var first = TestContext.Create();
                var second = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var b = new ProbeScreen("B", log);

                // 別々のコンテキストで、同じ型の Screen を、同時に呼ぶ
                var taskA = a.CallAsync(first, "a");
                var taskB = b.CallAsync(second, "b");
                await TestAsync.Until(
                    () => log.Contains("A:Enter(Opened)") && log.Contains("B:Enter(Opened)"),
                    "2つの入場"
                );

                Assert.AreNotEqual(
                    a.Root!.scene,
                    b.Root!.scene,
                    "コンテキストが違えば、別のシーンを持つ"
                );
                Assert.AreNotEqual(
                    a.Root.scene.name,
                    b.Root.scene.name,
                    "基盤が作るシーンの名前は、コンテキストをまたいでも重ならない"
                );

                a.Finish("x");
                b.Finish("y");
                await TestAsync.Result(taskA, "A の結果");
                await TestAsync.Result(taskB, "B の結果");
            });

        [UnityTest]
        public IEnumerator Prefab_is_instantiated_into_session_scene() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var release = new UniTaskCompletionSource<string>();
                var screen = new ProbeScreen(
                    "S",
                    log,
                    TestPrefabs.Custom("Awake", root => root.AddComponent<AwakeSceneProbe>())
                );
                var session = Waiting(release, s => s.NewLayer().ShowAsync(screen, "a"));

                var task = session.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("S:Enter(Opened)"), "入場");

                Assert.AreEqual(
                    session.Scene,
                    screen.Root!.scene,
                    "プレハブのインスタンスは、所属する Session のシーンにいる"
                );
                Assert.AreEqual(
                    session.Scene.name,
                    screen.Part<AwakeSceneProbe>().SceneAtAwake,
                    "Awake の時点で、もう Session のシーンにいる"
                );
                Assert.AreEqual(1, session.Scene.rootCount);

                release.TrySetResult("end");
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Session_scene_is_unloaded_when_session_closes() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                context
                    .Scenes()
                    .Register("World", scene =>
                        TestSceneLoader.AddRoot(scene, "WorldRoot", typeof(TestView))
                    );
                var release = new UniTaskCompletionSource<string>();
                var screen = new ProbeScreen("S", log);
                var session = Waiting(
                    release,
                    s => s.NewLayer().ShowAsync(screen, "a"),
                    scene: "World",
                    log: log,
                    name: "W"
                );
                var task = session.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("S:Enter(Opened)"), "入場");

                var scene = session.Scene;
                Assert.IsTrue(IsLoaded(scene));
                Assert.AreEqual(
                    1,
                    context.Scenes().LoadCountOf("World"),
                    "宣言したシーンを、ローダーから読み込む"
                );
                Assert.IsFalse(session.SceneToken.IsCancellationRequested);
                var sceneToken = session.SceneToken;

                release.TrySetResult("end");
                await TestAsync.Result(task, "結果");

                Assert.IsFalse(IsLoaded(scene), "閉じると、シーンもアンロードされる");
                Assert.AreEqual(1, context.Scenes().UnloadCount);
                Assert.IsTrue(
                    sceneToken.IsCancellationRequested,
                    "シーンがアンロードされると、シーンのトークンがキャンセルされる"
                );
                log.AssertOrder(
                    "W:SceneLoaded",
                    "S:Instantiated",
                    "S:InstanceDestroy",
                    "W:SceneUnload"
                );
            });

        [UnityTest]
        public IEnumerator Session_receives_parts_from_its_scene_but_not_from_screen_prefabs() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                context
                    .Scenes()
                    .Register("World", scene =>
                    {
                        var root = TestSceneLoader.AddRoot(scene, "WorldRoot");
                        var child = new GameObject("Child", typeof(TestView));
                        child.transform.SetParent(root.transform, false);
                        child.SetActive(false);
                    });
                var release = new UniTaskCompletionSource<string>();
                var screen = new ProbeScreen("S", log);
                var session = Waiting(
                    release,
                    s => s.NewLayer().ShowAsync(screen, "a"),
                    scene: "World"
                );

                var task = session.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("S:Enter(Opened)"), "入場");

                var part = session.Part<TestView>();
                Assert.AreEqual(
                    "Child",
                    part.gameObject.name,
                    "シーンの中のコンポーネントを、子からも、非アクティブな物からも、型で受け取れる"
                );
                Assert.AreNotSame(screen.View, part, "Screen のプレハブのインスタンスは、探さない");

                release.TrySetResult("end");
                await TestAsync.Result(task, "結果");
                Assert.Throws<ScreenOperationException>(
                    () => session.Part<TestView>(),
                    "シーンが無くなった後は、受け取れない"
                );
            });

        [UnityTest]
        public IEnumerator Session_require_throws_when_part_is_missing() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var release = new UniTaskCompletionSource<string>();
                // Screen のプレハブには TestView があるが、Session のシーン（空）には無い
                var screen = new ProbeScreen("S", log);
                var session = Waiting(release, s => s.NewLayer().ShowAsync(screen, "a"));

                var task = session.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("S:Enter(Opened)"), "入場");

                var exception = Assert.Throws<ScreenOperationException>(() =>
                    session.Part<TestView>()
                );
                StringAssert.Contains(
                    "TestView",
                    exception.Message,
                    "何が見つからなかったかを伝える"
                );

                release.TrySetResult("end");
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Lower_is_stopped_when_upper_scene_is_loaded() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                context
                    .Scenes()
                    .Register("Upper", scene => TestSceneLoader.AddRoot(scene, "UpperRoot"));
                var lowerRelease = new UniTaskCompletionSource<string>();
                var a = new ProbeScreen("A", log);
                var lower = Waiting(lowerRelease, s => s.NewLayer().ShowAsync(a, "a"));
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "背後の表示");

                // 上の Session は、シーンを持つが、Screen は出さない
                var upperRelease = new UniTaskCompletionSource<string>();
                var upper = Waiting(upperRelease, scene: "Upper");
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(
                    () => context.Sessions.Count == 2 && !context.IsOperating,
                    "上の開始"
                );

                Assert.IsFalse(
                    a.Root!.activeSelf,
                    "上のシーンが読み込まれたら、Screen を出していなくても、背後は非アクティブになる"
                );

                upperRelease.TrySetResult("end");
                await TestAsync.Result(upperTask, "上の結果");
                Assert.IsTrue(a.Root.activeSelf, "上が閉じたら、背後はアクティブに戻る");

                lowerRelease.TrySetResult("end");
                await TestAsync.Result(lowerTask, "背後の結果");
            });

        [UnityTest]
        public IEnumerator Lower_is_stopped_before_upper_scene_loads_when_covered() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create(new RecordingTransition(log));
                var lowerRelease = new UniTaskCompletionSource<string>();
                var a = new ProbeScreen("A", log);
                var lower = Waiting(lowerRelease, s => s.NewLayer().ShowAsync(a, "a"));
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "背後の表示");

                // 上のシーンが読み込まれる時点で、背後がアクティブかを覚える
                bool? lowerActiveWhileLoading = null;
                context
                    .Scenes()
                    .Register("Upper", _ => lowerActiveWhileLoading = a.Root!.activeSelf);
                var upperRelease = new UniTaskCompletionSource<string>();
                var upper = Waiting(upperRelease, scene: "Upper");
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(
                    () => context.Sessions.Count == 2 && !context.IsOperating,
                    "上の開始"
                );

                Assert.AreEqual(
                    false,
                    lowerActiveWhileLoading,
                    "画面を隠している間は、上のシーンを読み込む前に、背後を非アクティブにする"
                );

                upperRelease.TrySetResult("end");
                await TestAsync.Result(upperTask, "上の結果");
                lowerRelease.TrySetResult("end");
                await TestAsync.Result(lowerTask, "背後の結果");
            });

        [UnityTest]
        public IEnumerator Scene_is_unloaded_after_prefabs_and_restored_before_them() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                context
                    .Scenes()
                    .Register("World", scene => TestSceneLoader.AddRoot(scene, "WorldRoot"));
                var lowerRelease = new UniTaskCompletionSource<string>();
                var a = new ProbeScreen("A", log);
                var lower = Waiting(
                    lowerRelease,
                    s => s.NewLayer().ShowAsync(a, "a"),
                    scene: "World",
                    log: log,
                    name: "L"
                );
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "背後の表示");
                var firstScene = lower.Scene;

                var upper = new ProbeScreen("U", log) { BelowMode = BelowMode.Unload };
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");

                Assert.IsFalse(
                    IsLoaded(firstScene),
                    "背後をアンロードすると、背後の Session のシーンもアンロードされる"
                );
                Assert.IsFalse(IsLoaded(lower.Scene));
                Assert.IsNull(a.Root);
                log.AssertOrder("A:InstanceDestroy", "L:SceneUnload");

                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");

                Assert.IsTrue(IsLoaded(lower.Scene), "戻ると、シーンが再生成される");
                Assert.AreNotEqual(firstScene, lower.Scene);
                Assert.AreEqual(2, context.Scenes().LoadCountOf("World"));
                Assert.AreEqual(
                    lower.Scene,
                    a.Root!.scene,
                    "再生成したインスタンスは、再生成したシーンにいる"
                );
                log.AssertOrder(
                    "L:SceneUnload",
                    "L:SceneLoaded",
                    "A:Instantiated",
                    "L:Enter(Resumed,reloaded)",
                    "A:Enter(Resumed,reloaded)"
                );

                lowerRelease.TrySetResult("end");
                await TestAsync.Result(lowerTask, "背後の結果");
            });

        [UnityTest]
        public IEnumerator Empty_scene_is_recreated_after_being_unloaded() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var lowerRelease = new UniTaskCompletionSource<string>();
                var a = new ProbeScreen("A", log);
                var lower = Waiting(lowerRelease, s => s.NewLayer().ShowAsync(a, "a"));
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "背後の表示");
                var firstScene = lower.Scene;
                // 利用者が、Session のシーンに自分で置いた物
                var extra = TestSceneLoader.AddRoot(firstScene, "Extra");

                var upper = new ProbeScreen("U", log) { BelowMode = BelowMode.Unload };
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");
                await UniTask.Yield();

                Assert.IsFalse(IsLoaded(firstScene), "基盤が作った空のシーンも、アンロードされる");
                Assert.IsTrue(extra == null, "シーンに置いてあった物は、シーンと一緒に破棄される");

                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");

                Assert.IsTrue(IsLoaded(lower.Scene), "戻ると、空のシーンが再生成される");
                Assert.AreEqual(lower.Scene, a.Root!.scene);

                lowerRelease.TrySetResult("end");
                await TestAsync.Result(lowerTask, "背後の結果");
            });

        [UnityTest]
        public IEnumerator Created_scene_is_not_made_active() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                context
                    .Scenes()
                    .Register("World", scene => TestSceneLoader.AddRoot(scene, "WorldRoot"));
                var lowerRelease = new UniTaskCompletionSource<string>();
                var lower = Waiting(lowerRelease, scene: "World");
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(
                    () => context.Sessions.Count == 1 && !context.IsOperating,
                    "背後の開始"
                );
                Assert.AreEqual(
                    lower.Scene,
                    SceneManager.GetActiveScene(),
                    "アセットから読み込んだシーンは、アクティブになる"
                );

                // シーンを宣言しないポップアップを重ねる
                var popup = new ProbeScreen("P", log);
                var popupTask = popup.CallAsync(lower, "p");
                await TestAsync.Until(() => log.Contains("P:Enter(Opened)"), "ポップアップの表示");

                Assert.AreNotEqual(
                    lower.Scene,
                    popup.Root!.scene,
                    "ポップアップは、自分の Session の空のシーンにいる"
                );
                Assert.AreEqual(
                    lower.Scene,
                    SceneManager.GetActiveScene(),
                    "基盤が作った空のシーンは、アクティブにしない（照明の設定が変わるため）"
                );

                popup.Finish("x");
                await TestAsync.Result(popupTask, "ポップアップの結果");
                lowerRelease.TrySetResult("end");
                await TestAsync.Result(lowerTask, "背後の結果");
            });

        [UnityTest]
        public IEnumerator Session_is_notified_when_covered_and_uncovered() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var lowerRelease = new UniTaskCompletionSource<string>();
                var a = new ProbeScreen("A", log);
                var lower = Waiting(
                    lowerRelease,
                    s => s.NewLayer().ShowAsync(a, "a"),
                    log: log,
                    name: "L"
                );
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "背後の表示");
                Assert.IsFalse(log.Contains("L:Exit(Paused)"));

                var upper = new ProbeScreen("U", log);
                var upperTask = upper.CallAsync(lower, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");
                log.AssertOrder("A:Exit(Paused)", "L:Exit(Paused)", "U:Enter(Opened)");
                Assert.IsFalse(log.Contains("L:Enter(Resumed)"));

                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");
                log.AssertOrder("L:Exit(Paused)", "L:Enter(Resumed)", "A:Enter(Resumed)");
                Assert.AreEqual(1, log.CountOf("L:Exit(Paused)"));
                Assert.AreEqual(1, log.CountOf("L:Enter(Resumed)"));

                lowerRelease.TrySetResult("end");
                await TestAsync.Result(lowerTask, "背後の結果");
            });

        /// <summary>
        /// README の「Session に起きたことは、出ている Screen に届く」の表と、同じ順になることを確かめる。
        /// </summary>
        [UnityTest]
        public IEnumerator Session_events_reach_its_screens_in_documented_order() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var release = new UniTaskCompletionSource<string>();
                var back = new ProbeScreen("Back", log);
                var front = new ProbeScreen("Front", log);
                var session = Waiting(
                    release,
                    s =>
                    {
                        var layer = s.NewLayer();
                        return s.ShowAll(layer.With(back, "b"), s.NewLayer().With(front, "f"));
                    },
                    scene: "World",
                    log: log,
                    name: "L"
                );

                void AssertLog(string what, params string[] expected)
                {
                    CollectionAssert.AreEqual(expected, log.Entries, $"{what}: {log}");
                    log.Clear();
                }

                var task = session.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("Front:Enter(Opened)"), "表示");
                AssertLog(
                    "呼んで、出す",
                    "L:Initialize(l)",
                    "L:SceneLoaded",
                    "L:Enter(Opened)",
                    "L:Start",
                    "Back:Initialize(b)",
                    "Back:Instantiated",
                    "Front:Initialize(f)",
                    "Front:Instantiated",
                    "Back:Enter(Opened)",
                    "Front:Enter(Opened)"
                );

                // 上の Session は、記録を混ぜないように、別の記録先を使う
                var upper = new ProbeScreen("U", new EventLog()) { BelowMode = BelowMode.Unload };
                var upperTask = upper.CallAsync(session, "u");
                await TestAsync.Until(
                    () => upper.HasPrefabInstance && !context.IsOperating,
                    "上の表示"
                );
                AssertLog(
                    "背後に回って、アンロードされる",
                    "Front:Exit(Paused)",
                    "Back:Exit(Paused)",
                    "L:Exit(Paused)",
                    "Front:InstanceDestroy",
                    "Back:InstanceDestroy",
                    "L:SceneUnload"
                );

                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");
                AssertLog(
                    "作り直されて、最前面に戻る",
                    "L:SceneLoaded",
                    "Back:Instantiated",
                    "Front:Instantiated",
                    "L:Enter(Resumed,reloaded)",
                    "Back:Enter(Resumed,reloaded)",
                    "Front:Enter(Resumed,reloaded)"
                );

                release.TrySetResult("end");
                await TestAsync.Result(task, "結果");
                AssertLog(
                    "閉じる",
                    "Front:Exit(Closed)",
                    "Back:Exit(Closed)",
                    "L:Exit(Closed)",
                    "Front:InstanceDestroy",
                    "Front:Dispose",
                    "Back:InstanceDestroy",
                    "Back:Dispose",
                    "L:SceneUnload",
                    "L:Dispose"
                );
            });

        [UnityTest]
        public IEnumerator Covering_cuts_input_of_everything_in_lower_session_scene() =>
            UniTask.ToCoroutine(async () =>
            {
                var eventSystemObject = new GameObject("EventSystem", typeof(EventSystem));
                try
                {
                    var log = new EventLog();
                    var context = TestContext.Create();
                    // Screen のプレハブの外に、カメラのレイキャスターと、選択できる物を持つシーン
                    context
                        .Scenes()
                        .Register("World", scene =>
                        {
                            TestSceneLoader.AddRoot(
                                scene,
                                "WorldCamera",
                                typeof(Camera),
                                typeof(PhysicsRaycaster)
                            );
                            TestSceneLoader.AddRoot(scene, "WorldButton");
                        });
                    var lowerRelease = new UniTaskCompletionSource<string>();
                    var lower = Waiting(lowerRelease, scene: "World");
                    var lowerTask = lower.CallAsync(context, "l");
                    await TestAsync.Until(
                        () => context.Sessions.Count == 1 && !context.IsOperating,
                        "背後の開始"
                    );
                    var raycaster = lower.Part<PhysicsRaycaster>();
                    var button = lower.Scene.GetRootGameObjects()[1];
                    EventSystem.current.SetSelectedGameObject(button);
                    Assert.IsTrue(raycaster.enabled);

                    // 背後をそのままにするポップアップを重ねる
                    var popup = new ProbeScreen("P", log);
                    var popupTask = popup.CallAsync(lower, "p");
                    await TestAsync.Until(
                        () => log.Contains("P:Enter(Opened)"),
                        "ポップアップの表示"
                    );

                    Assert.IsFalse(
                        raycaster.enabled,
                        "Screen のプレハブの外にあるレイキャスターも、切られる"
                    );
                    Assert.IsNull(
                        EventSystem.current.currentSelectedGameObject,
                        "Screen のプレハブの外にある物の選択も、外される"
                    );

                    popup.Finish("x");
                    await TestAsync.Result(popupTask, "ポップアップの結果");
                    Assert.IsTrue(raycaster.enabled, "最前面に戻ると、レイキャスターは元に戻る");

                    lowerRelease.TrySetResult("end");
                    await TestAsync.Result(lowerTask, "背後の結果");
                }
                finally
                {
                    Object.Destroy(eventSystemObject);
                }
            });

        [UnityTest]
        public IEnumerator Scene_canvases_are_drawn_behind_all_screens() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                context
                    .Scenes()
                    .Register("World", scene =>
                    {
                        var canvas = TestSceneLoader.AddRoot(
                            scene,
                            "Background",
                            typeof(RectTransform),
                            typeof(Canvas)
                        );
                        canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                        canvas.GetComponent<Canvas>().sortingOrder = 500;
                    });
                var release = new UniTaskCompletionSource<string>();
                var screen = new ProbeScreen("S", log, TestPrefabs.Canvases(1));
                var session = Waiting(
                    release,
                    s => s.NewLayer().ShowAsync(screen, "a"),
                    scene: "World"
                );

                var task = session.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("S:Enter(Opened)"), "入場");

                Assert.Less(
                    session.Part<Canvas>().sortingOrder,
                    screen.Canvases[0].sortingOrder,
                    "Session のシーンに置いた Canvas は、一番奥の Layer の Screen より奥に描かれる"
                );

                release.TrySetResult("end");
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Canvas_order_follows_layer_number_before_and_after_reload() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                context
                    .Scenes()
                    .Register("World", scene =>
                    {
                        var canvas = TestSceneLoader.AddRoot(
                            scene,
                            "Background",
                            typeof(RectTransform),
                            typeof(Canvas)
                        );
                        canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                        canvas.GetComponent<Canvas>().sortingOrder = 500;
                    });
                // Layer の番号：一番下の Session のシーンが 0。上の Session は、シーンが 1、Screen の段が 2
                var rootRelease = new UniTaskCompletionSource<string>();
                var root = Waiting(rootRelease);
                var rootTask = root.CallAsync(context, "r");
                await TestAsync.Until(
                    () => context.Sessions.Count == 1 && !context.IsOperating,
                    "一番下の開始"
                );
                var release = new UniTaskCompletionSource<string>();
                var screen = new ProbeScreen("S", log, TestPrefabs.Canvases(1));
                var session = Waiting(
                    release,
                    s => s.NewLayer().ShowAsync(screen, "a"),
                    scene: "World"
                );
                var task = session.CallAsync(root, "a");
                await TestAsync.Until(() => log.Contains("S:Enter(Opened)"), "入場");

                Assert.AreEqual(100, session.Part<Canvas>().sortingOrder, "シーンの Canvas");
                Assert.AreEqual(200, screen.Canvases[0].sortingOrder, "Screen の Canvas");

                var upper = new ProbeScreen("U", log) { BelowMode = BelowMode.Unload };
                var upperTask = upper.CallAsync(session, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");
                Assert.IsNull(screen.Root, "背後は、アンロードされている");
                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");

                Assert.AreEqual(100, session.Part<Canvas>().sortingOrder, "再生成したシーン");
                Assert.AreEqual(200, screen.Canvases[0].sortingOrder, "再生成した Screen");

                release.TrySetResult("end");
                await TestAsync.Result(task, "結果");
                rootRelease.TrySetResult("end");
                await TestAsync.Result(rootTask, "一番下の結果");
            });

        [UnityTest]
        public IEnumerator Scene_load_failure_fails_the_call_and_restores_lower() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                context.Scenes().Failures["Broken"] = new InvalidOperationException("scene failed");
                var lowerRelease = new UniTaskCompletionSource<string>();
                var a = new ProbeScreen("A", log);
                var lower = Waiting(lowerRelease, s => s.NewLayer().ShowAsync(a, "a"));
                var lowerTask = lower.CallAsync(context, "l");
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "背後の表示");

                var upperRelease = new UniTaskCompletionSource<string>();
                var upper = Waiting(upperRelease, scene: "Broken", log: log, name: "U");
                var caught = await TestAsync.Settle(upper.CallAsync(lower, "u"), "上の呼び出し");

                Assert.AreEqual("scene failed", caught?.Message, "原因が、そのまま届く");
                Assert.AreEqual(
                    1,
                    context.Sessions.Count,
                    "開けなかった Session は、スタックに入らない"
                );
                Assert.IsTrue(a.Root!.activeSelf, "背後は、アクティブなまま");
                Assert.IsFalse(
                    log.Contains("U:SceneLoaded"),
                    "シーンができた後のフックは、呼ばれない"
                );
                Assert.IsFalse(log.Contains("U:SceneUnload"), "対になるフックも、呼ばれない");
                log.AssertOrder("A:Exit(Paused)", "A:Enter(Resumed)");

                lowerRelease.TrySetResult("end");
                await TestAsync.Result(lowerTask, "背後の結果");
            });

        [UnityTest]
        public IEnumerator Scene_loaded_hook_failure_fails_the_call_and_unloads_the_scene() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                context
                    .Scenes()
                    .Register("World", scene => TestSceneLoader.AddRoot(scene, "WorldRoot"));
                var release = new UniTaskCompletionSource<string>();
                var session = Waiting(release, scene: "World", log: log, name: "W");
                session.SceneLoadedException = new InvalidOperationException("hook failed");

                var caught = await TestAsync.Settle(session.CallAsync(context, "a"), "呼び出し");

                Assert.AreEqual("hook failed", caught?.Message, "原因が、そのまま届く");
                Assert.AreEqual(
                    0,
                    context.Sessions.Count,
                    "開けなかった Session は、スタックに入らない"
                );
                Assert.AreEqual(
                    1,
                    context.Scenes().UnloadCount,
                    "読み込んだシーンは、アンロードされる"
                );
                Assert.IsFalse(IsLoaded(session.Scene));
                log.AssertOrder("W:SceneLoaded", "W:SceneUnload");
            });

        [UnityTest]
        public IEnumerator Too_many_canvases_in_scene_fails_the_call() =>
            UniTask.ToCoroutine(async () =>
            {
                var context = TestContext.Create();
                context
                    .Scenes()
                    .Register("Crowded", scene =>
                    {
                        var root = TestSceneLoader.AddRoot(scene, "Root", typeof(RectTransform));
                        for (var i = 0; i < 101; i++)
                        {
                            var child = new GameObject(
                                $"Canvas{i}",
                                typeof(RectTransform),
                                typeof(Canvas)
                            );
                            child.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                            child.transform.SetParent(root.transform, false);
                        }
                    });
                var release = new UniTaskCompletionSource<string>();
                var session = Waiting(release, scene: "Crowded");

                var caught = await TestAsync.Settle(session.CallAsync(context, "a"), "呼び出し");

                Assert.IsInstanceOf<ScreenOperationException>(
                    caught,
                    "シーンに置ける Canvas の数を超えたら、呼べない"
                );
                Assert.AreEqual(0, context.Sessions.Count);
                Assert.AreEqual(
                    1,
                    context.Scenes().UnloadCount,
                    "読み込んだシーンは、アンロードされる"
                );
            });

        [UnityTest]
        public IEnumerator Cover_is_lifted_when_session_with_scene_shows_no_screen() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var transition = new RecordingTransition(log);
                var context = TestContext.Create(transition);
                context
                    .Scenes()
                    .Register("World", scene => TestSceneLoader.AddRoot(scene, "WorldRoot"));
                var release = new UniTaskCompletionSource<string>();
                // シーンを持つが、Screen は出さない
                var session = Waiting(release, scene: "World", log: log, name: "W");

                var task = session.CallAsync(context, "a");
                await TestAsync.Until(
                    () => context.Sessions.Count == 1 && !context.IsOperating,
                    "開始"
                );
                await UniTask.Yield();

                Assert.IsFalse(
                    transition.IsCovering,
                    "シーンという見せる物があるので、StartAsync が終わったら、画面が見える"
                );
                log.AssertOrder("Transition:Out", "W:SceneLoaded", "Transition:In");

                release.TrySetResult("end");
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Cover_stays_until_first_show_ends_when_session_with_scene_shows_a_screen() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var transition = new RecordingTransition(log);
                var context = TestContext.Create(transition);
                context
                    .Scenes()
                    .Register("World", scene => TestSceneLoader.AddRoot(scene, "WorldRoot"));
                var release = new UniTaskCompletionSource<string>();
                // StartAsync で、Screen を出す。プレハブの読み込みは、合図まで終わらない
                var gate = new UniTaskCompletionSource();
                var screen = new ProbeScreen("S", log, TestPrefabs.Gated(gate));
                var session = Waiting(
                    release,
                    s => s.NewLayer().ShowAsync(screen, "a"),
                    scene: "World"
                );

                var task = session.CallAsync(context, "a");
                await TestAsync.Until(() => context.Sessions.Count == 1, "開始");
                await UniTask.Yield();
                await UniTask.Yield();
                Assert.IsTrue(
                    transition.IsCovering,
                    "最初の Screen を出している途中は、画面は隠れたまま"
                );

                gate.TrySetResult();
                await TestAsync.Until(() => log.Contains("S:Enter(Opened)"), "入場");
                await UniTask.Yield();
                Assert.IsFalse(transition.IsCovering);
                log.AssertOrder("Transition:Out", "S:Enter(Opened)", "Transition:In");
                Assert.AreEqual(1, log.CountOf("Transition:In"));

                release.TrySetResult("end");
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Lower_canceled_during_upper_scene_load_is_not_resumed() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var lowerRelease = new UniTaskCompletionSource<string>();
                var a = new ProbeScreen("A", log);
                var lower = Waiting(
                    lowerRelease,
                    s => s.NewLayer().ShowAsync(a, "a"),
                    log: log,
                    name: "L"
                );
                using var cancellation = new CancellationTokenSource();
                var lowerTask = lower.CallAsync(context, "l", cancellation.Token);
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "背後の表示");

                // 上のシーンの読み込みが終わらないうちに、背後をキャンセルする
                var gate = new UniTaskCompletionSource();
                context.Scenes().Gates["Slow"] = gate;
                var upperRelease = new UniTaskCompletionSource<string>();
                var upper = Waiting(upperRelease, scene: "Slow");
                var upperTask = upper.CallAsync(lower, "u");
                await UniTask.Yield();
                cancellation.Cancel();
                gate.TrySetResult();

                Assert.IsInstanceOf<OperationCanceledException>(
                    await TestAsync.Settle(upperTask, "上の終了")
                );
                await TestAsync.Settle(lowerTask, "背後の終了");

                Assert.AreEqual(0, context.Sessions.Count);
                Assert.IsTrue(log.Contains("L:Exit(Paused)"));
                Assert.IsFalse(
                    log.Contains("L:Enter(Resumed)"),
                    "これから閉じる背後の Session に、戻った通知は届かない"
                );
                Assert.IsFalse(
                    log.Contains("A:Enter(Resumed)"),
                    "これから閉じる背後の Screen に、再開は届かない"
                );
            });

        /// <summary>
        /// シーンのアセットを持つ Session が Screen A を出し、上に呼んだ Session から戻るときに、シーンを再生成できなかった状態を作る。
        /// その後、読み込めるようにしてから、<paramref name="then"/> を、背後の Session の続きとして走らせる。
        /// </summary>
        private static async UniTask<(
            ScriptSession lower,
            UniTask<string> task,
            UniTaskCompletionSource<string> release
        )> FailedRestore(
            SessionContext context,
            EventLog log,
            ProbeScreen a,
            Func<ScriptSession, TestLayer, UniTask> then
        )
        {
            context
                .Scenes()
                .Register("World", scene => TestSceneLoader.AddRoot(scene, "WorldRoot"));
            var next = new UniTaskCompletionSource();
            var release = new UniTaskCompletionSource<string>();
            var lower = new ScriptSession(
                async (s, _, cancellationToken) =>
                {
                    var layer = s.NewLayer();
                    await layer.ShowAsync(a, "a");
                    await next.Task;
                    await then(s, layer);
                    return await release.Task.AttachExternalCancellation(cancellationToken);
                },
                scene: "World",
                log: log,
                name: "L"
            );
            var lowerTask = lower.CallAsync(context, "l");
            await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "背後の表示");

            // 背後をアンロードする Session を重ね、戻るときのシーンの読み直しを失敗させる
            var upper = new ProbeScreen("U", log) { BelowMode = BelowMode.Unload };
            var upperTask = upper.CallAsync(lower, "u");
            await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");
            context.Scenes().Failures["World"] = new InvalidOperationException("restore failed");
            LogAssert.Expect(LogType.Exception, new Regex("restore failed"));
            upper.Finish("x");
            await TestAsync.Result(upperTask, "上の結果");
            Assert.IsFalse(IsLoaded(lower.Scene), "シーンを再生成できなかった");

            context.Scenes().Failures.Clear();
            next.TrySetResult();
            return (lower, lowerTask, release);
        }

        private static int LoadedSceneCount(string prefix)
        {
            var count = 0;
            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded && scene.name.StartsWith(prefix, StringComparison.Ordinal))
                {
                    count++;
                }
            }

            return count;
        }

        [UnityTest]
        public IEnumerator Scene_is_reopened_on_next_show_after_failed_restore() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var b = new ProbeScreen("B", log);
                // 次に Screen を出すときに、もう一度シーンを用意する
                var (lower, lowerTask, release) = await FailedRestore(context, log, a, (s, _) =>
                    s.NewLayer().ShowAsync(b, "b")
                );
                await TestAsync.Until(() => log.Contains("B:Enter(Opened)"), "次の表示");

                Assert.IsTrue(IsLoaded(lower.Scene), "出すときに、シーンを再生成する");
                Assert.AreEqual(
                    lower.Scene,
                    b.Root!.scene,
                    "出した Screen のインスタンスは、Session のシーンにいる"
                );
                Assert.AreEqual(
                    lower.Scene,
                    a.Root!.scene,
                    "アンロードしてあった Screen のインスタンスも、再生成される"
                );
                Assert.AreEqual(
                    lower.Scene,
                    SceneManager.GetActiveScene(),
                    "再生成したシーンが、アクティブになる"
                );

                release.TrySetResult("end");
                await TestAsync.Result(lowerTask, "背後の結果");
            });

        [UnityTest]
        public IEnumerator Reopened_scene_is_not_loaded_again_when_upper_session_returns() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var b = new ProbeScreen("B", log);
                var (lower, lowerTask, release) = await FailedRestore(context, log, a, (s, _) =>
                    s.NewLayer().ShowAsync(b, "b")
                );
                await TestAsync.Until(() => log.Contains("B:Enter(Opened)"), "次の表示");
                var scene = lower.Scene;
                var loads = context.Scenes().LoadCountOf("World");

                // 再生成した後で、上に Session を呼んで、戻る
                var upper = new ProbeScreen("U2", log);
                var upperTask = upper.CallAsync(lower, "u2");
                await TestAsync.Until(() => log.Contains("U2:Enter(Opened)"), "上の表示");
                Assert.IsFalse(
                    a.Root!.activeInHierarchy,
                    "シーンを再生成した Session も、上が出たら非アクティブになる"
                );
                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");

                Assert.AreEqual(
                    loads,
                    context.Scenes().LoadCountOf("World"),
                    "再生成したシーンを、もう一度読み込まない"
                );
                Assert.AreEqual(scene, lower.Scene);
                Assert.AreEqual(1, LoadedSceneCount("World@"), "古いシーンが、残っていない");
                Assert.IsTrue(a.Root.activeInHierarchy);
                // 再生成できたことは、次に戻ったときに、入場の通知で届く
                Assert.IsTrue(log.Contains("A:Enter(Resumed,reloaded)"));
                Assert.AreEqual(
                    1,
                    log.CountOf("L:SceneUnload"),
                    "アンロードする直前の通知は、アンロードした1回だけ"
                );

                release.TrySetResult("end");
                await TestAsync.Result(lowerTask, "背後の結果");
            });

        [UnityTest]
        public IEnumerator Screen_on_layer_is_restored_when_replacement_fails_after_reopen() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                // アンロードしてあった A が載っている Layer に、アセットを読み込めない B を出す
                var b = new ProbeScreen(
                    "B",
                    log,
                    TestPrefabs.Failing(new InvalidOperationException("load failed"))
                );
                Exception? caught = null;
                var (lower, lowerTask, release) = await FailedRestore(
                    context,
                    log,
                    a,
                    async (_, layer) =>
                        caught = await TestAsync.Settle(layer.ShowAsync(b, "b"), "入れ替え")
                );
                await TestAsync.Until(() => caught != null, "失敗");

                Assert.AreEqual("load failed", caught?.Message);
                Assert.IsFalse(
                    a.IsDisposedProbe,
                    "アセットの読み込みで失敗したときは、載っていた Screen は残る"
                );
                Assert.IsTrue(a.Root != null, "残った Screen のインスタンスは、再生成されている");
                Assert.AreEqual(lower.Scene, a.Root!.scene);
                Assert.IsTrue(b.IsDisposedProbe);

                release.TrySetResult("end");
                await TestAsync.Result(lowerTask, "背後の結果");
            });

        [UnityTest]
        public IEnumerator Cover_is_lifted_when_first_show_of_session_with_scene_fails() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var transition = new RecordingTransition(log);
                var context = TestContext.Create(transition);
                context
                    .Scenes()
                    .Register("World", scene => TestSceneLoader.AddRoot(scene, "WorldRoot"));
                // 最初に出す Screen が、待った後に失敗する。StartAsync は、失敗を受け止めて続ける
                var gate = new UniTaskCompletionSource();
                var key = TestPrefabs.FailingAfter(
                    gate,
                    new InvalidOperationException("load failed")
                );
                var screen = new ProbeScreen("S", log, key);
                var release = new UniTaskCompletionSource<string>();
                Exception? caught = null;
                var next = new UniTaskCompletionSource();
                var session = Waiting(
                    release,
                    async s =>
                    {
                        caught = await TestAsync.Settle(
                            s.NewLayer().ShowAsync(screen, "a"),
                            "出す"
                        );
                        await next.Task;
                    },
                    scene: "World"
                );

                var task = session.CallAsync(context, "a");
                await TestAsync.Until(() => context.Sessions.Count == 1, "開始");
                await UniTask.Yield();
                Assert.IsTrue(transition.IsCovering, "出している途中は、画面は隠れたまま");
                gate.TrySetResult();
                await TestAsync.Until(() => caught != null, "失敗");
                Assert.AreEqual("load failed", caught?.Message);
                for (var i = 0; i < 3; i++)
                {
                    await UniTask.Yield();
                }
                Assert.IsTrue(transition.IsCovering, "StartAsync が続いている間は、隠れたまま");

                next.TrySetResult();
                await TestAsync.Until(
                    () => !transition.IsCovering,
                    "シーンという見せる物があるので、出せなくても、画面が見える"
                );

                release.TrySetResult("end");
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Cover_is_not_lifted_when_first_show_fails_and_session_ends() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create(new RecordingTransition(log));
                context
                    .Scenes()
                    .Register("World", scene => TestSceneLoader.AddRoot(scene, "WorldRoot"));
                // 最初に出す Screen が、待った後に失敗する。StartAsync は、失敗を受け止めずに終わる
                var gate = new UniTaskCompletionSource();
                var key = TestPrefabs.FailingAfter(
                    gate,
                    new InvalidOperationException("load failed")
                );
                var screen = new ProbeScreen("S", log, key);
                var session = new ScriptSession(
                    async (s, _, _) =>
                    {
                        await s.NewLayer().ShowAsync(screen, "a");
                        return "end";
                    },
                    scene: "World"
                );

                var task = session.CallAsync(context, "a");
                await TestAsync.Until(() => context.Sessions.Count == 1, "開始");
                await UniTask.Yield();
                gate.TrySetResult();
                var caught = await TestAsync.Settle(task, "終了");
                await UniTask.Yield();
                await UniTask.Yield();

                Assert.AreEqual("load failed", caught?.Message);
                Assert.AreEqual(
                    1,
                    log.CountOf("Transition:Out"),
                    "すぐ閉じるのに、画面を見せて、隠し直すことはしない"
                );
                Assert.AreEqual(1, log.CountOf("Transition:In"));
            });

        [UnityTest]
        public IEnumerator Cover_is_not_lifted_when_session_with_scene_ends_without_waiting() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create(new RecordingTransition(log));
                context
                    .Scenes()
                    .Register("World", scene => TestSceneLoader.AddRoot(scene, "WorldRoot"));
                // StartAsync が、1度も待たずに、結果を返して閉じる
                var session = new ScriptSession(
                    (_, _, _) => UniTask.FromResult("end"),
                    scene: "World"
                );

                Assert.AreEqual(
                    "end",
                    await TestAsync.Result(session.CallAsync(context, "a"), "結果")
                );

                Assert.AreEqual(
                    1,
                    log.CountOf("Transition:Out"),
                    "画面を見せて、すぐ隠し直すことはしない"
                );
                Assert.AreEqual(1, log.CountOf("Transition:In"));
            });

        [UnityTest]
        public IEnumerator Cover_stays_when_scene_load_fails_over_session_showing_nothing() =>
            UniTask.ToCoroutine(async () =>
            {
                foreach (var cancels in new[] { false, true })
                {
                    var log = new EventLog();
                    var transition = new RecordingTransition(log);
                    var context = TestContext.Create(transition);
                    var a = new ProbeScreen("A", log);
                    var release = new UniTaskCompletionSource<string>();
                    Exception? caught = null;
                    var stayedCovered = false;
                    var flow = new ScriptSession(
                        async (s, _, _) =>
                        {
                            caught = await TestAsync.Settle(CallFailingScene(s, cancels), "上");
                            stayedCovered = transition.IsCovering && !log.Contains("Transition:In");

                            // 失敗を受け止めて、別の画面を出す
                            await s.NewLayer().ShowAsync(a, "a");
                            return await release.Task;
                        }
                    );
                    var task = flow.CallAsync(context, "f");
                    await TestAsync.Until(
                        () => log.Contains("A:Enter(Opened)") && !context.IsOperating,
                        "A の表示"
                    );

                    Assert.IsNotNull(caught);
                    Assert.IsTrue(stayedCovered, "見せる物が無い間は、隠したまま");
                    Assert.AreEqual(cancels, caught is OperationCanceledException);
                    Assert.IsFalse(transition.IsCovering, "画面を出すと、見える");
                    Assert.AreEqual(1, log.CountOf("Transition:In"));
                    log.AssertOrder("A:Enter(Opened)", "Transition:In");

                    release.TrySetResult("end");
                    await TestAsync.Result(task, "結果");
                    Assert.IsFalse(transition.IsCovering);
                }
            });

        [UnityTest]
        public IEnumerator Cover_is_lifted_when_scene_load_fails_over_session_showing_a_screen() =>
            UniTask.ToCoroutine(async () =>
            {
                foreach (var cancels in new[] { false, true })
                {
                    var log = new EventLog();
                    var transition = new RecordingTransition(log);
                    var context = TestContext.Create(transition);
                    var a = new ProbeScreen("A", log);
                    var lower = new ScriptSession(
                        async (s, _, _) =>
                        {
                            await s.NewLayer().ShowAsync(a, "a");
                            await TestAsync.Settle(CallFailingScene(s, cancels), "上");
                            Assert.IsFalse(transition.IsCovering, "背後の画面が見える");
                            Assert.IsTrue(a.Root!.activeInHierarchy);
                            // 閉じるときにも画面を見せるので、閉じる前に順番を見る
                            log.AssertOrder(
                                "A:Exit(Paused)",
                                "Transition:Out",
                                "A:Enter(Resumed)",
                                "Transition:In"
                            );
                            return "end";
                        }
                    );
                    await TestAsync.Result(lower.CallAsync(context, "l"), "結果");
                }
            });

        [UnityTest]
        public IEnumerator Cover_is_lifted_when_session_ends_after_failed_scene_load() =>
            UniTask.ToCoroutine(async () =>
            {
                foreach (var cancels in new[] { false, true })
                {
                    var log = new EventLog();
                    var transition = new RecordingTransition(log);
                    var context = TestContext.Create(transition);
                    var a = new ProbeScreen("A", log);

                    // 見せる物を出していない Session が、失敗を受け止めずに終わる
                    ScriptSession NewFlow() =>
                        new(
                            async (s, _, _) =>
                            {
                                await CallFailingScene(s, cancels);
                                return "end";
                            }
                        );

                    // 背後に、画面を出している Session がある
                    var lower = new ScriptSession(
                        async (s, _, _) =>
                        {
                            await s.NewLayer().ShowAsync(a, "a");
                            await TestAsync.Settle(NewFlow().CallAsync(s, "f"), "真ん中");
                            Assert.IsFalse(transition.IsCovering, "背後の画面が見える");
                            Assert.AreEqual(
                                2,
                                log.CountOf("Transition:In"),
                                "A を出したときと、真ん中が閉じたときだけ、画面が見える"
                            );
                            return "end";
                        }
                    );
                    await TestAsync.Result(lower.CallAsync(context, "l"), "結果");
                    Assert.IsFalse(transition.IsCovering);

                    // ルートが、そのまま終わる
                    var shown = log.CountOf("Transition:In");
                    Assert.IsNotNull(
                        await TestAsync.Settle(NewFlow().CallAsync(context, "r"), "ルート")
                    );
                    Assert.AreEqual(0, context.Sessions.Count);
                    Assert.IsFalse(transition.IsCovering, "全部閉じたら、画面が見える");
                    Assert.AreEqual(shown + 1, log.CountOf("Transition:In"));
                }
            });

        [UnityTest]
        public IEnumerator Cover_stays_until_lower_closes_when_both_are_canceled_during_scene_load() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var transition = new RecordingTransition(log);
                var context = TestContext.Create(transition);
                var a = new ProbeScreen("A", log);
                var lower = Waiting(new UniTaskCompletionSource<string>(), s =>
                    s.NewLayer().ShowAsync(a, "a")
                );
                using var cancellation = new CancellationTokenSource();
                var lowerTask = lower.CallAsync(context, "l", cancellation.Token);
                await TestAsync.Until(
                    () => log.Contains("A:Enter(Opened)") && !context.IsOperating,
                    "背後の表示"
                );

                // 上のシーンの読み込みが終わらないうちに、背後ごとキャンセルする。背後は、先に非アクティブにしてある
                var gate = new UniTaskCompletionSource();
                context.Scenes().Gates["Slow"] = gate;
                var upper = Waiting(new UniTaskCompletionSource<string>(), scene: "Slow");
                var upperTask = upper.CallAsync(lower, "u");
                await UniTask.Yield();
                Assert.IsFalse(a.Root!.activeInHierarchy);
                cancellation.Cancel();
                gate.TrySetResult();
                await TestAsync.Settle(upperTask, "上の終了");
                await TestAsync.Settle(lowerTask, "背後の終了");

                Assert.AreEqual(
                    2,
                    log.CountOf("Transition:In"),
                    "背後を出したときと、全部閉じたときだけ、画面が見える"
                );
                Assert.Less(log.IndexOf("A:Dispose"), log.LastIndexOf("Transition:In"));
                Assert.IsFalse(transition.IsCovering);
            });

        [UnityTest]
        public IEnumerator Cover_waits_until_uncover_finishes() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var transition = new SlowInTransition();
                var context = TestContext.Create(transition);
                context
                    .Scenes()
                    .Register("World", scene => TestSceneLoader.AddRoot(scene, "WorldRoot"));
                var screen = new ProbeScreen("S", log);
                var release = new UniTaskCompletionSource<string>();
                var session = Waiting(release, scene: "World");

                var task = session.CallAsync(context, "a");
                await TestAsync.Until(() => transition.IsUncovering, "画面を見せ始める");
                // 呼んだときに隠した画面を、まだ見せている途中に、画面を隠す演出つきで Screen を出す
                var showing = session.ShowWith(transition, session.NewLayer().With(screen, "a"));
                await UniTask.Yield();
                await UniTask.Yield();
                await UniTask.Yield();
                Assert.AreEqual(
                    1,
                    transition.OutCount,
                    "見せ終わるまで、次に画面を隠す演出は始まらない"
                );

                transition.Gate.TrySetResult();
                await TestAsync.Until(() => log.Contains("S:Enter(Opened)"), "入場");

                Assert.IsFalse(
                    transition.OutCalledDuringIn,
                    "画面を見せる演出の途中に、画面を隠す演出を重ねない"
                );
                Assert.AreEqual(2, transition.OutCount);
                await TestAsync.Done(showing, "出す");

                release.TrySetResult("end");
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Closed_screen_instance_is_destroyed() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var b = new ProbeScreen("B", log);
                var release = new UniTaskCompletionSource<string>();
                GameObject? rootOfA = null;
                ScriptSession? opened = null;
                var session = Waiting(release, async s =>
                {
                    opened = s;
                    var layer = s.NewLayer();
                    await layer.ShowAsync(a, "a");
                    rootOfA = a.Root;
                    await layer.ShowAsync(b, "b");
                });
                var task = session.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("B:Enter(Opened)"), "入れ替え");
                await UniTask.Yield();
                await UniTask.Yield();

                Assert.IsTrue(
                    rootOfA == null,
                    "入れ替えで出ていった Screen のインスタンスは、破棄される"
                );
                Assert.AreEqual(
                    1,
                    opened!.Scene.rootCount,
                    "シーンに残るのは、今出ている Screen のインスタンスだけ"
                );

                release.TrySetResult("end");
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Session_does_not_receive_parts_of_screen_just_closed() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var release = new UniTaskCompletionSource<string>();
                Exception? afterClose = null;
                var session = Waiting(release, async s =>
                {
                    var layer = s.NewLayer();
                    await layer.ShowAsync(a, "a");
                    await layer.CloseAsync();
                    // 閉じた直後。破棄は、このフレームの終わりまで遅れる
                    try
                    {
                        s.Part<TestView>();
                    }
                    catch (Exception exception)
                    {
                        afterClose = exception;
                    }
                });
                var task = session.CallAsync(context, "a");
                await TestAsync.Until(() => log.Contains("A:Dispose"), "閉じる");

                Assert.IsInstanceOf<ScreenOperationException>(
                    afterClose,
                    "閉じたばかりの Screen のインスタンスは、Session のコンポーネントとして返らない"
                );

                release.TrySetResult("end");
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Active_scene_returns_to_original_when_scene_sessions_close() =>
            UniTask.ToCoroutine(async () =>
            {
                var context = TestContext.Create();
                context
                    .Scenes()
                    .Register("World", scene => TestSceneLoader.AddRoot(scene, "WorldRoot"));
                // 一覧の先頭ではないシーンを、アクティブにしておく
                var original = SceneManager.CreateScene("Original");
                SceneManager.SetActiveScene(original);

                var release = new UniTaskCompletionSource<string>();
                var session = Waiting(release, scene: "World");
                var task = session.CallAsync(context, "a");
                await TestAsync.Until(
                    () => context.Sessions.Count == 1 && !context.IsOperating,
                    "開始"
                );
                Assert.AreEqual(session.Scene, SceneManager.GetActiveScene());

                release.TrySetResult("end");
                await TestAsync.Result(task, "結果");

                Assert.AreEqual(
                    original,
                    SceneManager.GetActiveScene(),
                    "シーンを持つ Session が無くなったら、呼ぶ前にアクティブだったシーンに戻す"
                );
            });

        [UnityTest]
        public IEnumerator Failed_scene_load_under_cover_does_not_leave_lower_stopped() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create(new RecordingTransition(log));
                context.Scenes().Failures["Broken"] = new InvalidOperationException("scene failed");
                var bottomRelease = new UniTaskCompletionSource<string>();
                var a = new ProbeScreen("A", log);
                var bottom = Waiting(bottomRelease, s => s.NewLayer().ShowAsync(a, "a"));
                var bottomTask = bottom.CallAsync(context, "b");
                await TestAsync.Until(() => log.Contains("A:Enter(Opened)"), "一番下の表示");

                // Screen を出さない Session をはさむ。見せる物が無いので、画面は隠れたまま
                var middleRelease = new UniTaskCompletionSource<string>();
                var middle = Waiting(middleRelease);
                var middleTask = middle.CallAsync(bottom, "m");
                await TestAsync.Until(
                    () => context.Sessions.Count == 2 && !context.IsOperating,
                    "真ん中の開始"
                );
                Assert.IsTrue(a.Root!.activeSelf);

                // その上に、読み込めないシーンの Session を呼ぶ。画面を隠している間なので、読み込む前に背後を非アクティブにする
                var upper = Waiting(new UniTaskCompletionSource<string>(), scene: "Broken");
                var caught = await TestAsync.Settle(upper.CallAsync(middle, "u"), "上の呼び出し");

                Assert.AreEqual("scene failed", caught?.Message);
                Assert.IsTrue(
                    a.Root.activeSelf,
                    "先に非アクティブにした背後は、読み込みに失敗したら、元に戻す"
                );

                middleRelease.TrySetResult("end");
                await TestAsync.Result(middleTask, "真ん中の結果");
                bottomRelease.TrySetResult("end");
                await TestAsync.Result(bottomTask, "一番下の結果");
            });

        /// <summary> シーンの名前とプレハブのキーを、引数から決める Session と Screen </summary>
        private sealed class StageSession : Session<int, string>
        {
            public int NameCount { get; private set; }

            public StageScreen Screen { get; } = new();

            private int _stage;

            public void Finish(string result) => Complete(result);

            // 引数ではなく、初期化で決めた状態から、名前を作る
            protected override string GetSceneName(int stage)
            {
                NameCount++;
                return $"Stage{_stage}";
            }

            protected override UniTask InitializeAsync(
                int stage,
                CancellationToken cancellationToken
            )
            {
                _stage = stage;
                return UniTask.CompletedTask;
            }

            protected override UniTask StartAsync(CancellationToken cancellationToken) =>
                ShowAsync(NextLayer, Screen, _stage);
        }

        private sealed class StageScreen : Screen<int>
        {
            public int KeyCount { get; private set; }

            protected override string GetPrefabKey(int stage)
            {
                KeyCount++;
                return $"Hud{stage}";
            }
        }

        [UnityTest]
        public IEnumerator Scene_name_and_prefab_key_are_decided_once_from_args() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                TestPrefabs.Register("Hud7");
                var session = new StageSession();
                var task = session.CallAsync(context, 7);
                await TestAsync.Until(() => session.Screen.HasPrefabInstance, "表示");
                Assert.AreEqual(1, context.Scenes().LoadCountOf("Stage7"));
                Assert.AreEqual(1, context.Prefabs().LoadCountOf("Hud7"));

                // 背後でアンロードされて、最前面に戻る
                var upper = new ProbeScreen("U", log) { BelowMode = BelowMode.Unload };
                var upperTask = upper.CallAsync(session, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");
                Assert.IsFalse(session.Screen.HasPrefabInstance);
                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");

                Assert.AreEqual(2, context.Scenes().LoadCountOf("Stage7"), "同じ名前で再生成する");
                Assert.AreEqual(2, context.Prefabs().LoadCountOf("Hud7"), "同じキーで再生成する");
                Assert.AreEqual(1, session.NameCount, "名前を決めるのは、1回だけ");
                Assert.AreEqual(1, session.Screen.KeyCount, "キーを決めるのは、1回だけ");

                session.Finish("end");
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Instantiated_hook_failure_destroys_the_instance() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var key = TestPrefabs.Custom("Scoped");
                var screen = new ProbeScreen("S", log, key)
                {
                    InstantiatedException = new InvalidOperationException("hook failed"),
                };
                var release = new UniTaskCompletionSource<string>();
                Exception? caught = null;
                Exception? partAfterFailure = null;
                ScriptSession? opened = null;
                var session = Waiting(release, async s =>
                {
                    opened = s;
                    try
                    {
                        await s.NewLayer().ShowAsync(screen, "a");
                    }
                    catch (Exception exception)
                    {
                        caught = exception;
                    }

                    // 失敗した直後。インスタンスの破棄は、このフレームの終わりまで遅れる
                    try
                    {
                        s.Part<TestView>();
                    }
                    catch (Exception exception)
                    {
                        partAfterFailure = exception;
                    }
                });
                var task = session.CallAsync(context, "a");
                await TestAsync.Until(() => caught != null, "失敗");
                await UniTask.Yield();
                await UniTask.Yield();

                Assert.AreEqual("hook failed", caught?.Message);
                Assert.IsInstanceOf<ScreenOperationException>(
                    partAfterFailure,
                    "破棄を待っている物のコンポーネントは、Session のコンポーネントとして返らない"
                );
                Assert.AreEqual(0, opened!.Scene.rootCount, "インスタンスは、残らない");
                Assert.AreEqual(
                    1,
                    context.Prefabs().UnloadCountOf(key),
                    "読み込んだアセットは、解放される"
                );
                Assert.IsFalse(log.Contains("S:Instantiated"));

                release.TrySetResult("end");
                await TestAsync.Result(task, "結果");
            });
    }
}
