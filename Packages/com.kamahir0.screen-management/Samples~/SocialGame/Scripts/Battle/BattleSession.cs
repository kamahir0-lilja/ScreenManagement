using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace SocialGameSample
{
    // ステージごとのシーンで戦い、勝ったかどうかを返す。どこから呼ばれたか、報酬が何かは知らない
    public sealed class BattleSession : Session<int, bool>
    {
        // アウトゲームをアンロードして、メモリを空ける
        protected override BelowMode BelowMode => BelowMode.Unload;

        protected override string GetSceneName(int stageId) => $"SocialGameStage{stageId}";

        protected override async UniTask<bool> RunAsync(
            int stageId,
            CancellationToken cancellationToken
        )
        {
            // 決着したときに待たせないように、戦っている間に読み込んでおく
            PreloadPrefabs(BattleResultScreen.PrefabKey);

            var hudLayer = AddLayer();
            var popupLayer = AddLayer();
            var hud = new BattleHudScreen();
            await ShowAsync(hudLayer, hud, stageId);

            var isWin = await FightAsync(hud, popupLayer, cancellationToken);
            // ShowAndWaitAsync と違い、答えが出ても閉じない。結果を出したまま、画面を隠す演出に入る
            var result = new BattleResultScreen();
            await ShowAsync(popupLayer, result, isWin);
            await result.WaitForResultAsync(cancellationToken);
            return isWin;
        }

        private async UniTask<bool> FightAsync(
            BattleHudScreen hud,
            SessionLayer popupLayer,
            CancellationToken cancellationToken
        )
        {
            var field = Require<BattleField>();
            var pauseMenu = new ConfirmArgs("Paused", "Give Up", "Resume");
            while (true)
            {
                switch (await hud.WaitForActionAsync(cancellationToken))
                {
                    case BattleAction.Win:
                        return true;
                    case BattleAction.Lose:
                        return false;
                    case BattleAction.Pause:
                        field.IsPaused = true;
                        var givesUp = await ShowAndWaitAsync(
                            popupLayer,
                            new ConfirmScreen(),
                            pauseMenu,
                            cancellationToken
                        );
                        if (givesUp)
                        {
                            return false;
                        }
                        field.IsPaused = false;
                        break;
                }
            }
        }
    }
}
