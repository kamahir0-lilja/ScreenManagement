#nullable enable
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace BasicSample
{
    // プレハブだけの画面。引数は、ボタンに出す文字
    public sealed class TitleScreen : Screen<string>
    {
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
            // Complete を呼ぶと、呼んだ側の await が再開する
            view.StartButton.onClick.AddListener(Complete);
        }
    }
}
