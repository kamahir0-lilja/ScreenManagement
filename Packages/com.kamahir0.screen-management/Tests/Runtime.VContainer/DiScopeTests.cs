#nullable enable
using System;
using System.Collections;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VContainer;
using VContainer.Unity;

namespace Lilja.ScreenManagement.Tests
{
    /// <summary>
    /// 本物の DI ライブラリ（VContainer）で、Session の中のスコープを親子にできることのテスト。
    /// VContainer が入っているプロジェクトでだけ動く。
    /// </summary>
    public sealed class DiScopeTests : ScreenManagementTestBase
    {
        private sealed class SharedService { }

        private sealed class Consumer
        {
            public Consumer(SharedService service)
            {
                Service = service;
            }

            public SharedService Service { get; }
        }

        /// <summary> 奥の Layer のインスタンスに置くスコープ。Session の中で共有したい物を登録する </summary>
        private sealed class BackScope : LifetimeScope
        {
            protected override void Configure(IContainerBuilder builder)
            {
                builder.Register<SharedService>(Lifetime.Singleton);
            }
        }

        /// <summary> 手前の Layer のインスタンスに置くスコープ。autoRun を切り、フックの中で組み立てる </summary>
        private sealed class FrontScope : LifetimeScope
        {
            protected override void Configure(IContainerBuilder builder)
            {
                builder.Register<Consumer>(Lifetime.Singleton);
            }
        }

        /// <summary>
        /// スコープを持つ雛形のキーを作る。雛形は非アクティブな親の下に置かれるので、スコープが組み立てられるのは、生成したとき。
        /// </summary>
        private static string ScopePrefab<TScope>(bool autoRun = true)
            where TScope : LifetimeScope
        {
            return TestPrefabs.Custom(typeof(TScope).Name, root =>
                root.AddComponent<TScope>().autoRun = autoRun
            );
        }

        private sealed class BackScreen : Screen<ValueTuple>
        {
            public BackScope? Scope => PrefabInstance != null ? Require<BackScope>() : null;

            protected override string GetPrefabKey(ValueTuple args) => _key;

            private readonly string _key = ScopePrefab<BackScope>();
        }

        private sealed class FrontScreen : Screen<ValueTuple>
        {
            public FrontScreen(Func<LifetimeScope> parent)
            {
                _parent = parent;
            }

            public FrontScope? Scope => PrefabInstance != null ? Require<FrontScope>() : null;

            protected override string GetPrefabKey(ValueTuple args) => _key;

            // 再生成のたびに呼ばれるので、そのたびに、親の今のスコープを取り直す
            protected override void OnPrefabInstantiated()
            {
                var scope = Require<FrontScope>();
                scope.parentReference.Object = _parent();
                scope.Build();
            }

            private readonly Func<LifetimeScope> _parent;
            private readonly string _key = ScopePrefab<FrontScope>(autoRun: false);
        }

        [UnityTest]
        public IEnumerator Scope_in_front_layer_becomes_child_of_scope_in_back_layer() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                var back = new BackScreen();
                var front = new FrontScreen(() => back.Scope!);
                var release = new UniTaskCompletionSource<string>();
                var session = new ScriptSession(
                    async (s, _, cancellationToken) =>
                    {
                        var backLayer = s.NewLayer();
                        var frontLayer = s.NewLayer();
                        await s.ShowAll(backLayer.With(back), frontLayer.With(front));
                        return await release.Task.AttachExternalCancellation(cancellationToken);
                    }
                );
                var task = session.CallAsync(context, "a");
                await TestAsync.Until(() => front.Scope != null, "手前の表示");

                // 奥から読み込まれるので、手前のスコープは、奥のスコープの子になれる
                Assert.AreSame(
                    back.Scope,
                    front.Scope!.Parent,
                    "手前のスコープの親が、奥のスコープになる"
                );
                var firstService = back.Scope!.Container.Resolve<SharedService>();
                Assert.AreSame(
                    firstService,
                    front.Scope.Container.Resolve<Consumer>().Service,
                    "手前が、奥に登録した物を解決できる"
                );

                // 上に「背後をアンロードする」Session を呼んで、戻る
                var upper = new ProbeScreen("U", log) { BelowMode = BelowMode.Unload };
                var upperTask = upper.CallAsync(session, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");
                Assert.IsTrue(
                    back.Scope == null && front.Scope == null,
                    "背後のインスタンスはアンロードされている"
                );
                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");

                // 奥から再生成されるので、再生成した手前は、新しい奥から解決できる
                Assert.AreSame(back.Scope, front.Scope!.Parent, "再生成した後も、親子になる");
                var secondService = back.Scope!.Container.Resolve<SharedService>();
                Assert.AreNotSame(firstService, secondService, "奥は再生成されている");
                Assert.AreSame(
                    secondService,
                    front.Scope.Container.Resolve<Consumer>().Service,
                    "再生成した手前が、新しい奥から解決できる"
                );

                release.TrySetResult("end");
                await TestAsync.Result(task, "結果");
            });

        [UnityTest]
        public IEnumerator Scope_in_screen_prefab_becomes_child_of_scope_in_session_scene() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = TestContext.Create();
                // Session のシーンに、共有するスコープを置く
                context
                    .Scenes()
                    .Register("Shared", scene =>
                        TestSceneLoader.AddRoot(scene, "SharedScope", typeof(BackScope))
                    );
                ScriptSession? session = null;
                var front = new FrontScreen(() => session!.Part<BackScope>());
                var release = new UniTaskCompletionSource<string>();
                session = new ScriptSession(
                    async (s, _, cancellationToken) =>
                    {
                        await s.ShowAll(s.NewLayer().With(front));
                        return await release.Task.AttachExternalCancellation(cancellationToken);
                    },
                    scene: "Shared"
                );
                var task = session.CallAsync(context, "a");
                await TestAsync.Until(() => front.Scope != null, "Screen の表示");

                // シーンが先に用意されるので、Screen のスコープは、シーンのスコープの子になれる
                var firstParent = session.Part<BackScope>();
                Assert.AreSame(
                    firstParent,
                    front.Scope!.Parent,
                    "Screen のスコープの親が、Session のシーンのスコープになる"
                );
                var firstService = firstParent.Container.Resolve<SharedService>();
                Assert.AreSame(firstService, front.Scope.Container.Resolve<Consumer>().Service);

                // 上に「背後をアンロードする」Session を呼んで、戻る
                var upper = new ProbeScreen("U", log) { BelowMode = BelowMode.Unload };
                var upperTask = upper.CallAsync(session, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");
                Assert.IsTrue(front.Scope == null, "背後はアンロードされている");
                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");

                // シーンが先に再生成されるので、再生成した Screen は、新しいシーンのスコープから解決できる
                var secondParent = session.Part<BackScope>();
                Assert.AreNotSame(firstParent, secondParent, "シーンのスコープは再生成されている");
                Assert.AreSame(secondParent, front.Scope!.Parent, "再生成した後も、親子になる");
                Assert.AreSame(
                    secondParent.Container.Resolve<SharedService>(),
                    front.Scope.Container.Resolve<Consumer>().Service,
                    "再生成した Screen が、新しいシーンのスコープから解決できる"
                );

                release.TrySetResult("end");
                await TestAsync.Result(task, "結果");
            });
    }
}
