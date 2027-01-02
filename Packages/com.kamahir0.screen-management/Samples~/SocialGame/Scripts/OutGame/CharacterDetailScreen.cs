#nullable enable
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace SocialGameSample
{
    // 強化へ進むなら true、戻るなら false を返す
    public sealed class CharacterDetailScreen : Screen<Character, bool>
    {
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
            view.EnhanceButton.onClick.AddListener(() => Complete(true));
            view.BackButton.onClick.AddListener(() => Complete(false));
        }
    }
}
