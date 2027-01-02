#nullable enable
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace BasicSample
{
    // 押されたことを知らせるだけで、次にどうなるかは知らない
    public sealed class TitleScreen : Screen<string>
    {
        public event Action? StartPressed;

        private string _label = "";

        protected override string GetPrefabKey(string label) => "BasicSample/Title";

        protected override UniTask InitializeAsync(
            string label,
            CancellationToken cancellationToken
        )
        {
            _label = label;
            return UniTask.CompletedTask;
        }

        protected override void OnPrefabInstantiated()
        {
            var view = Require<TitleView>();
            view.StartLabel.text = _label;
            view.StartButton.onClick.AddListener(() => StartPressed?.Invoke());
        }
    }
}
