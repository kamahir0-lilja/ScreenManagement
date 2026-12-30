using System;
using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Lilja.ScreenManagement.Tests
{
    /// <summary>
    /// 同梱のビューハンドル（Prefab）を通した動作のテスト。
    /// </summary>
    public sealed class ViewHandleTests : ScreenManagementTestBase
    {
        /// <summary>
        /// 先読みしてから開いた画面でも、プレハブのロードと解放の回数が1回ずつで釣り合う。
        /// </summary>
        [UnityTest]
        public IEnumerator PrefabViewHandle_loads_and_unloads_prefab_once_per_screen() =>
            UniTask.ToCoroutine(async () =>
            {
                var template = new GameObject("PrefabTemplate");
                template.AddComponent<TestView>();
                try
                {
                    var provider = new CountingPrefabProvider(template);
                    var context = GameScreenContext.CreateRoot(ITransition.None, provider);
                    var screen = new PrefabScreen();

                    await TestAsync.Done(screen.PreloadViewAsync(context), "先読み");
                    Assert.AreEqual(1, provider.LoadCount);

                    var task = screen.CallAsync(context, "x");
                    await TestAsync.Until(() => screen.Entered, "入場");
                    Assert.IsTrue(screen.View != null, "プレハブのビューが注入されていない");

                    screen.Finish("result");
                    await TestAsync.Result(task, "結果");

                    Assert.AreEqual(1, provider.LoadCount, "同じ画面がプレハブを2回ロードした");
                    Assert.AreEqual(
                        provider.LoadCount,
                        provider.UnloadCount,
                        "ロードと解放の回数が合わない"
                    );
                }
                finally
                {
                    UnityEngine.Object.Destroy(template);
                }
            });

        /// <summary>
        /// PrefabViewHandle を使う画面。
        /// </summary>
        private sealed class PrefabScreen : AwaitableGameScreen<string, string>
        {
            public bool Entered { get; private set; }

            public TestView View => _view;

            public void Finish(string result)
            {
                Complete(result);
            }

            protected override IViewHandle ViewHandle => new PrefabViewHandle("Tests/PrefabScreen");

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
