using System.Threading;
using Cysharp.Threading.Tasks;

namespace SocialGameSample
{
    // ホームのタブの流れ。ログアウトすると終わる
    public sealed class HomeTab(OutGameSession session, PlayerData player)
    {
        public async UniTask RunAsync(CancellationToken cancellationToken)
        {
            while (true)
            {
                var home = new HomeScreen(player);
                switch (await session.ShowContentAsync(home, default, cancellationToken))
                {
                    case HomeChoice.Play:
                        // この間に、アウトゲームのシーンもホームの画面もアンロードされるが、ここから再開する
                        await session.PlayQuestAsync(cancellationToken);
                        break;
                    case HomeChoice.LogOut:
                        if (await session.ConfirmAsync("Log out?", cancellationToken))
                        {
                            return;
                        }
                        break;
                }
            }
        }
    }
}
