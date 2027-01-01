using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace SocialGameSample
{
    public enum BattleAction
    {
        Win,
        Lose,
        Pause,
    }

    // 戦っている間、出したままの画面
    public sealed class BattleHudScreen : Screen<int>
    {
        private int _stageId;
        private UniTaskCompletionSource<BattleAction> _action = new();

        // 次に押されたボタンを待つ。Complete は1回しか返せないので、出したまま何度も待てるように、自分で持つ。
        // 待っていない間に押された分は、捨てる
        public UniTask<BattleAction> WaitForActionAsync(CancellationToken cancellationToken)
        {
            _action = new UniTaskCompletionSource<BattleAction>();
            return _action.Task.AttachExternalCancellation(cancellationToken);
        }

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
            view.WinButton.onClick.AddListener(() => _action.TrySetResult(BattleAction.Win));
            view.LoseButton.onClick.AddListener(() => _action.TrySetResult(BattleAction.Lose));
            view.PauseButton.onClick.AddListener(() => _action.TrySetResult(BattleAction.Pause));
        }
    }
}
