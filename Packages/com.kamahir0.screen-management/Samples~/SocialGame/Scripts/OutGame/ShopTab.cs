using System.Threading;
using Cysharp.Threading.Tasks;

namespace SocialGameSample
{
    // ショップのタブの流れ。別のタブが押されるまで続く
    public sealed class ShopTab(OutGameSession session, PlayerData player)
    {
        public async UniTask RunAsync(CancellationToken cancellationToken)
        {
            while (true)
            {
                var item = await session.ShowContentAsync(
                    new ShopScreen(),
                    default,
                    cancellationToken
                );
                var message = $"Buy {item.Coins} coins for {item.Price}?";
                if (await session.ConfirmAsync(message, cancellationToken))
                {
                    player.AddCoins(item.Coins);
                }
            }
        }
    }
}
