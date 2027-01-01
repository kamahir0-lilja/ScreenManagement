using System;
using Lilja.ScreenManagement;

namespace SocialGameSample
{
    public sealed record ShopItem(int Coins, string Price);

    // 選ばれた商品を結果として返す
    public sealed class ShopScreen : Screen<ValueTuple, ShopItem>
    {
        private static readonly ShopItem[] Items = { new(500, "$4.99"), new(1200, "$9.99") };

        protected override string GetPrefabKey(ValueTuple args) => "SocialGameSample/Shop";

        protected override void OnPrefabInstantiated()
        {
            var list = Require<ButtonListView>();
            foreach (var item in Items)
            {
                list.Add($"{item.Coins} coins  {item.Price}", () => Complete(item));
            }
        }
    }
}
