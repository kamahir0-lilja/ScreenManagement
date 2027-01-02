#nullable enable
using System;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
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
using UnityEditor.AddressableAssets.Settings;
#endif

namespace Lilja.ScreenManagement.Tests
{
    /// <summary>
    /// Addressables のローダーを、本物の Addressables で動かす。
    /// テストの間だけ、プレハブのアセットを作って、Addressables に登録する。
    /// ハンドルが持たれている数は、同じキーを自分でも読み込んでおいて、そのハンドルの参照の数で見る。
    /// </summary>
    public sealed class AddressablePrefabLoaderTests
        : ScreenManagementTestBase,
            IPrebuildSetup,
            IPostBuildCleanup
    {
        private const string Key = "LiljaScreenManagementTests/Probe";
        private const string OtherKey = "LiljaScreenManagementTests/Other";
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

            var settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
            AddPrefab(settings, "Probe", Key);
            AddPrefab(settings, "Other", OtherKey);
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

#if UNITY_EDITOR
        private static void AddPrefab(AddressableAssetSettings settings, string name, string key)
        {
            var root = new GameObject(name, typeof(RectTransform));
            root.AddComponent<TestView>();
            var path = $"{Folder}/{name}.prefab";
            PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            var entry = settings.CreateOrMoveEntry(
                AssetDatabase.AssetPathToGUID(path),
                settings.DefaultGroup
            );
            entry.address = key;
        }
#endif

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
                    var loader = new AddressablePrefabLoader();

                    var prefabHandle = await loader.LoadAsync(Key, CancellationToken.None);
                    Assert.IsTrue(prefabHandle.Prefab != null);
                    Assert.IsNotNull(prefabHandle.Prefab!.GetComponent<TestView>());
                    Assert.AreEqual(
                        before + 1,
                        await Count(probe),
                        "読み込み1回につき、Addressables のハンドルを1つ持つ"
                    );

                    prefabHandle.Dispose();
                    Assert.AreEqual(
                        before,
                        await Count(probe),
                        "PrefabHandle を破棄すると、Addressables のハンドルを解放する"
                    );

                    prefabHandle.Dispose();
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
                    var loader = new AddressablePrefabLoader();

                    var first = await loader.LoadAsync(Key, CancellationToken.None);
                    var second = await loader.LoadAsync(Key, CancellationToken.None);
                    Assert.AreEqual(
                        before + 2,
                        await Count(probe),
                        "ローダーは、まとめない。数えるのは Addressables"
                    );

                    first.Dispose();
                    Assert.AreEqual(before + 1, await Count(probe));
                    second.Dispose();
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
                var loader = new AddressablePrefabLoader();
                using var cancellation = new CancellationTokenSource();

                // まだ誰も読み込んでいない状態で読み込みを始め、終わる前に、待つのをやめる
                var task = loader.LoadAsync(Key, cancellation.Token);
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
        public IEnumerator Load_after_canceled_load_returns_its_own_prefab() =>
            UniTask.ToCoroutine(async () =>
            {
                await Ready();
                var loader = new AddressablePrefabLoader();
                using var cancellation = new CancellationTokenSource();
                var canceled = loader.LoadAsync(Key, cancellation.Token);
                cancellation.Cancel();
                Assert.IsInstanceOf<OperationCanceledException>(
                    await TestAsync.Settle(canceled, "読み込み")
                );

                // 待つのをやめても、前の読み込みは続いている。別のキーを待っている間に、前の読み込みが終わる
                var running = Addressables.LoadAssetAsync<GameObject>(Key);
                Assert.IsFalse(running.IsDone, "前の読み込みが、まだ続いていること");
                var loading = loader.LoadAsync(OtherKey, CancellationToken.None);
                running.WaitForCompletion();
                Addressables.Release(running);

                var handle = await loading;
                Assert.AreEqual("Other", handle.Prefab!.name);
                handle.Dispose();
            });

        [UnityTest]
        public IEnumerator Load_canceled_from_another_thread_ends_on_main_thread() =>
            UniTask.ToCoroutine(async () =>
            {
                await Ready();
                var mainThreadId = Environment.CurrentManagedThreadId;
                var threadId = 0;
                using var cancellation = new CancellationTokenSource();
                async UniTask Load()
                {
                    try
                    {
                        await new AddressablePrefabLoader().LoadAsync(Key, cancellation.Token);
                    }
                    finally
                    {
                        threadId = Environment.CurrentManagedThreadId;
                    }
                }

                var loading = Load();
                await Task.Run(() => cancellation.Cancel());

                Assert.IsInstanceOf<OperationCanceledException>(
                    await TestAsync.Settle(loading, "読み込み")
                );
                Assert.AreEqual(mainThreadId, threadId, "例外は、メインスレッドで届く");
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
                    var loader = new AddressablePrefabLoader();
                    var caught = await TestAsync.Settle(
                        loader.LoadAsync(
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
                        PrefabLoader = new AddressablePrefabLoader(),
                    };
                    var first = new ProbeScreen("First", log, Key);
                    var second = new ProbeScreen("Second", log, Key);
                    var whileShown = -1;
                    var afterClose = -1;

                    var session = new ScriptSession(
                        async (s, _, _) =>
                        {
                            // 同じキーの Screen を2つ出す。Screen ごとに読み込むので、Addressables から見たハンドルも2つ
                            var back = s.NewLayer();
                            var front = s.NewLayer();
                            await back.ShowAsync(first, "a");
                            await front.ShowAsync(second, "b");
                            whileShown = await Count(probe);

                            await back.CloseAsync();
                            Assert.AreEqual(
                                whileShown - 1,
                                await Count(probe),
                                "閉じた Screen の分だけを、解放する"
                            );
                            await front.CloseAsync();
                            afterClose = await Count(probe);
                            return "end";
                        }
                    );
                    await TestAsync.Result(SessionRoot.RunAsync(session, "args", options), "結果");

                    Assert.AreEqual(
                        before + 2,
                        whileShown,
                        "Screen ごとに、ローダーの PrefabHandle を1つ持つ"
                    );
                    Assert.AreEqual(before, afterClose, "全部の Screen を閉じたら、元の数に戻る");
                }
                finally
                {
                    Addressables.Release(probe);
                }
            });

        [UnityTest]
        public IEnumerator Preloaded_addressable_is_shown_without_waiting() =>
            UniTask.ToCoroutine(async () =>
            {
                await Ready();
                var loader = new AddressablePrefabLoader();
                var screen = new ProbeScreen("S", new EventLog(), Key);
                var isShownAtOnce = false;
                var session = new ScriptSession(
                    async (s, _, _) =>
                    {
                        s.PreloadKey(Key);
                        // 先読みの終わりを知る方法は無い。後から頼んだ読み込みが終われば、先読みも終わっている
                        (await loader.LoadAsync(Key, CancellationToken.None)).Dispose();
                        await UniTask.DelayFrame(3);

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
    }
}
