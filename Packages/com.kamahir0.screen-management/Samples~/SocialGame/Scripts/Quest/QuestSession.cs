#nullable enable
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace SocialGameSample
{
    // ステージ選択からバトルまで。自分では何も出さないので、2つの画面の間は隠れたままで、背後のアウトゲームが見えない
    public sealed class QuestSession(PlayerData player) : Session<ValueTuple>
    {
        protected override async UniTask RunAsync(
            ValueTuple args,
            CancellationToken cancellationToken
        )
        {
            var stage = await CallAsync(new StageSelectSession(), default, cancellationToken);
            if (stage == null)
            {
                return;
            }

            var isWin = await CallAsync(new BattleSession(), stage.Id, cancellationToken);
            // アウトゲームが再生成される前に反映する。戻ったときには、新しい所持金と結果が出ている
            player.ApplyBattle(stage, isWin);
        }
    }
}
