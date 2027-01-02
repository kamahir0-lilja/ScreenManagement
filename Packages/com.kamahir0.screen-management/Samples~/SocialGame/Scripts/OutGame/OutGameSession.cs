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
        private readonly UniTaskCompletionSource _loggedOut = new();
        private readonly FrameScreen _frame = new(player);

        // RunAsync の最初で決める
        private Layer _contentLayer;

        // 画面が切り替わる途中か、確認が出ているときは、ボタンが押されても何もしない
        private bool IsBusy =>
            Context is not { IsOperating: false } || Screens is [.., ConfirmScreen];

        protected override string GetSceneName(ValueTuple args) => "SocialGameOutGame";

        protected override async UniTask RunAsync(
            ValueTuple args,
            CancellationToken cancellationToken
        )
        {
            // 重なりの位置を決める。枠は、中身の1つ手前
            _contentLayer = NextLayer;
            var frameLayer = _contentLayer.Next;
            _frame.TabSelected += ChangeTab;

            // 最初の中身と枠を、一緒に出す。この後は、中身だけを入れ替える
            await ShowAsync(_contentLayer.With(CreateHome()), frameLayer.With(_frame));
            await _loggedOut.Task.AttachExternalCancellation(cancellationToken);
        }

        private void ChangeTab(OutGameTab tab)
        {
            if (IsBusy)
            {
                return;
            }

            _frame.SetTab(tab);
            switch (tab)
            {
                case OutGameTab.Home:
                    ShowContent(CreateHome());
                    break;
                case OutGameTab.Character:
                    ShowCharacterList();
                    break;
                case OutGameTab.Shop:
                    ShowContent(new ShopScreen(player, ConfirmAsync));
                    break;
            }
        }

        private HomeScreen CreateHome()
        {
            var home = new HomeScreen(player);
            home.PlayPressed += () => PlayAsync().Forget();
            home.LogOutPressed += () => LogOutAsync().Forget();
            return home;
        }

        private void ShowCharacterList()
        {
            var list = new CharacterListScreen(player);
            list.CharacterSelected += ShowCharacterDetail;
            ShowContent(list);
        }

        private void ShowCharacterDetail(Character character)
        {
            var detail = new CharacterDetailScreen();
            detail.EnhancePressed += () => ShowCharacterEnhance(character);
            detail.BackPressed += ShowCharacterList;
            ShowContent(detail, character);
        }

        private void ShowCharacterEnhance(Character character)
        {
            var enhance = new CharacterEnhanceScreen(player, ConfirmAsync);
            enhance.BackPressed += () => ShowCharacterDetail(character);
            ShowContent(enhance, character);
        }

        private void ShowContent<TArgs>(Screen<TArgs> screen, TArgs args = default!)
        {
            if (!IsBusy)
            {
                ShowAsync(_contentLayer, screen, args).Forget();
            }
        }

        private async UniTaskVoid PlayAsync()
        {
            if (!IsBusy)
            {
                await CallAsync(new QuestSession(player));
            }
        }

        private async UniTaskVoid LogOutAsync()
        {
            if (await ConfirmAsync("Log out?"))
            {
                _loggedOut.TrySetResult();
            }
        }

        // 今の一番手前に確認を出して、答えが出たら閉じる。ポップアップを重ねるのは Session なので、中身の画面に、このメソッドを渡す
        private async UniTask<bool> ConfirmAsync(string message)
        {
            if (IsBusy)
            {
                return false;
            }

            var layer = NextLayer;
            var confirm = new ConfirmScreen();
            await ShowAsync(layer, confirm, new ConfirmArgs(message));
            var isYes = await confirm.WaitForAnswerAsync(LifetimeToken);
            // 別の操作の途中に答えが来たら、終わるのを待ってから閉じる
            await UniTask.WaitUntil(
                () => IsTop && Context is { IsOperating: false },
                cancellationToken: LifetimeToken
            );
            await CloseScreenAsync(layer);
            return isYes;
        }
    }
}
