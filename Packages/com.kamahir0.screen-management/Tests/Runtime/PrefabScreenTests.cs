#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace Lilja.ScreenManagement.Tests
{
    /// <summary>
    /// プレハブのキーを返す Screen と、プレハブのアセットの読み込みと解放のテスト。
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

            public TestView? View => PrefabInstance != null ? Require<TestView>() : null;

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
        /// 動いているルートの static な一覧から、読み込んだプレハブへ、たどれるか。
        /// 基盤の型のフィールドだけをたどる。async の処理の中だけが持つ物は、アンロードで消えることがあるので、数えない。
        /// </summary>
        private static bool IsHeldByRunningRoots(string prefabKey)
        {
            var prefab = TestPrefabs.Get(prefabKey);
            var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
            var waiting = new Stack<object?>();
            waiting.Push(SessionProcedures.RunningRoots);
            while (waiting.TryPop(out var current))
            {
                if (current == null || !seen.Add(current))
                {
                    continue;
                }

                if (ReferenceEquals(current, prefab))
                {
                    return true;
                }

                var items = current is IDictionary map ? map.Values : current as ICollection;
                if (items != null)
                {
                    foreach (var item in items)
                    {
                        waiting.Push(item);
                    }
                }

                for (var type = current.GetType(); type != null; type = type.BaseType)
                {
                    if (type.Assembly != typeof(SessionRoot).Assembly)
                    {
                        continue;
                    }

                    const BindingFlags Declared =
                        BindingFlags.Instance
                        | BindingFlags.Public
                        | BindingFlags.NonPublic
                        | BindingFlags.DeclaredOnly;
                    foreach (var field in type.GetFields(Declared))
                    {
                        waiting.Push(field.GetValue(current));
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// 画面を隠している間に、渡された処理を呼ぶ演出。
        /// </summary>
        private sealed class CheckingTransition : ITransition
        {
            private readonly Action _check;

            public CheckingTransition(Action check)
            {
                _check = check;
            }

            public UniTask OutAsync(CancellationToken cancellationToken)
            {
                _check();
                return UniTask.CompletedTask;
            }

            public UniTask InAsync(CancellationToken cancellationToken) => UniTask.CompletedTask;
        }

        /// <summary>
        /// Screen を出すと、先にアセットを読み込んでから生成する。1つの Screen の、読み込みと解放は、1回ずつで釣り合う。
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
                    "出ている間は、解放しない"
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
                        2,
                        context.Prefabs().LoadCountOf(key),
                        "Screen は、先読みとは別に、自分の分を読み込む"
                    );

                    await layer.CloseAsync();
                    Assert.AreEqual(
                        1,
                        context.Prefabs().UnloadCountOf(key),
                        "Screen を閉じると、Screen の分だけを解放する。先読みの分は残る"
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
                    "Session が閉じると、先読みの分を解放する"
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
                        "返された物を破棄すると、先読みの分を解放する"
                    );
                    preload.Dispose();
                    Assert.AreEqual(
                        1,
                        context.Prefabs().UnloadCountOf(key),
                        "何度破棄しても、解放は1回"
                    );
                });

                Assert.AreEqual(
                    1,
                    context.Prefabs().UnloadCountOf(key),
                    "Session が閉じても、重ねて解放しない"
                );
            });

        [UnityTest]
        public IEnumerator Same_prefab_key_is_loaded_separately_while_loading() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var gate = new UniTaskCompletionSource();
                var key = TestPrefabs.Gated(gate);
                var context = TestContext.Create();
                var screen = new ProbeScreen("S", log, key);

                await Run(context, async session =>
                {
                    // 先読みが終わらないうちに、同じキーの Screen を出す
                    session.PreloadKey(key);
                    var show = session.NewLayer().ShowAsync(screen, "a");
                    await UniTask.Yield();
                    Assert.AreEqual(
                        2,
                        context.Prefabs().LoadCountOf(key),
                        "先読みと Screen が、1回ずつ読み込みを頼む"
                    );
                    Assert.IsFalse(
                        log.Contains("S:Instantiated"),
                        "読み込みが終わるまで、生成に進まない"
                    );

                    gate.TrySetResult();
                    await show;
                    Assert.AreEqual(2, context.Prefabs().LoadCountOf(key));
                    Assert.IsNotNull(screen.Root);
                });

                Assert.AreEqual(
                    2,
                    context.Prefabs().UnloadCountOf(key),
                    "読み込んだ回数だけ、解放する"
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
        public IEnumerator Prefab_preloaded_again_while_loading_survives_the_first_release() =>
            UniTask.ToCoroutine(async () =>
            {
                var gate = new UniTaskCompletionSource();
                var key = TestPrefabs.Gated(gate);
                var context = TestContext.Create();

                await Run(context, async session =>
                {
                    // 読み込みの途中で、先読みを破棄する
                    var first = session.PreloadKey(key);
                    await UniTask.Yield();
                    first.Dispose();

                    // 読み込みが終わらないうちに、同じキーをもう一度先読みする
                    var second = session.PreloadKey(key);
                    await UniTask.Yield();
                    Assert.AreEqual(2, context.Prefabs().LoadCountOf(key));

                    gate.TrySetResult();
                    await UniTask.Yield();
                    await UniTask.Yield();
                    Assert.AreEqual(
                        1,
                        context.Prefabs().UnloadCountOf(key),
                        "破棄した分だけを解放する。2つ目の先読みの分は残る"
                    );

                    second.Dispose();
                    Assert.AreEqual(2, context.Prefabs().LoadCountOf(key));
                    Assert.AreEqual(
                        2,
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
                Exception? caught = null;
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
                // Addressables のローダーと同じく、キャンセルしたスレッドで、すぐに待つのをやめる
                context.Prefabs().ObservesToken = true;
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
                // 読み込みは、最後まで終わらせない
                await TestAsync.Settle(task, "終了");

                Assert.IsTrue(screen.IsDisposedProbe);
                Assert.AreEqual(
                    mainThreadId,
                    screen.DisposeThreadId,
                    "出す操作の片付けは、メインスレッドで行われる"
                );
                Assert.AreEqual(
                    0,
                    context.Prefabs().UnloadCountOf(screen.Key),
                    "ローダーが何も返していないので、解放する物は無い"
                );
            });

        [UnityTest]
        public IEnumerator Canceled_show_waits_for_loader_ignoring_the_token() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var mainThreadId = Environment.CurrentManagedThreadId;
                // このローダーは、キャンセルされても、最後まで読み込んで返す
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
                await Task.Run(() => cancellation.Cancel());
                await UniTask.DelayFrame(5);

                Assert.AreEqual(
                    1,
                    context.Sessions.Count,
                    "読み込みが終わるまで、Session は閉じ終わらない"
                );
                Assert.IsFalse(screen.IsDisposedProbe);

                gate.TrySetResult();
                var caught = await TestAsync.Settle(task, "終了");

                Assert.IsInstanceOf<OperationCanceledException>(caught);
                Assert.AreEqual(0, context.Sessions.Count);
                Assert.IsFalse(
                    log.Contains("S:Instantiated"),
                    "キャンセルの後に読み込めても、生成しない"
                );
                Assert.AreEqual(mainThreadId, screen.DisposeThreadId);
                Assert.AreEqual(
                    1,
                    context.Prefabs().UnloadCountOf(screen.Key),
                    "返された物は、すぐに解放する"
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
                Exception? caught = null;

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
                    "先に読んだアセットは、解放される"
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
                Exception? caught = null;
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
                    // 閉じた後でも、もう一度読み込める
                    await layer.ShowAsync(second, "b");
                    Assert.IsTrue(second.Root != null);
                });

                Assert.AreEqual(2, context.Prefabs().LoadCountOf(key), "Screen ごとに読み込む");
                Assert.AreEqual(0, context.Prefabs().UnloadCount);
                Assert.IsTrue(second.IsDisposedProbe);
            });

        /// <summary>
        /// どのキーにも、渡した物をそのまま返すローダー。
        /// </summary>
        private sealed class FixedPrefabLoader : IPrefabLoader
        {
            public FixedPrefabLoader(PrefabHandle? handle)
            {
                _handle = handle;
            }

            public UniTask<PrefabHandle> LoadAsync(
                string key,
                CancellationToken cancellationToken
            ) => UniTask.FromResult(_handle!);

            private readonly PrefabHandle? _handle;
        }

        [UnityTest]
        public IEnumerator Loader_returning_no_prefab_fails_the_show() =>
            UniTask.ToCoroutine(async () =>
            {
                const string key = "Tests/NoPrefab";
                var log = new EventLog();
                var releaseCount = 0;
                var withoutPrefab = new PrefabHandle(null!, () => releaseCount++);

                foreach (var handle in new[] { null, withoutPrefab })
                {
                    var context = new SessionContext(
                        new SessionOptions { PrefabLoader = new FixedPrefabLoader(handle) }
                    );
                    Exception? caught = null;
                    await Run(context, async session =>
                    {
                        caught = await TestAsync.Settle(
                            session.NewLayer().ShowAsync(new ProbeScreen("S", log, key), "a"),
                            "出す"
                        );
                    });

                    Assert.IsInstanceOf<FileNotFoundException>(caught);
                    StringAssert.Contains(key, caught?.Message, "どのキーの話かが分かる");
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
                var handle = new PrefabHandle(TestPrefabs.Get(key)!, () => releaseCount++);
                var context = new SessionContext(
                    new SessionOptions { PrefabLoader = new FixedPrefabLoader(handle) }
                );
                var first = new ProbeScreen("First", log, key);
                var second = new ProbeScreen("Second", log, key);
                var instantiated = false;
                second.OnInstantiated = () => instantiated = true;
                Exception? caught = null;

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
                StringAssert.Contains(key, caught?.Message, "どのキーの話かが分かる");
                Assert.IsFalse(instantiated, "解放したプレハブから、生成してはいけない");
                Assert.IsTrue(handle.Prefab == null, "破棄した後は、プレハブを持たない");
                Assert.AreEqual(1, releaseCount, "解放は、2回行わない");
            });

        [Test]
        public void Prefab_handle_releases_only_once()
        {
            var releaseCount = 0;
            var handle = new PrefabHandle(null!, () => releaseCount++);

            handle.Dispose();
            handle.Dispose();

            Assert.AreEqual(1, releaseCount);
        }

        [UnityTest]
        public IEnumerator Used_prefabs_are_reachable_from_running_roots() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var gate = new UniTaskCompletionSource();
                var key = TestPrefabs.Custom("Used");
                var slowKey = TestPrefabs.Gated(gate);
                var context = TestContext.Create();
                var heldWhileHiding = false;
                var heldWhileOpeningOther = false;

                await Run(context, async session =>
                {
                    var preload = session.PreloadKey(key);
                    await UniTask.DelayFrame(2);
                    Assert.IsTrue(IsHeldByRunningRoots(key), "先読みした後");
                    preload.Dispose();
                    Assert.IsFalse(IsHeldByRunningRoots(key), "先読みを破棄した後");

                    // 奥は読み込めて、手前の読み込みを待っている
                    var screen = new ProbeScreen("S", log, key)
                    {
                        OnInstantiated = () =>
                            heldWhileOpeningOther = IsHeldByRunningRoots(slowKey),
                    };
                    var layer = session.NewLayer();
                    var show = session.ShowWith(
                        new CheckingTransition(() => heldWhileHiding = IsHeldByRunningRoots(key)),
                        layer.With(screen, "a"),
                        session.NewLayer().With(new ProbeScreen("Slow", log, slowKey), "b")
                    );
                    await UniTask.DelayFrame(2);
                    Assert.IsTrue(IsHeldByRunningRoots(key), "ほかの Screen の読み込みを待つ間");
                    Assert.AreEqual(0, session.Screens.Count, "Screens には、まだ入らない");
                    Assert.IsNull(screen.Layer);

                    // 途中で断られた操作は、先の操作の分を消さない
                    Assert.IsInstanceOf<ScreenOperationException>(
                        await TestAsync.Settle(
                            session.NewLayer().ShowAsync(new ProbeScreen("Late", log), "c"),
                            "出す"
                        )
                    );
                    Assert.IsTrue(IsHeldByRunningRoots(key), "別の操作が断られた後");

                    gate.TrySetResult();
                    await show;
                    Assert.IsTrue(heldWhileHiding, "画面を隠す演出の間");
                    Assert.IsTrue(
                        heldWhileOpeningOther,
                        "奥の Screen を生成している間の、手前の分"
                    );
                    Assert.IsTrue(IsHeldByRunningRoots(key), "出ている間");

                    // 背後にいる間
                    var upper = new ProbeScreen("Upper", log);
                    var call = upper.CallAsync(session, "u", session.LifetimeToken);
                    await TestAsync.Until(() => log.Contains("Upper:Enter(Opened)"), "上の表示");
                    Assert.IsTrue(IsHeldByRunningRoots(key), "背後にいる間");
                    upper.Finish("x");
                    await call;

                    await layer.CloseAsync();
                    Assert.IsFalse(IsHeldByRunningRoots(key), "閉じた後");
                });
            });

        [UnityTest]
        public IEnumerator Opening_screens_are_let_go_however_the_show_ends() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                await Run(TestContext.Create(), async session =>
                {
                    Assert.IsNull(session.Core.OpeningScreens);
                    await session.NewLayer().ShowAsync(new ProbeScreen("Good", log), "a");
                    Assert.IsNull(session.Core.OpeningScreens, "出し終えた後");

                    var bad = new ProbeScreen("Bad", log)
                    {
                        InitializeException = new InvalidOperationException("bad"),
                    };
                    var exception = await TestAsync.Settle(
                        session.NewLayer().ShowAsync(bad, "a"),
                        "出す"
                    );
                    Assert.AreEqual("bad", exception?.Message);
                    Assert.IsNull(session.Core.OpeningScreens, "失敗した後");
                });

                // 読み込みの途中に、Session ごとキャンセルする
                var gate = new UniTaskCompletionSource();
                var slow = new ProbeScreen("Slow", log, TestPrefabs.Gated(gate));
                using var source = new CancellationTokenSource();
                ScriptSession? held = null;
                var canceled = new ScriptSession(
                    async (session, _, _) =>
                    {
                        held = session;
                        await session.NewLayer().ShowAsync(slow, "a");
                        return "end";
                    }
                ).CallAsync(TestContext.Create(), "args", source.Token);
                await UniTask.DelayFrame(2);
                Assert.IsNotNull(held!.Core.OpeningScreens, "出す途中");
                source.Cancel();
                gate.TrySetResult();
                Assert.IsInstanceOf<OperationCanceledException>(
                    await TestAsync.Settle(canceled, "キャンセル")
                );
                Assert.IsNull(held.Core.OpeningScreens, "キャンセルした後");
            });

        [UnityTest]
        public IEnumerator Running_roots_are_held_until_they_end() =>
            UniTask.ToCoroutine(async () =>
            {
                // 2つを同時に動かす。片方が終わっても、もう片方は残る
                var first = TestContext.Create();
                var second = TestContext.Create();
                var release = new UniTaskCompletionSource<string>();
                var secondTask = new ScriptSession((_, _, _) => release.Task).CallAsync(
                    second,
                    "a"
                );
                await Run(first, _ =>
                {
                    CollectionAssert.Contains(SessionProcedures.RunningRoots, first);
                    CollectionAssert.Contains(SessionProcedures.RunningRoots, second);
                    return UniTask.CompletedTask;
                });
                CollectionAssert.DoesNotContain(
                    SessionProcedures.RunningRoots,
                    first,
                    "結果を返した後"
                );
                CollectionAssert.Contains(SessionProcedures.RunningRoots, second);

                release.TrySetException(new InvalidOperationException("bad"));
                var exception = await TestAsync.Settle(secondTask, "失敗");
                Assert.AreEqual("bad", exception?.Message);
                CollectionAssert.DoesNotContain(
                    SessionProcedures.RunningRoots,
                    second,
                    "失敗した後"
                );

                var third = TestContext.Create();
                using var source = new CancellationTokenSource();
                var thirdTask = new ScriptSession(
                    (_, _, _) => new UniTaskCompletionSource<string>().Task
                ).CallAsync(third, "a", source.Token);
                await UniTask.DelayFrame(2);
                CollectionAssert.Contains(SessionProcedures.RunningRoots, third);
                source.Cancel();
                Assert.IsInstanceOf<OperationCanceledException>(
                    await TestAsync.Settle(thirdTask, "キャンセル")
                );
                CollectionAssert.DoesNotContain(
                    SessionProcedures.RunningRoots,
                    third,
                    "キャンセルした後"
                );

                // 始める前に断られた場合
                var fourth = TestContext.Create();
                exception = await TestAsync.Settle(
                    new ScriptSession((_, _, _) => UniTask.FromResult("x")).CallAsync(
                        fourth,
                        "a",
                        source.Token
                    ),
                    "キャンセル済み"
                );
                Assert.IsInstanceOf<OperationCanceledException>(exception);
                CollectionAssert.DoesNotContain(
                    SessionProcedures.RunningRoots,
                    fourth,
                    "始める前に断られた後"
                );
            });

        [Test]
        public void Running_roots_are_cleared_between_plays()
        {
            // 実際に空へ戻すのは Unity なので、ここでは、頼む印が付いていることだけを見る
            var field = typeof(SessionProcedures).GetField(
                "_runningRoots",
                BindingFlags.Static | BindingFlags.NonPublic
            );
            Assert.IsNotNull(field?.GetCustomAttribute<AutoStaticsCleanupAttribute>());
        }
    }
}
