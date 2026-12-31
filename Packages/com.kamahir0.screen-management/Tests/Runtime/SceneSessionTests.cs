using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;
#endif

namespace Lilja.ScreenManagement.Tests
{
    /// <summary>
    /// シーンのアセットを持つ Session と、既定のシーンの読み込み口を通した動作のテスト。
    /// テスト用のシーンは、このパッケージの Tests フォルダに同梱している。
    /// 名前でロードできるよう、テストの間だけ Build Settings に登録する。
    /// </summary>
    public sealed class SceneSessionTests
        : ScreenManagementTestBase,
            IPrebuildSetup,
            IPostBuildCleanup
    {
        private const string SceneName = "LiljaScreenManagementTestScene";

        #region IPrebuildSetup / IPostBuildCleanup

        public void Setup()
        {
#if UNITY_EDITOR
            var scenePath = GetScenePath();
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (!scenes.Exists(s => s.path == scenePath))
            {
                scenes.Add(new EditorBuildSettingsScene(scenePath, true));
                EditorBuildSettings.scenes = scenes.ToArray();
            }
#endif
        }

        public void Cleanup()
        {
#if UNITY_EDITOR
            var scenePath = GetScenePath();
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (scenes.RemoveAll(s => s.path == scenePath) > 0)
            {
                EditorBuildSettings.scenes = scenes.ToArray();
            }
#endif
        }

#if UNITY_EDITOR
        private static string GetScenePath()
        {
            // パッケージの導入方法（埋め込み、パス、Git URL）によらず、このテストが属するパッケージから解決する
            var package = PackageInfo.FindForAssembly(typeof(SceneSessionTests).Assembly);
            return $"{package.assetPath}/Tests/Runtime/Scenes/{SceneName}.unity";
        }
#endif

        #endregion

        // テストの枠組みが、テストクラスの実体を通して呼ぶ。static にしない。
#pragma warning disable CA1822
        [UnityTearDown]
        public IEnumerator UnloadTestScenes() =>
#pragma warning restore CA1822
            UniTask.ToCoroutine(async () =>
            {
                // テストが途中で失敗しても、ロードしたテスト用シーンを次のテストに残さない
                for (var i = SceneManager.sceneCount - 1; i >= 0; i--)
                {
                    var scene = SceneManager.GetSceneAt(i);
                    if (scene.name == SceneName && scene.isLoaded && SceneManager.sceneCount > 1)
                    {
                        await SceneManager.UnloadSceneAsync(scene);
                    }
                }
            });

        /// <summary>
        /// 同じ名前のシーンが既にロードされていても、Session は自分がロードしたシーンを掴み、
        /// 閉じるときも自分のシーンだけをアンロードする。
        /// </summary>
        [UnityTest]
        public IEnumerator Scene_session_owns_the_scene_it_loaded_even_if_same_name_is_loaded() =>
            UniTask.ToCoroutine(async () =>
            {
                var context = new SessionContext(null);

                // 先に、同じシーンを別途ロードしておく
                await SceneManager.LoadSceneAsync(SceneName, LoadSceneMode.Additive);
                var preexisting = SceneManager.GetSceneByName(SceneName);
                Assert.IsTrue(preexisting.isLoaded);
                Assert.AreEqual(1, CountLoadedTestScenes());

                var session = new SceneSession();
                var task = session.CallAsync(context, "x");
                await TestAsync.Until(() => session.Running, "中身の開始");

                Assert.AreEqual(2, CountLoadedTestScenes());
                Assert.IsTrue(session.View != null, "シーンの中のコンポーネントを受け取れていない");
                Assert.AreNotEqual(
                    preexisting,
                    session.View.gameObject.scene,
                    "先にロードしてあった同名のシーンを掴んでいる"
                );
                Assert.AreEqual(
                    session.Scene,
                    session.View.gameObject.scene,
                    "Session のシーンは、自分がロードしたシーン"
                );
                Assert.AreEqual(
                    session.Scene,
                    SceneManager.GetActiveScene(),
                    "アセットから読み込んだシーンは、アクティブになる"
                );

                session.Finish("result");
                await TestAsync.Result(task, "結果");

                Assert.IsTrue(
                    preexisting.isLoaded,
                    "先にロードしてあった同名のシーンがアンロードされた"
                );
                Assert.AreEqual(1, CountLoadedTestScenes());
            });

        /// <summary>
        /// シーンを用意した直後のフックは、コンポーネントの Start より前に呼ばれる。
        /// DI のスコープを、このフックの中で組み立てる書き方が、この順に頼っている。
        /// </summary>
        [UnityTest]
        public IEnumerator Scene_loaded_hook_runs_before_start_of_scene_components() =>
            UniTask.ToCoroutine(async () =>
            {
                var session = new SceneSession();
                var task = session.CallAsync(new SessionContext(null), "x");
                await TestAsync.Until(() => session.View != null, "シーンの用意");

                Assert.IsFalse(session.WasStartedOnLoaded, "フックの時点では、Start はまだ");
                await TestAsync.Until(() => session.View.IsStarted, "Start");

                session.Finish("end");
                await TestAsync.Result(task, "結果");
            });

        /// <summary>
        /// シーンのロード中にキャンセルしても、ロードされたシーンが残らない。
        /// </summary>
        [UnityTest]
        public IEnumerator Canceling_during_scene_load_does_not_leave_the_scene_loaded() =>
            UniTask.ToCoroutine(async () =>
            {
                var context = new SessionContext(null);
                using var cancellation = new CancellationTokenSource();
                var session = new SceneSession();

                var task = session.CallAsync(context, "x", cancellation.Token);
                // ロードの途中でキャンセルする
                cancellation.Cancel();

                var exception = await TestAsync.Settle(task, "キャンセルされた呼び出し");
                Assert.IsInstanceOf<OperationCanceledException>(exception);

                // 裏でロードが進む時間を与える
                await UniTask.Delay(TimeSpan.FromSeconds(0.5), DelayType.Realtime);

                Assert.AreEqual(
                    0,
                    CountLoadedTestScenes(),
                    "キャンセルしたロードのシーンが残っている"
                );
                Assert.AreEqual(0, context.Sessions.Count);
                Assert.IsFalse(session.Running, "中身は、始まらない");
            });

        private static int CountLoadedTestScenes()
        {
            var count = 0;
            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.name == SceneName && scene.isLoaded)
                {
                    count++;
                }
            }
            return count;
        }

        /// <summary>
        /// シーンのアセットを持つ Session。
        /// </summary>
        private sealed class SceneSession : Session<string, string>
        {
            protected override string GetSceneName(string args) => SceneName;

            public bool Running { get; private set; }

            public TestView View { get; private set; }

            public void Finish(string result)
            {
                _result.TrySetResult(result);
            }

            /// <summary> シーンを用意した直後のフックで、コンポーネントの Start が走っていたか </summary>
            public bool WasStartedOnLoaded { get; private set; }

            protected override void OnSceneLoaded()
            {
                View = Require<TestView>();
                WasStartedOnLoaded = View.IsStarted;
            }

            protected override async UniTask<string> RunAsync(
                string args,
                CancellationToken cancellationToken
            )
            {
                Running = true;
                return await _result.Task.AttachExternalCancellation(cancellationToken);
            }

            private readonly UniTaskCompletionSource<string> _result = new();
        }
    }
}
