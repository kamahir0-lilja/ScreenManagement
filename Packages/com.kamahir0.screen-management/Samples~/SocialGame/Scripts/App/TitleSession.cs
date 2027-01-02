#nullable enable
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace SocialGameSample
{
    public sealed class TitleSession : Session<ValueTuple>
    {
        protected override async UniTask RunAsync(
            ValueTuple args,
            CancellationToken cancellationToken
        )
        {
            var started = new UniTaskCompletionSource();
            var title = new TitleScreen();
            title.Pressed += () => started.TrySetResult();

            await ShowAsync(NextLayer, title);
            await started.Task.AttachExternalCancellation(cancellationToken);
        }
    }
}
