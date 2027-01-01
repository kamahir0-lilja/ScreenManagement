using System.Threading;
using Cysharp.Threading.Tasks;

namespace SocialGameSample
{
    // キャラ成長のタブの流れ。別のタブが押されるまで続く。
    // 一覧、詳細、強化と奥へ進むごとに、メソッドを呼ぶ。メソッドから戻ると、1つ前の画面に戻る
    public sealed class CharacterTab(OutGameSession session, PlayerData player)
    {
        public async UniTask RunAsync(CancellationToken cancellationToken)
        {
            while (true)
            {
                var list = new CharacterListScreen(player);
                var character = await session.ShowContentAsync(list, default, cancellationToken);
                await ShowDetailAsync(character, cancellationToken);
            }
        }

        private async UniTask ShowDetailAsync(
            Character character,
            CancellationToken cancellationToken
        )
        {
            // 「Enhance」なら奥へ進み、「Back」なら一覧へ戻る
            while (
                await session.ShowContentAsync(
                    new CharacterDetailScreen(),
                    character,
                    cancellationToken
                )
            )
            {
                await EnhanceAsync(character, cancellationToken);
            }
        }

        private async UniTask EnhanceAsync(Character character, CancellationToken cancellationToken)
        {
            // 「Enhance Now」なら確認し、「Back」なら詳細へ戻る
            while (
                await session.ShowContentAsync(
                    new CharacterEnhanceScreen(player),
                    character,
                    cancellationToken
                )
            )
            {
                var message = $"Spend {character.EnhanceCost} coins?";
                if (await session.ConfirmAsync(message, cancellationToken))
                {
                    player.Enhance(character);
                }
            }
        }
    }
}
