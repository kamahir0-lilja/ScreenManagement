#nullable enable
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
        private async UniTaskVoid Start()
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
        private string _label = "";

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
    }

    // TitleView.cs に書く。画面の流れは知らない
    public sealed class TitleView : MonoBehaviour
    {
        public Text Label = null!;
        public Button StartButton = null!;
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
            // 画面が切り替わる途中に押されたら、何もしない。Context は、この画面が閉じた後は null
            if (Context is { IsOperating: false })
            {
                await CallAsync(new MenuSession(), default, LifetimeToken);
            }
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
            await ShowAsync(NextLayer, new BattleHudScreen(), stageId);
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
        public async UniTask<bool> PlayAsync(CancellationToken cancellationToken)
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

    #region Screen を重ねる画面

    public sealed class MenuSession : Session<ValueTuple>
    {
        protected override async UniTask RunAsync(
            ValueTuple args,
            CancellationToken cancellationToken
        )
        {
            // 重なりの位置を決める。ヘッダーは、中身の1つ手前
            var content = NextLayer;
            var header = content.Next;

            // 2つの Layer に、まとめて出す
            var top = new MenuTopScreen(ConfirmAsync);
            await ShowAsync(content.With(top), header.With(new MenuHeaderScreen(), "メニュー"));

            while (await top.WaitForResultAsync(cancellationToken) == MenuChoice.Character)
            {
                // content だけを入れ替える。ヘッダーは出たまま
                var character = new CharacterScreen();
                await ShowAsync(content, character);
                await character.WaitForResultAsync(cancellationToken);

                top = new MenuTopScreen(ConfirmAsync);
                await ShowAsync(content, top);
            }
        }

        // ポップアップを重ねるのは Session なので、画面に、このメソッドを渡す
        private async UniTask<bool> ConfirmAsync(
            string question,
            CancellationToken cancellationToken
        )
        {
            // 画面が切り替わる途中か、もう確認が出ているときは、出さずに「いいえ」と答える
            if (Context is not { IsOperating: false } || Screens is [.., ConfirmScreen])
            {
                return false;
            }

            // 今の一番手前に重ねて、答えを待つ。答えが出ると閉じる
            return await ShowAndWaitAsync(
                NextLayer,
                new ConfirmScreen(),
                question,
                cancellationToken
            );
        }
    }

    public enum MenuChoice
    {
        Character,
        Quit,
    }

    public sealed class MenuTopScreen : Screen<ValueTuple, MenuChoice>
    {
        private readonly Func<string, CancellationToken, UniTask<bool>> _confirm;

        public MenuTopScreen(Func<string, CancellationToken, UniTask<bool>> confirm)
        {
            _confirm = confirm;
        }

        protected override string GetPrefabKey(ValueTuple args) => "Screens/MenuTop";

        protected override void OnPrefabInstantiated()
        {
            var view = Require<MenuTopView>();
            view.CharacterButton.onClick.AddListener(() => Complete(MenuChoice.Character));
            view.QuitButton.onClick.AddListener(() => QuitAsync().Forget());
        }

        // 「いいえ」なら、この画面の仕事はまだ終わっていないので、結果は返さない
        private async UniTaskVoid QuitAsync()
        {
            if (await _confirm("やめますか？", LifetimeToken))
            {
                Complete(MenuChoice.Quit);
            }
        }
    }

    #endregion

    #region 残る物と消える物

    public sealed class FieldSession : Session<ValueTuple>
    {
        private int _winCount;
        private UniTaskCompletionSource<int> _encounter = new();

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

    public sealed class MenuTopView : MonoBehaviour
    {
        public Button CharacterButton = null!;
        public Button QuitButton = null!;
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
        public Button MenuButton = null!;
    }

    public sealed class FieldDirector : MonoBehaviour
    {
        public event Action<int>? EnemyTouched;

        public Text WinCount = null!;

        public void ShowWinCount(int count) => WinCount.text = $"{count}";

        public void OnTriggerEnter(Collider other) => EnemyTouched?.Invoke(other.gameObject.layer);
    }

    public static class DebugSwitches
    {
        public static bool AlwaysUnloadBelow { get; set; }
    }

    #endregion
}
