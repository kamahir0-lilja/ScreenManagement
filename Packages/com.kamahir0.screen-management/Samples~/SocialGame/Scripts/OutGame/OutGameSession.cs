#nullable enable
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace SocialGameSample
{
    public enum OutGameTab
    {
        Home,
        Character,
        Shop,
    }

    // 枠を出したまま、タブで中身を入れ替える画面。ログアウトすると閉じる。共通の背景は、シーンの Canvas にある。
    // ここに書くのは、どの画面を出すかだけ。画面の中で起きることは、それぞれの画面に書く
    public sealed class OutGameSession(PlayerData player) : Session<ValueTuple>
    {
        // この4つは、RunAsync の最初で用意する
        private SessionLayer _contentLayer = null!;
        private SessionLayer _frameLayer = null!;
        private SessionLayer _popupLayer = null!;
        private FrameScreen _frame = null!;
        private OutGameTab _tab;
        private CancellationTokenSource? _tabChange;

        protected override string GetSceneName(ValueTuple args) => "SocialGameOutGame";

        protected override async UniTask RunAsync(
            ValueTuple args,
            CancellationToken cancellationToken
        )
        {
            // 足した順に、奥から手前へ重なる
            _contentLayer = AddLayer();
            _frameLayer = AddLayer();
            _popupLayer = AddLayer();
            _frame = new FrameScreen(player);
            _frame.TabSelected += ChangeTab;

            while (true)
            {
                _frame.SetTab(_tab);
                using var tabChange = CancellationTokenSource.CreateLinkedTokenSource(
                    cancellationToken
                );
                _tabChange = tabChange;
                try
                {
                    switch (_tab)
                    {
                        case OutGameTab.Home:
                            // ホームが終わるのは、ログアウトしたとき
                            var home = new HomeScreen(player, ConfirmAsync);
                            await ShowContentAsync(home, default, tabChange.Token);
                            return;
                        case OutGameTab.Character:
                            await ShowCharactersAsync(tabChange.Token);
                            break;
                        case OutGameTab.Shop:
                            var shop = new ShopScreen(player, ConfirmAsync);
                            await ShowContentAsync(shop, default, tabChange.Token);
                            break;
                    }
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    // フッターのタブが押された。選ばれたタブを、最初から始める
                }
            }
        }

        // 一覧、詳細、強化と、奥へ進む。前の画面に戻るのは、次の画面が終わったとき
        private async UniTask ShowCharactersAsync(CancellationToken cancellationToken)
        {
            while (true)
            {
                var list = new CharacterListScreen(player);
                var character = await ShowContentAsync(list, default, cancellationToken);
                // 詳細で「Enhance」なら奥へ進み、「Back」なら一覧へ戻る
                while (
                    await ShowContentAsync(
                        new CharacterDetailScreen(),
                        character,
                        cancellationToken
                    )
                )
                {
                    var enhance = new CharacterEnhanceScreen(player, ConfirmAsync);
                    await ShowContentAsync(enhance, character, cancellationToken);
                }
            }
        }

        // 中身を入れ替えて、終わるのを待つ。終わっても、次の中身が出るまで、出したままにする
        private async UniTask<TResult> ShowContentAsync<TArgs, TResult>(
            Screen<TArgs, TResult> screen,
            TArgs args,
            CancellationToken cancellationToken
        )
        {
            // 最初の中身と枠を、一緒に出す。2回目からは、枠はもう出ているので、中身だけが入れ替わる
            await ShowAsync(_contentLayer.With(screen, args), _frameLayer.With(_frame));
            return await screen.WaitForResultAsync(cancellationToken);
        }

        // 確認を出して、答えを待つ。ポップアップの Layer は Session が持つので、中身の画面に、このメソッドを渡す
        private async UniTask<bool> ConfirmAsync(
            string message,
            CancellationToken cancellationToken
        )
        {
            // 画面が切り替わる途中か、もう確認が出ているときは、出さずに「No」と答える
            if (Context is not { IsOperating: false } || _popupLayer.Current != null)
            {
                return false;
            }

            var args = new ConfirmArgs(message);
            return await ShowAndWaitAsync(
                _popupLayer,
                new ConfirmScreen(),
                args,
                cancellationToken
            );
        }

        // 今のタブを、どこで待っていてもやめさせる
        private void ChangeTab(OutGameTab tab)
        {
            // 画面が切り替わる途中に押されたら、何もしない
            if (Context is not { IsOperating: false })
            {
                return;
            }

            _tab = tab;
            _tabChange?.Cancel();
        }
    }
}
