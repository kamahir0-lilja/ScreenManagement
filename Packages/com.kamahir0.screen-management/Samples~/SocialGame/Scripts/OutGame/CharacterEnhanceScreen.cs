using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace SocialGameSample
{
    // 強化するなら true、戻るなら false を返す
    public sealed class CharacterEnhanceScreen(PlayerData player) : Screen<Character, bool>
    {
        private Character _character;

        protected override string GetPrefabKey(Character character) =>
            "SocialGameSample/CharacterEnhance";

        protected override UniTask InitializeAsync(
            Character character,
            CancellationToken cancellationToken
        )
        {
            _character = character;
            return UniTask.CompletedTask;
        }

        protected override void OnPrefabInstantiated()
        {
            var view = Require<CharacterView>();
            view.Description.text =
                $"{_character.Name}\nLv.{_character.Level} > Lv.{_character.Level + 1}\n"
                + $"Cost: {_character.EnhanceCost} coins";
            view.EnhanceButton.interactable = player.Coins >= _character.EnhanceCost;
            view.EnhanceButton.onClick.AddListener(() => Complete(true));
            view.BackButton.onClick.AddListener(() => Complete(false));
        }
    }
}
