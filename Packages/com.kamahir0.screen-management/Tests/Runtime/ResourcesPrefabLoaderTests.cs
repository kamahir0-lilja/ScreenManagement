#nullable enable
using System;
using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Lilja.ScreenManagement.Tests
{
    /// <summary>
    /// 既定のローダーを、本物の Resources で動かす。テストの間だけ、プレハブのアセットを作る。
    /// </summary>
    public sealed class ResourcesPrefabLoaderTests
        : ScreenManagementTestBase,
            IPrebuildSetup,
            IPostBuildCleanup
    {
        private const string PrefabName = "LiljaResourceProbe";
        private const string Key = "LiljaScreenManagementTests/" + PrefabName;
        private const string Folder = "Assets/LiljaScreenManagementResourcesTest";
        private const string PrefabPath = Folder + "/Resources/" + Key + ".prefab";

        #region IPrebuildSetup / IPostBuildCleanup

        public void Setup()
        {
            // 前のテストが途中で止まると、残っていることがある
            Cleanup();
#if UNITY_EDITOR
            AssetDatabase.CreateFolder("Assets", "LiljaScreenManagementResourcesTest");
            AssetDatabase.CreateFolder(Folder, "Resources");
            AssetDatabase.CreateFolder($"{Folder}/Resources", "LiljaScreenManagementTests");
            CreatePrefab();
#endif
        }

        public void Cleanup()
        {
#if UNITY_EDITOR
            AssetDatabase.DeleteAsset(Folder);
#endif
        }

        #endregion

#if UNITY_EDITOR
        private static void CreatePrefab()
        {
            var root = new GameObject(PrefabName, typeof(RectTransform));
            root.AddComponent<TestView>();
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
        }
#endif

        /// <summary> 使われていないアセットをアンロードする </summary>
        private static async UniTask UnloadUnused()
        {
            await UniTask.DelayFrame(3);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            await Resources.UnloadUnusedAssets();
        }

        /// <summary> プレハブのアセットが、メモリにあるか。シーンにあるインスタンスは数えない </summary>
        private static bool IsInMemory()
        {
            foreach (var found in Resources.FindObjectsOfTypeAll<GameObject>())
            {
                if (found.name == PrefabName && !found.scene.IsValid())
                {
                    return true;
                }
            }
            return false;
        }

        [UnityTest]
        public IEnumerator Preloaded_resource_is_shown_without_waiting() =>
            UniTask.ToCoroutine(async () =>
            {
                var loader = new ResourcesPrefabLoader();
                var screen = new ProbeScreen("S", new EventLog(), Key);
                var isShownAtOnce = false;
                var session = new ScriptSession(
                    async (s, _, _) =>
                    {
                        s.PreloadKey(Key);
                        // 先読みの終わりを知る方法は無い。後から頼んだ読み込みが終われば、先読みも終わっている
                        (await loader.LoadAsync(Key, CancellationToken.None)).Dispose();
                        GC.Collect();
                        GC.WaitForPendingFinalizers();

                        var show = s.NewLayer().ShowAsync(screen, "a");
                        isShownAtOnce = screen.Root != null;
                        await show;
                        return "end";
                    }
                );
                var options = new SessionOptions { PrefabLoader = loader };
                await TestAsync.Result(SessionRoot.RunAsync(session, "args", options), "結果");

                Assert.IsTrue(
                    isShownAtOnce,
                    "先読みが終わっていれば、次のフレームを待たずに、生成まで進む"
                );
            });

        [UnityTest]
        public IEnumerator Unused_resource_can_be_unloaded() =>
            UniTask.ToCoroutine(async () =>
            {
                var loader = new ResourcesPrefabLoader();
                var handle = await loader.LoadAsync(Key, CancellationToken.None);
                Assert.IsTrue(IsInMemory(), "読み込んだプレハブを、数えられること");

                handle.Dispose();
                await UnloadUnused();
                Assert.IsFalse(IsInMemory(), "ローダーが覚えていても、アンロードできる");

                GC.KeepAlive(loader);
            });

        [UnityTest]
        public IEnumerator Canceled_resource_load_throws() =>
            UniTask.ToCoroutine(async () =>
            {
                using var cancellation = new CancellationTokenSource();
                var task = new ResourcesPrefabLoader().LoadAsync(Key, cancellation.Token);
                cancellation.Cancel();

                Assert.IsInstanceOf<OperationCanceledException>(
                    await TestAsync.Settle(task, "読み込み")
                );
            });

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator Destroyed_resource_is_loaded_again() =>
            UniTask.ToCoroutine(async () =>
            {
                var loader = new ResourcesPrefabLoader();
                var handle = await loader.LoadAsync(Key, CancellationToken.None);
                // C# のオブジェクトは、持ったままにする
                var old = handle.Prefab;
                handle.Dispose();

                // エディタでは、アンロードしただけのアセットは、使うときに読み直されるので、null と等しくならない。
                // アセットを作り直して、前の物を使えなくする
                AssetDatabase.DeleteAsset(PrefabPath);
                CreatePrefab();
                Assert.IsTrue(old == null);

                var again = await loader.LoadAsync(Key, CancellationToken.None);
                Assert.IsTrue(again.Prefab != null, "破棄された物は返さず、読み込み直す");
            });
#endif
    }
}
