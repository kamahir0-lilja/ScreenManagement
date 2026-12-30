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
    /// 同梱のビューハンドル（プレハブ）を通した動作のテスト。
    /// </summary>
    public sealed class ViewHandleTests : ScreenManagementTestBase
    {
        /// <summary>
        /// Screen を出すと、先読みしてから読み込む。それでも、プレハブのロードと解放の回数が1回ずつで釣り合う。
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
                    var context = SessionContext.Create(null, provider);
                    var screen = new PrefabScreen();

                    var task = screen.CallAsync(context, "x");
                    await TestAsync.Until(() => screen.Entered, "入場");
                    Assert.IsTrue(screen.View != null, "プレハブのビューが注入されていない");

                    screen.Finish("result");
                    await TestAsync.Result(task, "結果");

                    Assert.AreEqual(1, provider.LoadCount, "同じ Screen がプレハブを2回ロードした");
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
        /// PrefabViewHandle を使う Screen。
        /// </summary>
        private sealed class PrefabScreen : Screen<string, string>
        {
            public bool Entered { get; private set; }

            public TestView View => _view;

            public void Finish(string result)
            {
                Complete(result);
            }

            protected override IViewHandle ViewHandle => new PrefabViewHandle("Tests/PrefabScreen");

            protected override UniTask EnterAsync(
                ScreenEnterContext context,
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
