using System;
using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.AddressableAssets;
#endif

namespace Lilja.ScreenManagement.Tests
{
    /// <summary>
    /// Addressables の読み込み口を、本物の Addressables で動かす。
    /// テストの間だけ、プレハブのアセットを作って、Addressables に登録する。
    /// ハンドルが持たれている数は、同じキーを自分でも読み込んでおいて、そのハンドルの参照の数で見る。
    /// </summary>
    public sealed class AddressablePrefabProviderTests
        : ScreenManagementTestBase,
            IPrebuildSetup,
            IPostBuildCleanup
    {
        private const string Key = "LiljaScreenManagementTests/Probe";
        private const string Folder = "Assets/LiljaScreenManagementAddressablesTest";
        private const string SettingsFolder = "Assets/AddressableAssetsData";

        #region IPrebuildSetup / IPostBuildCleanup

        public void Setup()
        {
#if UNITY_EDITOR
            // 元から Addressables の設定があるプロジェクトには、触らない（設定や、読み込み方の選択を、変えてしまうため）。
            // その場合は、準備をせず、テストは飛ばす
            if (
                AddressableAssetSettingsDefaultObject.SettingsExists
                || AssetDatabase.IsValidFolder(SettingsFolder)
            )
            {
                return;
            }

            if (!AssetDatabase.IsValidFolder(Folder))
            {
                AssetDatabase.CreateFolder("Assets", "LiljaScreenManagementAddressablesTest");
            }

            var root = new GameObject("AddressableProbe", typeof(RectTransform));
            root.AddComponent<TestView>();
            var path = $"{Folder}/Probe.prefab";
            PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            AssetDatabase.Refresh();

            var settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
            var entry = settings.CreateOrMoveEntry(
                AssetDatabase.AssetPathToGUID(path),
                settings.DefaultGroup
            );
            entry.address = Key;
            // アセットデータベースから直接読む方式。バンドルを作らずに動かせる
            settings.ActivePlayModeDataBuilderIndex = 0;
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
#endif
        }

        public void Cleanup()
        {
#if UNITY_EDITOR
            // 準備で作ったフォルダがあるときだけ、片付ける。作った設定は、プロジェクトの設定（EditorBuildSettings）にも登録されるので、両方消す
            if (!AssetDatabase.IsValidFolder(Folder))
            {
                return;
            }

            EditorBuildSettings.RemoveConfigObject(
                AddressableAssetSettingsDefaultObject.kDefaultConfigObjectName
            );
            AssetDatabase.DeleteAsset(SettingsFolder);
            AssetDatabase.DeleteAsset(Folder);
            AssetDatabase.SaveAssets();
#endif
        }

        #endregion

        /// <summary>
        /// 同じキーを自分でも読み込んでおく。このハンドルの参照の数が、「自分の1 + ほかが持っている数」になる。
        /// </summary>
        private static async UniTask<AsyncOperationHandle<GameObject>> Probe()
        {
            await Ready();

            // 先に、Addressables の初期化を済ませる。初期化の前に読み込むと、初期化を待つ別の処理に包まれたハンドルが返り、
            // その参照の数は、アセットが持たれている数にならない
            var initialize = Addressables.InitializeAsync(false);
            await initialize.ToUniTask();
            Addressables.Release(initialize);

            var handle = Addressables.LoadAssetAsync<GameObject>(Key);
            await handle.ToUniTask();
            Assert.AreEqual(
                AsyncOperationStatus.Succeeded,
                handle.Status,
                "テスト用のアセットを読み込めること"
            );
            return handle;
        }

        /// <summary>
        /// テスト用のアセットが登録されていなければ、テストを飛ばす。元から Addressables の設定があるプロジェクトでは、準備をしていない。
        /// </summary>
        private static async UniTask Ready()
        {
            var locations = Addressables.LoadResourceLocationsAsync(Key, typeof(GameObject));
            await locations.ToUniTask();
            var found =
                locations.Status == AsyncOperationStatus.Succeeded && locations.Result.Count > 0;
            Addressables.Release(locations);
            if (!found)
            {
                Assert.Ignore(
                    "プロジェクトに、元から Addressables の設定がある。設定を変えないために、このテストは動かさない。"
                );
            }
        }

        /// <summary>
        /// 持たれている数を読む。Addressables は、完了済みの処理にコールバックを足すと、次のフレームまで、参照を一時的に1つ増やす。
        /// 読み込んだ直後に数えると、その分が混ざるので、数フレーム待ってから読む。
        /// </summary>
        private static async UniTask<int> Count(AsyncOperationHandle<GameObject> probe)
        {
            await UniTask.DelayFrame(3);
            return probe.ReferenceCount;
        }

        [UnityTest]
        public IEnumerator Load_holds_one_handle_and_release_gives_it_back_once() =>
            UniTask.ToCoroutine(async () =>
            {
                var probe = await Probe();
                try
                {
                    var before = await Count(probe);
                    var provider = new AddressablePrefabProvider();

                    var load = await provider.LoadAsync(Key, CancellationToken.None);
                    Assert.IsTrue(load.Prefab != null);
                    Assert.IsNotNull(load.Prefab.GetComponent<TestView>());
                    Assert.IsNotNull(load.Release, "解放する物を返す");
                    Assert.AreEqual(
                        before + 1,
                        await Count(probe),
                        "読み込み1回につき、ハンドルを1つ持つ"
                    );

                    load.Release.Dispose();
                    Assert.AreEqual(
                        before,
                        await Count(probe),
                        "返された物を破棄すると、ハンドルを解放する"
                    );

                    load.Release.Dispose();
                    Assert.AreEqual(before, await Count(probe), "2回破棄しても、解放は1回だけ");
                }
                finally
                {
                    Addressables.Release(probe);
                }
            });

        [UnityTest]
        public IEnumerator Each_load_holds_its_own_handle() =>
            UniTask.ToCoroutine(async () =>
            {
                var probe = await Probe();
                try
                {
                    var before = await Count(probe);
                    var provider = new AddressablePrefabProvider();

                    var first = await provider.LoadAsync(Key, CancellationToken.None);
                    var second = await provider.LoadAsync(Key, CancellationToken.None);
                    Assert.AreEqual(
                        before + 2,
                        await Count(probe),
                        "読み込み口は、まとめない。数えるのは Addressables"
                    );

                    first.Release.Dispose();
                    Assert.AreEqual(before + 1, await Count(probe));
                    second.Release.Dispose();
                    Assert.AreEqual(before, await Count(probe));
                }
                finally
                {
                    Addressables.Release(probe);
                }
            });

        [UnityTest]
        public IEnumerator Canceled_load_does_not_leave_a_handle() =>
            UniTask.ToCoroutine(async () =>
            {
                await Ready();
                var provider = new AddressablePrefabProvider();
                using var cancellation = new CancellationTokenSource();

                // まだ誰も読み込んでいない状態で読み込みを始め、終わる前に、待つのをやめる
                var task = provider.LoadAsync(Key, cancellation.Token);
                cancellation.Cancel();
                var caught = await TestAsync.Settle(task, "読み込み");
                Assert.IsInstanceOf<OperationCanceledException>(caught);

                // 読み込みそのものが終わるのを待ってから、残っているハンドルを数える
                var probe = await Probe();
                try
                {
                    Assert.AreEqual(
                        1,
                        await Count(probe),
                        "待つのをやめた読み込みのハンドルは、残っていない"
                    );
                }
                finally
                {
                    Addressables.Release(probe);
                }
            });

        [UnityTest]
        public IEnumerator Unknown_key_fails() =>
            UniTask.ToCoroutine(async () =>
            {
                // Addressables が、見つからないキーをエラーとしてログに出す
                await Ready();
                LogAssert.ignoreFailingMessages = true;
                try
                {
                    var provider = new AddressablePrefabProvider();
                    var caught = await TestAsync.Settle(
                        provider.LoadAsync(
                            "LiljaScreenManagementTests/NoSuchKey",
                            CancellationToken.None
                        ),
                        "読み込み"
                    );
                    Assert.IsNotNull(caught, "読み込めないキーは、例外になる");
                    Assert.IsNotInstanceOf<OperationCanceledException>(caught);
                }
                finally
                {
                    LogAssert.ignoreFailingMessages = false;
                }
            });

        [UnityTest]
        public IEnumerator Screen_holds_the_asset_only_while_shown() =>
            UniTask.ToCoroutine(async () =>
            {
                var probe = await Probe();
                try
                {
                    var before = await Count(probe);
                    var log = new EventLog();
                    var options = new SessionOptions
                    {
                        PrefabProvider = new AddressablePrefabProvider(),
                    };
                    var first = new ProbeScreen("First", log, Key);
                    var second = new ProbeScreen("Second", log, Key);
                    var whileShown = -1;
                    var afterClose = -1;

                    var session = new ScriptSession(
                        async (s, _, _) =>
                        {
                            // 同じキーの Screen を2つ出す。基盤が1回にまとめるので、Addressables から見たハンドルは1つ
                            var back = s.NewLayer();
                            var front = s.NewLayer();
                            await back.ShowAsync(first, "a");
                            await front.ShowAsync(second, "b");
                            whileShown = await Count(probe);

                            await back.CloseAsync();
                            Assert.AreEqual(
                                whileShown,
                                await Count(probe),
                                "まだ1つが使っている間は、解放しない"
                            );
                            await front.CloseAsync();
                            afterClose = await Count(probe);
                            return "end";
                        }
                    );
                    await TestAsync.Result(SessionRoot.RunAsync(session, "args", options), "結果");

                    Assert.AreEqual(
                        before + 1,
                        whileShown,
                        "基盤は、1つのキーにつき、読み込み口のハンドルを1つだけ持つ"
                    );
                    Assert.AreEqual(before, afterClose, "最後の1つが閉じたら、解放する");
                }
                finally
                {
                    Addressables.Release(probe);
                }
            });
    }
}
