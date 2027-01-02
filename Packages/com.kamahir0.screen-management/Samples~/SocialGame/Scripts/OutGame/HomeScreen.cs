#nullable enable
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace SocialGameSample
{
    // ホーム。クエストも、ログアウトの確認も、自分で呼ぶ。終わるのは、ログアウトしたときだけ
    public sealed class HomeScreen(
        PlayerData player,
        Func<string, CancellationToken, UniTask<bool>> confirm
    ) : Screen<ValueTuple>
    {
        protected override string GetPrefabKey(ValueTuple args) => "SocialGameSample/Home";

        // バトルから戻ったときも、再生成されて、ここに来る。今の結果を出す
        protected override void OnPrefabInstantiated()
        {
            var view = Require<HomeView>();
            view.LastBattle.text = player.LastBattle;
            view.PlayButton.onClick.AddListener(() => PlayAsync().Forget());
            view.LogOutButton.onClick.AddListener(() => LogOutAsync().Forget());
        }

        private async UniTaskVoid PlayAsync()
        {
            // 画面が切り替わる途中に押されたら、何もしない。Context は、この画面が閉じた後は null
            if (Context is { IsOperating: false })
            {
                await CallAsync(new QuestSession(player), default, LifetimeToken);
            }
        }

        private async UniTaskVoid LogOutAsync()
        {
            if (await confirm("Log out?", LifetimeToken))
            {
                Complete();
            }
        }
    }
}
