#nullable enable
using System;
using Lilja.ScreenManagement;

namespace SocialGameSample
{
    // 選ばれたキャラを結果として返す
    public sealed class CharacterListScreen(PlayerData player) : Screen<ValueTuple, Character>
    {
        protected override string GetPrefabKey(ValueTuple args) => "SocialGameSample/CharacterList";

        protected override void OnPrefabInstantiated()
        {
            var list = Require<ButtonListView>();
            foreach (var character in player.Characters)
            {
                list.Add($"{character.Name}  Lv.{character.Level}", () => Complete(character));
            }
        }
    }
}
