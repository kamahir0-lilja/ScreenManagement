#nullable enable
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace SocialGameSample
{
    // 戦っている間、出したままの画面
    public sealed class BattleHudScreen : Screen<int>
    {
        public event Action? PauseRequested;

        private int _stageId;

        protected override string GetPrefabKey(int stageId) => "SocialGameSample/BattleHud";

        protected override UniTask InitializeAsync(int stageId, CancellationToken cancellationToken)
        {
            _stageId = stageId;
            return UniTask.CompletedTask;
        }

        protected override void OnPrefabInstantiated()
        {
            var view = Require<BattleHudView>();
            view.Title.text = $"Stage {_stageId}";
            view.PauseButton.onClick.AddListener(() => PauseRequested?.Invoke());
        }
    }
}
