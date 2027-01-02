#nullable enable
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace SocialGameSample
{
    public sealed class CharacterDetailScreen : Screen<Character>
    {
        public event Action? EnhancePressed;
        public event Action? BackPressed;

        // InitializeAsync で受け取る
        private Character _character = null!;

        protected override string GetPrefabKey(Character character) =>
            "SocialGameSample/CharacterDetail";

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
            view.Description.text = $"{_character.Name}\nLv.{_character.Level}";
            view.EnhanceButton.onClick.AddListener(() => EnhancePressed?.Invoke());
            view.BackButton.onClick.AddListener(() => BackPressed?.Invoke());
        }
    }
}
