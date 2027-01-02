#nullable enable
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace BasicSample
{
    // 画面を1つ出して、「Start」が押されるまで待つ。引数は、ボタンに出す文字
    public sealed class TitleSession : Session<string>
    {
        protected override async UniTask RunAsync(string label, CancellationToken cancellationToken)
        {
            var started = new UniTaskCompletionSource();
            var title = new TitleScreen();
            title.StartPressed += () => started.TrySetResult();

            await ShowAsync(NextLayer, title, label);
            await started.Task.AttachExternalCancellation(cancellationToken);
        }
    }
}
