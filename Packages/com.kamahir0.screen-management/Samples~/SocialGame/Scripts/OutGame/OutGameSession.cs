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
    // タブの中の流れは、HomeTab、CharacterTab、ShopTab に分けて書く
    public sealed class OutGameSession(PlayerData player) : Session<ValueTuple>
    {
        private SessionLayer _contentLayer;
        private SessionLayer _frameLayer;
        private SessionLayer _popupLayer;
        private FrameScreen _frame;
        private OutGameTab _tab;
        private CancellationTokenSource _tabChange;

        // タブに渡す操作。Screen を出す操作は、Session の中からしか呼べないので、タブに要る物だけを公開する

        // 中身を入れ替えて、答えを待つ。答えが出ても、次の中身が出るまで、出したままにする
        public async UniTask<TResult> ShowContentAsync<TArgs, TResult>(
            Screen<TArgs, TResult> screen,
            TArgs args,
            CancellationToken cancellationToken
        )
        {
            // 最初の中身と枠を、一緒に出す。2回目からは、枠はもう出ているので、中身だけが入れ替わる
            await ShowAsync(_contentLayer.With(screen, args), _frameLayer.With(_frame));
            return await screen.WaitForResultAsync(cancellationToken);
        }

        public UniTask<bool> ConfirmAsync(string message, CancellationToken cancellationToken) =>
            ShowAndWaitAsync(
                _popupLayer,
                new ConfirmScreen(),
                new ConfirmArgs(message),
                cancellationToken
            );

        public UniTask PlayQuestAsync(CancellationToken cancellationToken) =>
            CallAsync(new QuestSession(player), default, cancellationToken);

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
                            await new HomeTab(this, player).RunAsync(tabChange.Token);
                            return;
                        case OutGameTab.Character:
                            await new CharacterTab(this, player).RunAsync(tabChange.Token);
                            break;
                        case OutGameTab.Shop:
                            await new ShopTab(this, player).RunAsync(tabChange.Token);
                            break;
                    }
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    // フッターのタブが押された。選ばれたタブを、最初から始める
                }
            }
        }

        // 今のタブの流れを、どこで待っていてもやめさせる
        private void ChangeTab(OutGameTab tab)
        {
            _tab = tab;
            _tabChange.Cancel();
        }
    }
}
