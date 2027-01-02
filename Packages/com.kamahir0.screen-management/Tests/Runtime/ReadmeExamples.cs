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
        protected override async UniTask StartAsync(CancellationToken cancellationToken)
        {
            // TitleSession は、次の節で書く
            var stageId = await CallAsync(new TitleSession(), "はじめる", cancellationToken);
            Debug.Log($"ステージ {stageId} を始める");
            // 閉じる。呼ばないと、開いたままになる
            Complete();
        }
    }

    #endregion

    #region 画面を1つ出す

    // Session。画面を1つ出して、ボタンが押されたら、結果を返して閉じる
    public sealed class TitleSession : Session<string, int>
    {
        private string _label = "";

        // 引数を、自分の状態にする
        protected override UniTask InitializeAsync(
            string label,
            CancellationToken cancellationToken
        )
        {
            _label = label;
            return UniTask.CompletedTask;
        }

        protected override UniTask StartAsync(CancellationToken cancellationToken)
        {
            var title = new TitleScreen();
            // 押されたら、番号を結果にして閉じる。タイトルも一緒に閉じて、呼んだ側の await が再開する
            title.StartPressed += Complete;
            return ShowAsync(NextLayer, title, _label);
        }
    }

    // Session の中に出す画面。押されたことを知らせるだけで、次にどうなるかは知らない
    public sealed class TitleScreen : Screen<string>
    {
        public event Action<int>? StartPressed;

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
            view.StartButton.onClick.AddListener(() => StartPressed?.Invoke(3));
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

    #region シーンを持つ Session

    public sealed class BattleSession : Session<int, bool>
    {
        private int _stageId;

        protected override UniTask InitializeAsync(int stageId, CancellationToken cancellationToken)
        {
            _stageId = stageId;
            return UniTask.CompletedTask;
        }

        // Build Profiles のシーンの一覧に登録しておく
        protected override string GetSceneName(int stageId) => $"Battle{stageId}";

        protected override async UniTask StartAsync(CancellationToken cancellationToken)
        {
            await ShowAsync(NextLayer, new BattleHudScreen(), _stageId);
            // Session の Require は、シーンの中から探す
            Complete(await Require<BattleDirector>().PlayAsync(cancellationToken));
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
        protected override async UniTask StartAsync(CancellationToken cancellationToken)
        {
            var stageId = await CallAsync(new TitleSession(), "はじめる", cancellationToken);
            var won = await CallAsync(new BattleSession(), stageId, cancellationToken);
            Debug.Log(won);
            Complete();
        }
    }

    #endregion

    #region Screen を重ねる画面

    public sealed class MenuSession : Session<ValueTuple>
    {
        // StartAsync の最初で決める
        private Layer _contentLayer;

        // 画面が切り替わる途中か、確認が出ているときは、ボタンが押されても何もしない
        private bool IsBusy =>
            Context is not { IsOperating: false } || Screens is [.., ConfirmScreen];

        protected override UniTask StartAsync(CancellationToken cancellationToken)
        {
            // 重なりの位置を決める。ヘッダーは、中身の1つ手前
            _contentLayer = NextLayer;
            var headerLayer = _contentLayer.Next;

            // 2つの Layer に、まとめて出す
            return ShowAsync(
                _contentLayer.With(CreateTop()),
                headerLayer.With(new MenuHeaderScreen(), "メニュー")
            );
        }

        private MenuTopScreen CreateTop()
        {
            var top = new MenuTopScreen();
            top.CharacterPressed += ShowCharacter;
            top.QuitPressed += () => QuitAsync().Forget();
            return top;
        }

        // 中身だけを入れ替える。ヘッダーは出たまま
        private void ShowCharacter()
        {
            var character = new CharacterScreen();
            character.BackPressed += () => ShowContent(CreateTop());
            ShowContent(character);
        }

        private void ShowContent(Screen<ValueTuple> screen)
        {
            if (!IsBusy)
            {
                ShowAsync(_contentLayer, screen).Forget();
            }
        }

        // 今の一番手前に確認を出して、答えが出たら閉じる
        private async UniTaskVoid QuitAsync()
        {
            if (IsBusy)
            {
                return;
            }

            var layer = NextLayer;
            var confirm = new ConfirmScreen();
            await ShowAsync(layer, confirm, "やめますか？");
            var isYes = await confirm.WaitForAnswerAsync(LifetimeToken);
            // 別の操作の途中に答えが来たら、終わるのを待ってから閉じる
            await UniTask.WaitUntil(
                () => IsTop && Context is { IsOperating: false },
                cancellationToken: LifetimeToken
            );
            await CloseScreenAsync(layer);
            if (isYes)
            {
                Complete();
            }
        }
    }

    public sealed class MenuTopScreen : Screen<ValueTuple>
    {
        public event Action? CharacterPressed;
        public event Action? QuitPressed;

        protected override string GetPrefabKey(ValueTuple args) => "Screens/MenuTop";

        protected override void OnPrefabInstantiated()
        {
            var view = Require<MenuTopView>();
            view.CharacterButton.onClick.AddListener(() => CharacterPressed?.Invoke());
            view.QuitButton.onClick.AddListener(() => QuitPressed?.Invoke());
        }
    }

    public sealed class ConfirmScreen : Screen<string>
    {
        private readonly UniTaskCompletionSource<bool> _answer = new();
        private string _question = "";

        public UniTask<bool> WaitForAnswerAsync(CancellationToken cancellationToken) =>
            _answer.Task.AttachExternalCancellation(cancellationToken);

        protected override string GetPrefabKey(string question) => "Screens/Confirm";

        protected override UniTask InitializeAsync(
            string question,
            CancellationToken cancellationToken
        )
        {
            _question = question;
            return UniTask.CompletedTask;
        }

        protected override void OnPrefabInstantiated()
        {
            var view = Require<ConfirmView>();
            view.Question.text = _question;
            view.YesButton.onClick.AddListener(() => _answer.TrySetResult(true));
            view.NoButton.onClick.AddListener(() => _answer.TrySetResult(false));
        }

        // 答えが出ないまま閉じても、待っている側を止めたままにしない
        protected override void DisposeCore() => _answer.TrySetCanceled();
    }

    #endregion

    #region 残る物と消える物

    public sealed class FieldSession : Session<int>
    {
        private int _winCount;

        protected override string GetSceneName(int slot) => "Field";

        // 引数を、自分の状態にする。読み込みもここに書く。1回だけ呼ばれる
        protected override async UniTask InitializeAsync(
            int slot,
            CancellationToken cancellationToken
        )
        {
            _winCount = await SaveData.LoadWinCountAsync(slot, cancellationToken);
        }

        // 今の状態を、シーンに映す。最初と、再生成のたびに呼ばれる
        protected override void OnSceneLoaded()
        {
            var director = Require<FieldDirector>();
            director.ShowWinCount(_winCount);
            // MonoBehaviour は、敵に当たったことを知らせるだけ
            director.EnemyTouched += stageId => BattleAsync(stageId).Forget();
        }

        private async UniTaskVoid BattleAsync(int stageId)
        {
            if (Context is not { IsOperating: false })
            {
                return;
            }

            // この間に Field のシーンがアンロードされても、ここから再開する
            if (await CallAsync(new BattleSession(), stageId, LifetimeToken))
            {
                _winCount++;
                Require<FieldDirector>().ShowWinCount(_winCount);
            }
            else
            {
                Complete();
            }
        }
    }

    #endregion

    #region 背後の Session の扱い、先読み、画面を隠す演出

    public sealed class HeavyMovieSession : Session<ValueTuple>
    {
        protected override BelowMode BelowMode => BelowMode.Unload;

        protected override UniTask StartAsync(CancellationToken cancellationToken)
        {
            var preload = PreloadPrefabs("Screens/MenuTop", "Screens/MenuHeader");
            preload.Dispose();
            return UniTask.CompletedTask;
        }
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

    public sealed class FieldSessionWithNotice : Session<ValueTuple>
    {
        protected override UniTask StartAsync(CancellationToken cancellationToken) =>
            ShowNoticeAsync("メンテナンスのお知らせ");

        // サーバーからの知らせなど、いつ来るか分からない物を出す
        private async UniTask ShowNoticeAsync(string message)
        {
            await UniTask.WaitUntil(
                () => IsTop && Context is { IsOperating: false },
                cancellationToken: LifetimeToken
            );
            // 待っている間に、ほかの画面が出ているかもしれないので、NextLayer は、待った後に読む
            await ShowAsync(NextLayer, new NoticeScreen(), message);
        }
    }

    public sealed class AppSessionWithToTitle : Session<ValueTuple>
    {
        protected override async UniTask StartAsync(CancellationToken cancellationToken)
        {
            while (true)
            {
                await CallAsync(new TitleSession(), "はじめる", cancellationToken);
                using var toTitle = CancellationTokenSource.CreateLinkedTokenSource(
                    cancellationToken
                );
                try
                {
                    await CallAsync(new FieldSession(), default, toTitle.Token);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    // FieldSession と、その上の Session が全部閉じた。もう一度、タイトルから始める
                }
            }
        }
    }

    public abstract class ReasonScreen : Screen<ValueTuple>
    {
        protected override UniTask EnterAsync(
            EnterContext context,
            CancellationToken cancellationToken
        )
        {
            Debug.Log(context.Reason == EnterReason.Resumed && context.IsReloaded);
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
        public event Action? BackPressed;

        protected override string GetPrefabKey(ValueTuple args) => "Screens/Character";

        protected override void OnPrefabInstantiated()
        {
            Require<Button>().onClick.AddListener(() => BackPressed?.Invoke());
        }
    }

    public sealed class ConfirmView : MonoBehaviour
    {
        public Text Question = null!;
        public Button YesButton = null!;
        public Button NoButton = null!;
    }

    public sealed class NoticeScreen : Screen<string>
    {
        protected override string GetPrefabKey(string message) => "Screens/Notice";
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

    public static class SaveData
    {
        public static async UniTask<int> LoadWinCountAsync(int slot, CancellationToken token)
        {
            await UniTask.Yield(token);
            return PlayerPrefs.GetInt($"WinCount{slot}");
        }
    }

    public static class DebugSwitches
    {
        public static bool AlwaysUnloadBelow { get; set; }
    }

    #endregion
}
