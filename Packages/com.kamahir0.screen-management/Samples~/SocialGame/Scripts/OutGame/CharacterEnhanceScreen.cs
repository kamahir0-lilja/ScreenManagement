#nullable enable
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace SocialGameSample
{
    // 強化。確認も強化も、自分で行う。何回強化しても同じ画面のままで、Session に知らせるのは「Back」だけ
    public sealed class CharacterEnhanceScreen(
        PlayerData player,
        Func<string, UniTask<bool>> confirm
    ) : Screen<Character>
    {
        public event Action? BackPressed;

        // InitializeAsync で受け取る
        private Character _character = null!;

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
            view.EnhanceButton.onClick.AddListener(() => EnhanceAsync().Forget());
            view.BackButton.onClick.AddListener(() => BackPressed?.Invoke());
            ShowStatus();
        }

        private async UniTaskVoid EnhanceAsync()
        {
            if (await confirm($"Spend {_character.EnhanceCost} coins?"))
            {
                player.Enhance(_character);
                ShowStatus();
            }
        }

        private void ShowStatus()
        {
            var view = Require<CharacterView>();
            view.Description.text =
                $"{_character.Name}\nLv.{_character.Level} > Lv.{_character.Level + 1}\n"
                + $"Cost: {_character.EnhanceCost} coins";
            view.EnhanceButton.interactable = player.Coins >= _character.EnhanceCost;
        }
    }
}
