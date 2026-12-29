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
#endif

namespace Lilja.ScreenManagement.Tests
{
    /// <summary>
    /// SceneViewHandle と既定のシーンローダーを通した動作のテスト。
    /// テスト用のシーンは、このパッケージの Tests フォルダに同梱している。
    /// 名前でロードできるよう、テストの間だけ Build Settings に登録する。
    /// </summary>
    public sealed class SceneViewHandleTests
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
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(
                typeof(SceneViewHandleTests).Assembly
            );
            return $"{package.assetPath}/Tests/Runtime/Scenes/{SceneName}.unity";
        }
#endif

        #endregion

        [UnityTearDown]
        public IEnumerator UnloadTestScenes() =>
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
        /// 同じ名前のシーンが既にロードされていても、画面は自分がロードしたシーンを掴み、
        /// 閉じるときも自分のシーンだけをアンロードする。
        /// </summary>
        [UnityTest]
        public IEnumerator Scene_screen_owns_the_scene_it_loaded_even_if_same_name_is_loaded() =>
            UniTask.ToCoroutine(async () =>
            {
                var context = GameScreenContext.CreateRoot(ITransition.None);

                // 先に、同じシーンを別途ロードしておく
                await SceneManager.LoadSceneAsync(SceneName, LoadSceneMode.Additive);
                var preexisting = SceneManager.GetSceneByName(SceneName);
                Assert.IsTrue(preexisting.isLoaded);
                Assert.AreEqual(1, CountLoadedTestScenes());

                var screen = new SceneScreen();
                var task = screen.CallAsync(context, "x");
                await TestAsync.Until(() => screen.Entered, "入場");
                Assert.AreEqual(2, CountLoadedTestScenes());
                Assert.IsTrue(screen.View != null, "シーンのビューが注入されていない");
                Assert.AreNotEqual(
                    preexisting,
                    screen.View.gameObject.scene,
                    "先にロードしてあった同名のシーンを掴んでいる"
                );

                screen.Finish("result");
                await TestAsync.Result(task, "結果");

                Assert.IsTrue(preexisting.isLoaded, "先にロードしてあった同名のシーンがアンロードされた");
                Assert.AreEqual(1, CountLoadedTestScenes());
            });

        /// <summary>
        /// シーンのロード中にキャンセルしても、ロードされたシーンが残らない。
        /// </summary>
        [UnityTest]
        public IEnumerator Canceling_during_scene_load_does_not_leave_the_scene_loaded() =>
            UniTask.ToCoroutine(async () =>
            {
                var context = GameScreenContext.CreateRoot(ITransition.None);
                using var cancellation = new CancellationTokenSource();

                var screen = new SceneScreen();
                var task = screen.CallAsync(context, "x", cancellation.Token);

                // ロードの途中でキャンセルする
                cancellation.Cancel();
                var exception = await TestAsync.Settle(task, "キャンセルされた呼び出し");
                Assert.IsInstanceOf<OperationCanceledException>(exception);

                // 裏でロードが進む時間を与える
                await UniTask.Delay(TimeSpan.FromSeconds(0.5), DelayType.Realtime);

                Assert.AreEqual(0, CountLoadedTestScenes(), "キャンセルしたロードのシーンが残っている");
                Assert.AreEqual(0, context.ActiveScreens.Count);
                Assert.IsFalse(screen.Entered);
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
        /// SceneViewHandle を使う画面。
        /// </summary>
        private sealed class SceneScreen : AwaitableGameScreen<string, string>
        {
            public bool Entered { get; private set; }

            public TestView View => _view;

            public void Finish(string result)
            {
                Complete(result);
            }

            protected override IViewHandle ViewHandle =>
                new SceneViewHandle(SceneName, unloadsAncestors: false);

            protected override UniTask EnterAsync(
                EnterContext context,
                CancellationToken cancellationToken
            )
            {
                Entered = true;
                return UniTask.CompletedTask;
            }

            [View]
            private TestView _view;
        }
    }
}
