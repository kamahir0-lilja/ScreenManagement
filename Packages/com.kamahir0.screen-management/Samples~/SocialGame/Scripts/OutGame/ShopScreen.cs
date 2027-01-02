#nullable enable
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace SocialGameSample
{
    public sealed record ShopItem(int Coins, string Price);

    // ショップ。確認も購入も、自分で行う。別のタブが押されるまで出したままなので、Complete は呼ばない
    public sealed class ShopScreen(
        PlayerData player,
        Func<string, CancellationToken, UniTask<bool>> confirm
    ) : Screen<ValueTuple>
    {
        private static readonly ShopItem[] Items = { new(500, "$4.99"), new(1200, "$9.99") };

        protected override string GetPrefabKey(ValueTuple args) => "SocialGameSample/Shop";

        protected override void OnPrefabInstantiated()
        {
            var list = Require<ButtonListView>();
            foreach (var item in Items)
            {
                list.Add($"{item.Coins} coins  {item.Price}", () => BuyAsync(item).Forget());
            }
        }

        private async UniTaskVoid BuyAsync(ShopItem item)
        {
            if (await confirm($"Buy {item.Coins} coins for {item.Price}?", LifetimeToken))
            {
                player.AddCoins(item.Coins);
            }
        }
    }
}
