#nullable enable
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace BasicSample
{
    // 画面を1つ出して、「Start」が押されたら閉じる。引数は、ボタンに出す文字
    public sealed class TitleSession : Session<string>
    {
        private string _label = "";

        protected override UniTask InitializeAsync(
            string label,
            CancellationToken cancellationToken
        )
        {
            _label = label;
            return UniTask.CompletedTask;
        }

        protected override UniTask StartAsync(CancellationToken cancellationToken)
        {
            var title = new TitleScreen();
            title.StartPressed += Complete;
            return ShowAsync(NextLayer, title, _label);
        }
    }
}
