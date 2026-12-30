using System;
using System.Collections;
using System.Threading;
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

        /// <summary> 奥の Layer のビューに置くスコープ。Session の中で共有したい物を登録する </summary>
        private sealed class BackScope : LifetimeScope
        {
            protected override void Configure(IContainerBuilder builder)
            {
                builder.Register<SharedService>(Lifetime.Singleton);
            }
        }

        /// <summary> 手前の Layer のビューに置くスコープ。標準の使い方のまま、読み込まれた時点で自動で組み立てられる </summary>
        private sealed class FrontScope : LifetimeScope
        {
            protected override void Configure(IContainerBuilder builder)
            {
                builder.Register<Consumer>(Lifetime.Singleton);
            }
        }

        /// <summary>
        /// プレハブの代わりのビュー。非アクティブなひな形を複製し、アクティブにした時点でスコープが組み立てられる。
        /// </summary>
        private sealed class ScopeViewHandle<TScope> : IViewHandle
            where TScope : LifetimeScope
        {
            public GameObject[] RootObjects => _rootObjects;

            public bool IsLoaded => _root != null;

            public bool IsUnloadedTemporarily { get; set; }

            public bool UnloadsAncestors => false;

            public void Initialize(Type ownerType) { }

            public UniTask PreloadAsync(IViewLoadContext context, CancellationToken cancellationToken)
            {
                return UniTask.CompletedTask;
            }

            public UniTask LoadAsync(IViewLoadContext context, CancellationToken cancellationToken)
            {
                var template = new GameObject(typeof(TScope).Name + "Template");
                template.SetActive(false);
                template.AddComponent<TScope>();
                try
                {
                    _root = UnityEngine.Object.Instantiate(template);
                    _root.name = typeof(TScope).Name;
                    _root.SetActive(true);
                }
                finally
                {
                    UnityEngine.Object.Destroy(template);
                }
                _rootObjects = new[] { _root };
                return UniTask.CompletedTask;
            }

            public UniTask UnloadAsync(CancellationToken cancellationToken)
            {
                if (_root != null)
                {
                    UnityEngine.Object.Destroy(_root);
                    _root = null;
                }
                _rootObjects = Array.Empty<GameObject>();
                return UniTask.CompletedTask;
            }

            private GameObject _root;
            private GameObject[] _rootObjects = Array.Empty<GameObject>();
        }

        private sealed class BackScreen : Screen<ValueTuple, ValueTuple>
        {
            public BackScope Scope => _scope;

            protected override IViewHandle ViewHandle { get; } = new ScopeViewHandle<BackScope>();

            [View]
            private BackScope _scope;
        }

        private sealed class FrontScreen : Screen<ValueTuple, ValueTuple>
        {
            public FrontScreen(BackScreen back)
            {
                _back = back;
            }

            public FrontScope Scope => _scope;

            protected override IViewHandle ViewHandle { get; } = new ScopeViewHandle<FrontScope>();

            // 読み込みの間だけ、次に組み立てるスコープの親を指定する。
            // ビューが作り直されるたびに呼ばれるので、そのたびに、奥の Screen の今のスコープを取り直す
            protected override IDisposable OnViewLoading()
            {
                return LifetimeScope.EnqueueParent(_back.Scope);
            }

            [View]
            private FrontScope _scope;

            private readonly BackScreen _back;
        }

        [UnityTest]
        public IEnumerator Scope_in_front_layer_becomes_child_of_scope_in_back_layer() =>
            UniTask.ToCoroutine(async () =>
            {
                var log = new EventLog();
                var context = SessionContext.Create();
                var back = new BackScreen();
                var front = new FrontScreen(back);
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
                Assert.AreSame(back.Scope, front.Scope.Parent, "手前のスコープの親が、奥のスコープになる");
                var firstService = back.Scope.Container.Resolve<SharedService>();
                Assert.AreSame(
                    firstService,
                    front.Scope.Container.Resolve<Consumer>().Service,
                    "手前が、奥に登録した物を解決できる"
                );

                // 上に「下を降ろす」Session を呼んで、戻る
                var upper = new ProbeScreen("U", log) { AloneMode = BelowMode.Unload };
                var upperTask = upper.CallAsync(session, "u");
                await TestAsync.Until(() => log.Contains("U:Enter(Opened)"), "上の表示");
                Assert.IsTrue(back.Scope == null && front.Scope == null, "下のビューは降ろされている");
                upper.Finish("x");
                await TestAsync.Result(upperTask, "上の結果");

                // 奥から作り直されるので、作り直した手前は、新しい奥から解決できる
                Assert.AreSame(back.Scope, front.Scope.Parent, "作り直した後も、親子になる");
                var secondService = back.Scope.Container.Resolve<SharedService>();
                Assert.AreNotSame(firstService, secondService, "奥は作り直されている");
                Assert.AreSame(
                    secondService,
                    front.Scope.Container.Resolve<Consumer>().Service,
                    "作り直した手前が、新しい奥から解決できる"
                );

                release.TrySetResult("end");
                await TestAsync.Result(task, "結果");
            });
    }
}
