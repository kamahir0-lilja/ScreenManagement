#nullable enable
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace SocialGameSample
{
    // アプリ全体の流れ。タイトル、アウトゲーム、ログアウトしたらタイトル、と繰り返す。
    // 呼び出しの全体は、次のとおり
    //   AppSession
    //     TitleSession
    //     OutGameSession         HomeScreen、CharacterListScreen、ShopScreen などを、タブで入れ替える
    //       QuestSession         HomeScreen の「Play」から
    //         StageSelectSession
    //         BattleSession
    public sealed class AppSession(GoHomeButton goHomeButton) : Session<ValueTuple>
    {
        protected override async UniTask StartAsync(CancellationToken cancellationToken)
        {
            while (true)
            {
                await CallAsync(new TitleSession(), default, cancellationToken);
                await PlayAsync(new PlayerData(), cancellationToken);
            }
        }

        // ログアウトするまで、アウトゲームを呼ぶ
        private async UniTask PlayAsync(PlayerData player, CancellationToken cancellationToken)
        {
            while (true)
            {
                // ボタンが押されたら、アウトゲームに渡したトークンをキャンセルする。
                // バトル中でもポップアップが出ていても、上の画面から順に閉じて、下の catch に来る
                using var goHome = CancellationTokenSource.CreateLinkedTokenSource(
                    cancellationToken
                );
                goHomeButton.Show(goHome.Cancel);
                try
                {
                    await CallAsync(new OutGameSession(player), default, goHome.Token);
                    return;
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    // もう一度アウトゲームを呼ぶと、ホームから始まる
                }
                finally
                {
                    // アプリが終わるときは、ボタンが先に破棄されている
                    if (goHomeButton != null)
                    {
                        goHomeButton.Hide();
                    }
                }
            }
        }
    }
}
