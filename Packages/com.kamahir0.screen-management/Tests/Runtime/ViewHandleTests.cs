using System;
using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement.Dialog;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Lilja.ScreenManagement.Tests
{
    /// <summary>
    /// 同梱のビューハンドル（Prefab・ダイアログ）を通した動作のテスト。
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
        /// ダイアログのビューハンドルも、先読みしてからロードしたときに、
        /// 枠と中身それぞれのプレハブのロードと解放の回数が1回ずつで釣り合う。
        /// </summary>
        [UnityTest]
        public IEnumerator DialogViewHandle_loads_and_unloads_each_prefab_once() =>
            UniTask.ToCoroutine(async () =>
            {
                const string frameKey = "Tests/DialogFrame";
                const string contentKey = "Tests/DialogContent";

                var template = new GameObject("DialogPartTemplate", typeof(RectTransform));
                try
                {
                    var provider = new CountingPrefabProvider(template);
                    var context = GameScreenContext.CreateRoot(ITransition.None, provider);
                    var handle = new DialogViewHandle(frameKey, contentKey, null, null);
                    handle.Initialize(typeof(ViewHandleTests));

                    await TestAsync.Done(handle.PreloadAsync(context, default), "先読み");
                    await TestAsync.Done(handle.LoadAsync(context, default), "ロード");
                    Assert.IsTrue(handle.IsLoaded);

                    await TestAsync.Done(handle.UnloadAsync(default), "アンロード");
                    Assert.IsFalse(handle.IsLoaded);

                    Assert.AreEqual(1, provider.LoadCountOf(frameKey), "枠のプレハブを2回ロードした");
                    Assert.AreEqual(1, provider.UnloadCountOf(frameKey));
                    Assert.AreEqual(1, provider.LoadCountOf(contentKey), "中身のプレハブを2回ロードした");
                    Assert.AreEqual(1, provider.UnloadCountOf(contentKey));
                }
                finally
                {
                    UnityEngine.Object.Destroy(template);
                }
            });

        /// <summary>
        /// 既定のダイアログを、プレハブ無しで開いて閉じられる。
        /// </summary>
        [UnityTest]
        public IEnumerator ConfirmDialog_opens_without_prefab_and_returns_result() =>
            UniTask.ToCoroutine(async () =>
            {
                var context = GameScreenContext.CreateRoot(ITransition.None);

                var task = ConfirmDialog.CallAsync(context, "タイトル", "本文", "はい", "いいえ");
                await TestAsync.Until(() => context.ActiveScreens.Count == 1, "ダイアログの表示");

                Button yesButton = null;
                await TestAsync.Until(
                    () =>
                    {
                        yesButton = FindButtonByLabel("はい");
                        return yesButton != null;
                    },
                    "「はい」ボタンの生成"
                );

                // 入場演出が終わるのを待ってから押す
                await UniTask.Delay(TimeSpan.FromSeconds(0.5), DelayType.Realtime);
                yesButton.onClick.Invoke();

                var result = await TestAsync.Result(task, "ダイアログの結果");

                Assert.IsTrue(result);
                Assert.AreEqual(0, context.ActiveScreens.Count);
            });

        private static Button FindButtonByLabel(string label)
        {
            foreach (var text in Resources.FindObjectsOfTypeAll<Text>())
            {
                if (text.text != label)
                {
                    continue;
                }

                var button = text.GetComponentInParent<Button>(true);
                if (button != null && button.gameObject.scene.IsValid())
                {
                    return button;
                }
            }
            return null;
        }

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
