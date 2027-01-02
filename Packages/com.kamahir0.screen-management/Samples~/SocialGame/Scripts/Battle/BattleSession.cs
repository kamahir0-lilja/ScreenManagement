#nullable enable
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

        protected override string GetSceneName(int stageId) => $"SocialGameStage{stageId}";

        protected override async UniTask<bool> RunAsync(
            int stageId,
            CancellationToken cancellationToken
        )
        {
            // 決着したときに待たせないように、戦っている間に読み込んでおく
            PreloadPrefabs(BattleResultScreen.PrefabKey);

            var hud = new BattleHudScreen();
            hud.PauseRequested += () => PauseAsync().Forget();
            await ShowAsync(NextLayer, hud, stageId);

            var isWin = await Require<BattleField>().PlayAsync(cancellationToken);
            var confirmed = new UniTaskCompletionSource();
            var result = new BattleResultScreen();
            result.OkPressed += () => confirmed.TrySetResult();
            await ShowAsync(NextLayer, result, isWin);
            await confirmed.Task.AttachExternalCancellation(cancellationToken);
            // ここでは閉じない。結果を出したまま、画面を隠す演出に入る
            return isWin;
        }

        private async UniTaskVoid PauseAsync()
        {
            // 画面が切り替わる途中か、HUD の手前に、もう何か（一時停止か結果）が出ているときは、何もしない
            if (Context is not { IsOperating: false } || Screens is not [BattleHudScreen])
            {
                return;
            }

            var field = Require<BattleField>();
            field.IsPaused = true;
            var layer = NextLayer;
            var menu = new ConfirmScreen();
            await ShowAsync(layer, menu, new ConfirmArgs("Paused", "Give Up", "Resume"));
            var givesUp = await menu.WaitForAnswerAsync(LifetimeToken);
            // 別の操作の途中に答えが来たら、終わるのを待ってから閉じる
            await UniTask.WaitUntil(
                () => IsTop && Context is { IsOperating: false },
                cancellationToken: LifetimeToken
            );
            await CloseScreenAsync(layer);
            if (givesUp)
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
