using System;
using System.Collections;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Lilja.ScreenManagement.Tests
{
    /// <summary>
    /// プレハブのキーを返す Screen と、アセットへの参照の数え方のテスト。
    /// </summary>
    public sealed class PrefabScreenTests : ScreenManagementTestBase
    {
        /// <summary>
        /// プレハブのキーを、定数で宣言した Screen。
        /// </summary>
        private sealed class KeyedScreen : Screen<string, string>
        {
            public const string Key = "Tests/KeyedScreen";

            protected override string GetPrefabKey(string args) => Key;

            public bool Entered { get; private set; }

            public TestView View => PrefabInstance != null ? Require<TestView>() : null;

            public void Finish(string result)
            {
                Complete(result);
            }

            protected override UniTask EnterAsync(
                ScreenEnterContext context,
                CancellationToken cancellationToken
            )
            {
                Entered = true;
                return UniTask.CompletedTask;
            }
        }

        /// <summary>
        /// Screen を出すと、先にアセットへの参照を取ってから生成する。それでも、アセットの読み込みと解放は、1回ずつで釣り合う。
        /// </summary>
        [UnityTest]
        public IEnumerator Prefab_asset_is_loaded_and_released_once_per_screen() =>
            UniTask.ToCoroutine(async () =>
            {
                TestPrefabs.Register(KeyedScreen.Key);
                var context = TestContext.Create();
                var screen = new KeyedScreen();

                var task = screen.CallAsync(context, "x");
                await TestAsync.Until(() => screen.Entered, "入場");
                Assert.IsTrue(screen.View != null, "返したキーのプレハブから、生成されている");
                Assert.AreEqual(1, context.Prefabs().LoadCountOf(KeyedScreen.Key));
                Assert.AreEqual(
                    0,
                    context.Prefabs().UnloadCountOf(KeyedScreen.Key),
                    "出ている間は、参照を持ったまま"
                );

                screen.Finish("result");
                await TestAsync.Result(task, "結果");

                Assert.AreEqual(
                    1,
                    context.Prefabs().LoadCountOf(KeyedScreen.Key),
                    "同じ Screen が、アセットを2回読み込んだ"
                );
                Assert.AreEqual(
                    1,
                    context.Prefabs().UnloadCountOf(KeyedScreen.Key),
                    "読み込みと解放の回数が合わない"
                );
            });

        /// <summary>
        /// 自分が使うプレハブのキーを、static に並べた Session。
        /// </summary>
        private sealed class DeclaringSession : Session<string>
        {
            public const string ExtraKey = "Tests/Extra";

            // 同じキーが重なっていても、読むのは1回
            public static readonly string[] PreloadKeys =
            {
                KeyedScreen.Key,
                ExtraKey,
                KeyedScreen.Key,
            };

            protected override UniTask RunAsync(string args, CancellationToken cancellationToken)
            {
                return UniTask.CompletedTask;
            }
        }

        /// <summary>
        /// 中身を渡した関数で動かす Session を開き、終わるのを待つ。
        /// </summary>
        private static UniTask Run(SessionContext context, Func<ScriptSession, UniTask> body)
        {
            var session = new ScriptSession(
                async (s, _, _) =>
                {
                    await body(s);
                    return "end";
                }
            );
            return TestAsync.Result(session.CallAsync(context, "args"), "結果").AsUniTask();
        }

        [UnityTest]
        public IEnumerator Preload_loads_asset_without_instantiating() =>
            UniTask.ToCoroutine(async () =>
            {
                var key = KeyedScreen.Key;
                TestPrefabs.Register(key);
                var context = TestContext.Create();
                var screen = new KeyedScreen();

                await Run(context, async session =>
                {
                    session.PreloadKey(KeyedScreen.Key);
                    await UniTask.Yield();
                    Assert.AreEqual(
                        1,
                        context.Prefabs().LoadCountOf(key),
                        "キーのアセットを読み込む"
                    );
                    Assert.AreEqual(0, session.Scene.rootCount, "先読みでは、生成しない");

                    var layer = session.NewLayer();
                    await layer.ShowAsync(screen, "a");
                    Assert.AreEqual(
                        1,
                        context.Prefabs().LoadCountOf(key),
                        "先読みしてあれば、出すときに読み込み直さない"
                    );

                    await layer.CloseAsync();
                    Assert.AreEqual(
                        0,
                        context.Prefabs().UnloadCountOf(key),
                        "Screen を閉じても、先読みの参照が残っている間は、解放しない"
                    );
                });
            });

        [UnityTest]
        public IEnumerator Preloaded_prefab_is_released_when_session_closes() =>
            UniTask.ToCoroutine(async () =>
            {
                var key = TestPrefabs.Custom("Preloaded");
                var context = TestContext.Create();

                await Run(context, async session =>
                {
                    session.PreloadKey(key);
                    await UniTask.Yield();
                    Assert.AreEqual(1, context.Prefabs().LoadCountOf(key));
                    Assert.AreEqual(0, context.Prefabs().UnloadCountOf(key));
                });

                Assert.AreEqual(
                    1,
                    context.Prefabs().UnloadCountOf(key),
                    "Session が閉じると、先読みの参照は手放される"
                );
            });

        [UnityTest]
        public IEnumerator Disposing_preload_releases_the_asset() =>
            UniTask.ToCoroutine(async () =>
            {
                var key = TestPrefabs.Custom("Preloaded");
                var context = TestContext.Create();

                await Run(context, async session =>
                {
                    var preload = session.PreloadKey(key);
                    await UniTask.Yield();

                    preload.Dispose();
                    Assert.AreEqual(
                        1,
                        context.Prefabs().UnloadCountOf(key),
                        "返された物を破棄すると、参照を手放す"
                    );
                    preload.Dispose();
                    Assert.AreEqual(
                        1,
                        context.Prefabs().UnloadCountOf(key),
                        "何度破棄しても、手放すのは1回"
                    );
                });

                Assert.AreEqual(
                    1,
                    context.Prefabs().UnloadCountOf(key),
                    "Session が閉じても、重ねて手放さない"
                );
            });

        [UnityTest]
        public IEnumerator Same_prefab_key_is_loaded_once_while_loading() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var gate = new UniTaskCompletionSource();
                var key = TestPrefabs.Gated(gate);
                var context = TestContext.Create();
                var screen = new ProbeScreen("S", log, key);

                await Run(context, async session =>
                {
                    // 読み込みが終わらないうちに、先読みと、出す操作が、同じキーを参照する
                    session.PreloadKey(key);
                    var show = session.NewLayer().ShowAsync(screen, "a");
                    await UniTask.Yield();
                    Assert.AreEqual(
                        1,
                        context.Prefabs().LoadCountOf(key),
                        "同じキーの同時の読み込みは、1回にまとめる"
                    );
                    Assert.IsFalse(
                        log.Contains("S:Instantiated"),
                        "読み込みが終わるまで、生成に進まない"
                    );

                    gate.TrySetResult();
                    await show;
                    Assert.AreEqual(1, context.Prefabs().LoadCountOf(key));
                    Assert.IsNotNull(screen.Root);
                });

                Assert.AreEqual(
                    1,
                    context.Prefabs().UnloadCountOf(key),
                    "参照が全部手放されたら、1回だけ解放する"
                );
            });

        [UnityTest]
        public IEnumerator Prefab_released_while_loading_is_unloaded_after_load() =>
            UniTask.ToCoroutine(async () =>
            {
                var gate = new UniTaskCompletionSource();
                var key = TestPrefabs.Gated(gate);
                var context = TestContext.Create();

                await Run(context, async session =>
                {
                    var preload = session.PreloadKey(key);
                    await UniTask.Yield();
                    preload.Dispose();
                    Assert.AreEqual(1, context.Prefabs().LoadCountOf(key));
                    Assert.AreEqual(
                        0,
                        context.Prefabs().UnloadCountOf(key),
                        "読み込みの途中で手放しても、ローダーには、まだ解放を頼まない"
                    );

                    gate.TrySetResult();
                    await UniTask.Yield();
                    await UniTask.Yield();
                    Assert.AreEqual(
                        1,
                        context.Prefabs().UnloadCountOf(key),
                        "読み込みが終わってから、解放を頼む"
                    );
                });

                Assert.AreEqual(1, context.Prefabs().UnloadCountOf(key));
            });

        [UnityTest]
        public IEnumerator Prefab_reacquired_while_loading_joins_the_same_load() =>
            UniTask.ToCoroutine(async () =>
            {
                var gate = new UniTaskCompletionSource();
                var key = TestPrefabs.Gated(gate);
                var context = TestContext.Create();

                await Run(context, async session =>
                {
                    // 読み込みの途中で、参照が全部手放される
                    var first = session.PreloadKey(key);
                    await UniTask.Yield();
                    first.Dispose();

                    // 読み込みが終わらないうちに、同じキーをもう一度参照する
                    var second = session.PreloadKey(key);
                    await UniTask.Yield();
                    Assert.AreEqual(
                        1,
                        context.Prefabs().LoadCountOf(key),
                        "続いている読み込みを使う。もう一度は読み込まない"
                    );

                    gate.TrySetResult();
                    await UniTask.Yield();
                    await UniTask.Yield();
                    Assert.AreEqual(
                        0,
                        context.Prefabs().UnloadCountOf(key),
                        "参照が残っているので、解放しない"
                    );

                    second.Dispose();
                    Assert.AreEqual(1, context.Prefabs().LoadCountOf(key));
                    Assert.AreEqual(
                        1,
                        context.Prefabs().UnloadCountOf(key),
                        "1回の読み込みにつき、解放は1回"
                    );
                });
            });

        [UnityTest]
        public IEnumerator Preload_failure_is_logged_and_show_reports_the_error() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var key = TestPrefabs.Failing(new InvalidOperationException("preload failed"));
                var context = TestContext.Create();
                var screen = new ProbeScreen("S", log, key);
                Exception caught = null;
                // 先読みの失敗は、ログに1回だけ出る（Unity は、包んだ例外の内側の文面で照合する）
                LogAssert.Expect(LogType.Exception, new Regex("preload failed"));

                await Run(context, async session =>
                {
                    // 先読みの失敗は、例外にならない（ログに出るだけ）
                    session.PreloadKey(key);
                    await UniTask.Yield();
                    await UniTask.Yield();

                    // 出すときに、もう一度読み込み、そこで原因が届く
                    caught = await TestAsync.Settle(
                        session.NewLayer().ShowAsync(screen, "a"),
                        "出す"
                    );
                });

                Assert.AreEqual(
                    "preload failed",
                    caught?.Message,
                    "出すときに、読み込みの失敗の原因が届く"
                );
                Assert.AreEqual(
                    2,
                    context.Prefabs().LoadCountOf(key),
                    "出すときに、もう一度読み込みを試す"
                );
            });

        [UnityTest]
        public IEnumerator Preload_failure_of_repeated_key_is_logged_once() =>
            UniTask.ToCoroutine(async () =>
            {
                var key = TestPrefabs.Failing(
                    new InvalidOperationException("repeated preload failed")
                );
                var context = TestContext.Create();
                // 同じキーを重ねて渡しても、失敗のログは1回だけ。2回出ると、期待していないログとして、テストが落ちる
                LogAssert.Expect(LogType.Exception, new Regex("repeated preload failed"));

                await Run(context, async session =>
                {
                    session.PreloadKey(key, key);
                    await UniTask.Yield();
                    await UniTask.Yield();
                    Assert.AreEqual(
                        1,
                        context.Prefabs().LoadCountOf(key),
                        "同じキーが重なっていても、読み込みを試すのは1回"
                    );
                });
            });

        [UnityTest]
        public IEnumerator Preload_of_several_keys_loads_each_once() =>
            UniTask.ToCoroutine(async () =>
            {
                TestPrefabs.Register(KeyedScreen.Key);
                TestPrefabs.Register(DeclaringSession.ExtraKey);
                var context = TestContext.Create();

                await Run(context, async session =>
                {
                    var preload = session.PreloadKey(DeclaringSession.PreloadKeys);
                    await UniTask.Yield();
                    Assert.AreEqual(
                        1,
                        context.Prefabs().LoadCountOf(KeyedScreen.Key),
                        "呼ばれる側が並べた、Screen のプレハブ。重なっていても1回"
                    );
                    Assert.AreEqual(
                        1,
                        context.Prefabs().LoadCountOf(DeclaringSession.ExtraKey),
                        "呼ばれる側が並べたキー"
                    );

                    preload.Dispose();
                    Assert.AreEqual(1, context.Prefabs().UnloadCountOf(KeyedScreen.Key));
                    Assert.AreEqual(1, context.Prefabs().UnloadCountOf(DeclaringSession.ExtraKey));
                });
            });

        [UnityTest]
        public IEnumerator Show_canceled_from_another_thread_cleans_up_on_main_thread() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var mainThreadId = Environment.CurrentManagedThreadId;
                var context = TestContext.Create();
                var gate = new UniTaskCompletionSource();
                var screen = new ProbeScreen("S", log, TestPrefabs.Gated(gate));
                using var cancellation = new CancellationTokenSource();
                var session = new ScriptSession(
                    async (s, _, _) =>
                    {
                        await s.NewLayer().ShowAsync(screen, "a");
                        return "end";
                    }
                );
                var task = session.CallAsync(context, "args", cancellation.Token);
                await UniTask.Yield();
                Assert.AreEqual(
                    1,
                    context.Prefabs().LoadCountOf(screen.Key),
                    "アセットの読み込みを待っている"
                );

                // 別のスレッドで、キャンセルする
                await Task.Run(() => cancellation.Cancel());
                await TestAsync.Settle(task, "終了");
                gate.TrySetResult();

                Assert.IsTrue(screen.IsDisposedProbe);
                Assert.AreEqual(
                    mainThreadId,
                    screen.DisposeThreadId,
                    "出す操作の片付けは、メインスレッドで行われる"
                );
            });

        [UnityTest]
        public IEnumerator Failed_cover_releases_acquired_assets() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var key = TestPrefabs.Custom("Covered");
                var context = TestContext.Create();
                var screen = new ProbeScreen("S", log, key);
                Exception caught = null;

                await Run(context, async session =>
                {
                    // 画面を隠す演出が、例外を投げる
                    var transition = new ThrowingTransition(
                        new InvalidOperationException("cover failed")
                    );
                    caught = await TestAsync.Settle(
                        session.ShowWith(transition, session.NewLayer().With(screen, "a")),
                        "出す"
                    );
                });

                Assert.AreEqual("cover failed", caught?.Message);
                Assert.IsTrue(screen.IsDisposedProbe, "出そうとした Screen は、破棄される");
                Assert.AreEqual(1, context.Prefabs().LoadCountOf(key));
                Assert.AreEqual(
                    1,
                    context.Prefabs().UnloadCountOf(key),
                    "先に読んだアセットへの参照は、手放される"
                );
            });

        [UnityTest]
        public IEnumerator Failed_cover_closes_the_screen_being_replaced() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var a = new ProbeScreen("A", log);
                var b = new ProbeScreen("B", log);
                Exception caught = null;
                var hadCurrent = true;
                var disposedAtFailure = false;

                await Run(context, async session =>
                {
                    var layer = session.NewLayer();
                    await layer.ShowAsync(a, "a");
                    // A に退場を届けた後で、画面を隠す演出が例外を投げる
                    var transition = new ThrowingTransition(
                        new InvalidOperationException("cover failed")
                    );
                    caught = await TestAsync.Settle(
                        session.ShowWith(transition, layer.With(b, "b")),
                        "出す"
                    );
                    hadCurrent = layer.Current != null;
                    disposedAtFailure = a.IsDisposedProbe;
                });

                Assert.AreEqual("cover failed", caught?.Message);
                log.AssertOrder("A:Exit(Closed)", "A:InstanceDestroy", "A:Dispose");
                Assert.IsFalse(hadCurrent, "退場を届けた Screen は、Layer に残さない");
                Assert.IsTrue(disposedAtFailure, "失敗した時点で、破棄まで済んでいる");
                Assert.IsTrue(b.IsDisposedProbe);
            });

        [UnityTest]
        public IEnumerator Loader_without_release_works() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                // 解放する処理を渡さないローダー（Resources のローダーと同じ形）
                context.Prefabs().NeedsRelease = false;
                var key = TestPrefabs.Custom("NoRelease");
                var first = new ProbeScreen("First", log, key);
                var second = new ProbeScreen("Second", log, key);

                await Run(context, async session =>
                {
                    var layer = session.NewLayer();
                    await layer.ShowAsync(first, "a");
                    await layer.CloseAsync();
                    // 手放した後でも、もう一度読み込める
                    await layer.ShowAsync(second, "b");
                    Assert.IsTrue(second.Root != null);
                });

                Assert.AreEqual(
                    2,
                    context.Prefabs().LoadCountOf(key),
                    "最後の1つが手放したら、次は読み込み直す"
                );
                Assert.AreEqual(0, context.Prefabs().UnloadCount);
                Assert.IsTrue(second.IsDisposedProbe);
            });

        /// <summary>
        /// どのキーにも、渡した物をそのまま返すローダー。
        /// </summary>
        private sealed class FixedPrefabLoader : IPrefabLoader
        {
            public FixedPrefabLoader(PrefabHandle handle)
            {
                _handle = handle;
            }

            public UniTask<PrefabHandle> LoadAsync(
                string key,
                CancellationToken cancellationToken
            ) => UniTask.FromResult(_handle);

            private readonly PrefabHandle _handle;
        }

        [UnityTest]
        public IEnumerator Loader_returning_no_prefab_fails_the_show() =>
            UniTask.ToCoroutine(async () =>
            {
                const string key = "Tests/NoPrefab";
                var log = new EventLog();
                var releaseCount = 0;
                var withoutPrefab = new PrefabHandle(null, () => releaseCount++);

                foreach (var handle in new[] { null, withoutPrefab })
                {
                    var context = new SessionContext(
                        new SessionOptions { PrefabLoader = new FixedPrefabLoader(handle) }
                    );
                    Exception caught = null;
                    await Run(context, async session =>
                    {
                        caught = await TestAsync.Settle(
                            session.NewLayer().ShowAsync(new ProbeScreen("S", log, key), "a"),
                            "出す"
                        );
                    });

                    Assert.IsInstanceOf<FileNotFoundException>(caught);
                    StringAssert.Contains(key, caught.Message, "どのキーの話かが分かる");
                    Assert.AreEqual(0, context.PrefabCache.ReferencedKeyCount);
                }

                Assert.AreEqual(1, releaseCount, "プレハブが無くても、返された物は破棄する");
            });

        [UnityTest]
        public IEnumerator Loader_reusing_a_disposed_handle_fails_the_show() =>
            UniTask.ToCoroutine(async () =>
            {
                var key = TestPrefabs.Custom("Reused");
                var log = new EventLog();
                var releaseCount = 0;
                var handle = new PrefabHandle(TestPrefabs.Get(key), () => releaseCount++);
                var context = new SessionContext(
                    new SessionOptions { PrefabLoader = new FixedPrefabLoader(handle) }
                );
                var first = new ProbeScreen("First", log, key);
                var second = new ProbeScreen("Second", log, key);
                var instantiated = false;
                second.OnInstantiated = () => instantiated = true;
                Exception caught = null;

                await Run(context, async session =>
                {
                    var layer = session.NewLayer();
                    await layer.ShowAsync(first, "a");
                    Assert.IsTrue(first.Root != null, "1回目は、渡したプレハブから生成されている");
                    Assert.AreEqual(0, releaseCount, "出ている間は、解放しない");

                    await layer.CloseAsync();
                    Assert.AreEqual(1, releaseCount, "閉じたら、解放する");

                    // ローダーは、破棄済みの同じ PrefabHandle をもう一度返す
                    caught = await TestAsync.Settle(layer.ShowAsync(second, "b"), "出す");
                });

                Assert.IsInstanceOf<FileNotFoundException>(caught);
                StringAssert.Contains(key, caught.Message, "どのキーの話かが分かる");
                Assert.IsFalse(instantiated, "解放したプレハブから、生成してはいけない");
                Assert.IsTrue(handle.Prefab == null, "破棄した後は、プレハブを持たない");
                Assert.AreEqual(1, releaseCount, "解放は、2回行わない");
                Assert.AreEqual(0, context.PrefabCache.ReferencedKeyCount);
            });

        [Test]
        public void Prefab_handle_releases_only_once()
        {
            var releaseCount = 0;
            var handle = new PrefabHandle(null, () => releaseCount++);

            handle.Dispose();
            handle.Dispose();

            Assert.AreEqual(1, releaseCount);
        }
    }
}
