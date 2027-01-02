#nullable enable
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace SocialGameSample
{
    // ステージごとのシーンで戦い、勝ったかどうかを返す。どこから呼ばれたか、報酬が何かは知らない
    public sealed class BattleSession : Session<int, bool>
    {
        private int _stageId;

        // アウトゲームのシーンとインスタンスをアンロードして、メモリを空ける
        protected override BelowMode BelowMode => BelowMode.Unload;

        protected override UniTask InitializeAsync(int stageId, CancellationToken cancellationToken)
        {
            _stageId = stageId;
            return UniTask.CompletedTask;
        }

        protected override string GetSceneName(int stageId) => $"SocialGameStage{stageId}";

        // 始まりから決着まで、順番が決まっているので、上から順に書く
        protected override async UniTask StartAsync(CancellationToken cancellationToken)
        {
            // 決着したときに待たせないように、戦っている間に読み込んでおく
            PreloadPrefabs(BattleResultScreen.PrefabKey);

            var hud = new BattleHudScreen();
            hud.PauseRequested += () => PauseAsync().Forget();
            await ShowAsync(NextLayer, hud, _stageId);

            var isWin = await Require<BattleField>().PlayAsync(cancellationToken);
            var result = new BattleResultScreen();
            // 結果の Screen は、自分では閉じない。出したまま、画面を隠す演出に入る
            result.OkPressed += () => Complete(isWin);
            await ShowAsync(NextLayer, result, isWin);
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
