#nullable enable
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace SocialGameSample
{
    public sealed class BattleResultScreen : Screen<bool>
    {
        // 先に読み込むときにも使う
        public const string PrefabKey = "SocialGameSample/BattleResult";

        public event Action? OkPressed;

        private bool _isWin;

        protected override string GetPrefabKey(bool isWin) => PrefabKey;

        protected override UniTask InitializeAsync(bool isWin, CancellationToken cancellationToken)
        {
            _isWin = isWin;
            return UniTask.CompletedTask;
        }

        protected override void OnPrefabInstantiated()
        {
            var view = Require<BattleResultView>();
            view.Message.text = _isWin ? "You Win!" : "You Lose...";
            view.OkButton.onClick.AddListener(() => OkPressed?.Invoke());
        }
    }
}
