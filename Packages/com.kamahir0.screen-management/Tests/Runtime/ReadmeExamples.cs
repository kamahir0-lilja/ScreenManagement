using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

// README に載せているコード例を置いたもの。コンパイルできることを確かめる。動かすテストではない。
// README を直したら、ここも同じに直す。DI の例は、VContainer が要るので置いていない
namespace Lilja.ScreenManagement.Tests.ReadmeExamples
{
    #region 起動する

    public sealed class Bootstrap : MonoBehaviour
    {
        // Unity が呼ぶ。解析には、使っていないように見える
#pragma warning disable IDE0051
        private async UniTaskVoid Start()
#pragma warning restore IDE0051
        {
            while (!destroyCancellationToken.IsCancellationRequested)
            {
                // AppSession が終わったら、最初からやり直す
                await SessionRoot.RunAsync(
                    new AppSession(),
                    cancellationToken: destroyCancellationToken
                );
            }
        }
    }

    // アプリ全体の流れ。引数と結果が要らないので、引数の型は ValueTuple にする
    public sealed class AppSession : Session<ValueTuple>
    {
        protected override async UniTask RunAsync(
            ValueTuple args,
            CancellationToken cancellationToken
        )
        {
            // TitleScreen は、次の節で書く
            var stageId = await CallAsync(new TitleScreen(), "はじめる", cancellationToken);
            Debug.Log($"ステージ {stageId} を始める");
        }
    }

    #endregion

    #region プレハブだけの画面

    public sealed class TitleScreen : Screen<string, int>
    {
        protected override string GetPrefabKey(string label) => "Screens/Title";

        protected override UniTask InitializeAsync(
            string label,
            CancellationToken cancellationToken
        )
        {
            _label = label;
            return UniTask.CompletedTask;
        }

        // インスタンスができた直後
        protected override void OnPrefabInstantiated()
        {
            var view = Require<TitleView>();
            view.Label.text = _label;
            // 結果を返す。この画面が閉じて、呼んだ側の await が再開する
            view.StartButton.onClick.AddListener(() => Complete(3));
        }

        private string _label;
    }

    // TitleView.cs に書く。画面の流れは知らない
    public sealed class TitleView : MonoBehaviour
    {
        public Text Label;
        public Button StartButton;
    }

    public sealed class HomeScreen : Screen<ValueTuple>
    {
        protected override string GetPrefabKey(ValueTuple args) => "Screens/Home";

        protected override void OnPrefabInstantiated()
        {
            var view = Require<HomeView>();
            view.MenuButton.onClick.AddListener(() => OpenMenuAsync().Forget());
        }

        private async UniTaskVoid OpenMenuAsync()
        {
            await CallAsync(new MenuSession(), default, LifetimeToken);
        }
    }

    #endregion

    #region シーンを持つ画面

    public sealed class BattleSession : Session<int, bool>
    {
        // Build Profiles のシーンの一覧に登録しておく
        protected override string GetSceneName(int stageId) => $"Battle{stageId}";

        protected override async UniTask<bool> RunAsync(
            int stageId,
            CancellationToken cancellationToken
        )
        {
            await ShowAsync(AddLayer(), new BattleHudScreen(), stageId);
            // Session の Require は、シーンの中から探す
            return await Require<BattleDirector>().PlayAsync(cancellationToken);
        }
    }

    public sealed class BattleHudScreen : Screen<int>
    {
        protected override string GetPrefabKey(int stageId) => "Screens/BattleHud";
    }

    // シーンに置くコンポーネント
    public sealed class BattleDirector : MonoBehaviour
    {
        // 中身の無い見本なので、実体のデータに触らない
#pragma warning disable CA1822
        public async UniTask<bool> PlayAsync(CancellationToken cancellationToken)
#pragma warning restore CA1822
        {
            await UniTask.Delay(3000, cancellationToken: cancellationToken);
            return true;
        }
    }

    public sealed class AppSessionWithBattle : Session<ValueTuple>
    {
        protected override async UniTask RunAsync(
            ValueTuple args,
            CancellationToken cancellationToken
        )
        {
            var stageId = await CallAsync(new TitleScreen(), "はじめる", cancellationToken);
            var won = await CallAsync(new BattleSession(), stageId, cancellationToken);
            Debug.Log(won);
        }
    }

    #endregion

    #region Layer を重ねる画面

    public enum MenuChoice
    {
        Character,
        Quit,
    }

    public sealed class MenuSession : Session<ValueTuple>
    {
        protected override async UniTask RunAsync(
            ValueTuple args,
            CancellationToken cancellationToken
        )
        {
            // 足した順に、奥から手前へ重なる
            var content = AddLayer();
            var header = AddLayer();
            var popup = AddLayer();

            // 2つの Layer に、まとめて出す
            var top = new MenuTopScreen();
            await ShowAsync(content.With(top), header.With(new MenuHeaderScreen(), "メニュー"));

            while (true)
            {
                switch (await top.WaitForResultAsync(cancellationToken))
                {
                    case MenuChoice.Character:
                        // content だけを入れ替える。ヘッダーは出たまま
                        var character = new CharacterScreen();
                        await ShowAsync(content, character);
                        await character.WaitForResultAsync(cancellationToken);
                        break;

                    case MenuChoice.Quit:
                        // 一番手前に出して答えを待つ。答えが出ると閉じる
                        var question = "やめますか？";
                        if (
                            await ShowAndWaitAsync(
                                popup,
                                new ConfirmScreen(),
                                question,
                                cancellationToken
                            )
                        )
                        {
                            return;
                        }
                        break;
                }

                top = new MenuTopScreen();
                await ShowAsync(content, top);
            }
        }
    }

    #endregion

    #region 残る物と消える物

    public sealed class FieldSession : Session<ValueTuple>
    {
        protected override string GetSceneName(ValueTuple args) => "Field";

        // 最初と、再生成のたびに呼ばれる
        protected override void OnSceneLoaded()
        {
            var director = Require<FieldDirector>();
            director.ShowWinCount(_winCount);
            // MonoBehaviour は、敵に当たったことを知らせるだけ
            director.EnemyTouched += stageId => _encounter.TrySetResult(stageId);
        }

        protected override async UniTask RunAsync(
            ValueTuple args,
            CancellationToken cancellationToken
        )
        {
            while (true)
            {
                var stageId = await _encounter.Task.AttachExternalCancellation(cancellationToken);
                _encounter = new UniTaskCompletionSource<int>();

                // この間に Field のシーンがアンロードされても、ここから再開する
                if (!await CallAsync(new BattleSession(), stageId, cancellationToken))
                {
                    return;
                }
                _winCount++;
                Require<FieldDirector>().ShowWinCount(_winCount);
            }
        }

        private int _winCount;
        private UniTaskCompletionSource<int> _encounter = new();
    }

    #endregion

    #region 背後の Session の扱い、先読み、画面を隠す演出

    public sealed class HeavyMovieSession : Session<ValueTuple>
    {
        protected override BelowMode BelowMode => BelowMode.Unload;

        protected override UniTask RunAsync(ValueTuple args, CancellationToken cancellationToken)
        {
            var preload = PreloadPrefabs("Screens/MenuTop", "Screens/MenuHeader");
            preload.Dispose();
            return UniTask.CompletedTask;
        }
    }

    public sealed class HeavyMovieScreen : Screen<ValueTuple>
    {
        protected override BelowMode BelowModeWhenCalledAlone => BelowMode.Unload;
    }

    public sealed class FadeBootstrap : MonoBehaviour
    {
        public async UniTask RunAsync(ITransition fade)
        {
            var options = new SessionOptions { Transition = fade };
            await SessionRoot.RunAsync(
                new AppSession(),
                options: options,
                cancellationToken: destroyCancellationToken
            );
        }
    }

    #endregion

    #region 知っておくこと

    public sealed class AppSessionWithToTitle : Session<ValueTuple>
    {
        protected override async UniTask RunAsync(
            ValueTuple args,
            CancellationToken cancellationToken
        )
        {
            using var toTitle = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            try
            {
                await CallAsync(new FieldSession(), default, toTitle.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // FieldSession と、その上の Session が全部閉じた
            }
        }
    }

    public abstract class ReasonScreen : Screen<ValueTuple>
    {
        protected override UniTask EnterAsync(
            ScreenEnterContext context,
            CancellationToken cancellationToken
        )
        {
            Debug.Log(context.Reason == ScreenEnterReason.Resumed && context.IsReloaded);
            return UniTask.CompletedTask;
        }
    }

    public abstract class GameSession<TArgs, TResult> : Session<TArgs, TResult>
    {
        protected sealed override BelowMode BelowMode =>
            DebugSwitches.AlwaysUnloadBelow ? BelowMode.Unload : BelowModeInGame;

        protected virtual BelowMode BelowModeInGame => BelowMode.Deactivate;
    }

    #endregion

    #region 例が使う、利用者側の型（README には載せていない）

    public sealed class MenuTopScreen : Screen<ValueTuple, MenuChoice>
    {
        protected override string GetPrefabKey(ValueTuple args) => "Screens/MenuTop";
    }

    public sealed class MenuHeaderScreen : Screen<string>
    {
        protected override string GetPrefabKey(string title) => "Screens/MenuHeader";
    }

    public sealed class CharacterScreen : Screen<ValueTuple>
    {
        protected override string GetPrefabKey(ValueTuple args) => "Screens/Character";
    }

    public sealed class ConfirmScreen : Screen<string, bool>
    {
        protected override string GetPrefabKey(string question) => "Screens/Confirm";
    }

    public sealed class HomeView : MonoBehaviour
    {
        public Button MenuButton;
    }

    public sealed class FieldDirector : MonoBehaviour
    {
        public event Action<int> EnemyTouched;

        public Text WinCount;

        public void ShowWinCount(int count) => WinCount.text = $"{count}";

        public void OnTriggerEnter(Collider other) => EnemyTouched?.Invoke(other.gameObject.layer);
    }

    public static class DebugSwitches
    {
        public static bool AlwaysUnloadBelow { get; set; }
    }

    #endregion
}
