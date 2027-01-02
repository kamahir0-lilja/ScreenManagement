using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace SocialGameSample
{
    // ステージごとのシーンで戦い、勝ったかどうかを返す。どこから呼ばれたか、報酬が何かは知らない
    public sealed class BattleSession : Session<int, bool>
    {
        // アウトゲームのシーンとインスタンスをアンロードして、メモリを空ける
        protected override BelowMode BelowMode => BelowMode.Unload;

        private SessionLayer _popupLayer;

        protected override string GetSceneName(int stageId) => $"SocialGameStage{stageId}";

        protected override async UniTask<bool> RunAsync(
            int stageId,
            CancellationToken cancellationToken
        )
        {
            // 決着したときに待たせないように、戦っている間に読み込んでおく
            PreloadPrefabs(BattleResultScreen.PrefabKey);

            var hudLayer = AddLayer();
            _popupLayer = AddLayer();
            var hud = new BattleHudScreen();
            hud.PauseRequested += () => PauseAsync().Forget();
            await ShowAsync(hudLayer, hud, stageId);

            var isWin = await Require<BattleField>().PlayAsync(cancellationToken);
            // ShowAndWaitAsync と違い、答えが出ても閉じない。結果を出したまま、画面を隠す演出に入る
            var result = new BattleResultScreen();
            await ShowAsync(_popupLayer, result, isWin);
            await result.WaitForResultAsync(cancellationToken);
            return isWin;
        }

        private async UniTaskVoid PauseAsync()
        {
            // 画面が切り替わる途中か、もうポップアップ（一時停止か結果）が出ているときは、何もしない
            if (Context.IsOperating || _popupLayer.Current != null)
            {
                return;
            }

            var field = Require<BattleField>();
            field.IsPaused = true;
            var menu = new ConfirmArgs("Paused", "Give Up", "Resume");
            if (await ShowAndWaitAsync(_popupLayer, new ConfirmScreen(), menu, LifetimeToken))
            {
                field.GiveUp();
            }
            else
            {
                field.IsPaused = false;
            }
        }
    }
}
