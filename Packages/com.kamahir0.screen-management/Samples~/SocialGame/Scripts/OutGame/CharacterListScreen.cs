#nullable enable
using System;
using Lilja.ScreenManagement;

namespace SocialGameSample
{
    public sealed class CharacterListScreen(PlayerData player) : Screen<ValueTuple>
    {
        public event Action<Character>? CharacterSelected;

        protected override string GetPrefabKey(ValueTuple args) => "SocialGameSample/CharacterList";

        protected override void OnPrefabInstantiated()
        {
            var list = Require<ButtonListView>();
            foreach (var character in player.Characters)
            {
                list.Add($"{character.Name}  Lv.{character.Level}", () =>
                    CharacterSelected?.Invoke(character)
                );
            }
        }
    }
}
