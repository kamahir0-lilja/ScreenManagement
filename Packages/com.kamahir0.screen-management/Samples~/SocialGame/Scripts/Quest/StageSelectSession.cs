#nullable enable
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace SocialGameSample
{
    // 選ばれたステージを返す。戻るなら null
    public sealed class StageSelectSession : Session<ValueTuple, Stage?>
    {
        protected override async UniTask<Stage?> RunAsync(
            ValueTuple args,
            CancellationToken cancellationToken
        )
        {
            var selected = new UniTaskCompletionSource<Stage?>();
            var list = new StageSelectScreen();
            list.StageSelected += stage => selected.TrySetResult(stage);
            list.BackPressed += () => selected.TrySetResult(null);

            await ShowAsync(NextLayer, list);
            return await selected.Task.AttachExternalCancellation(cancellationToken);
        }
    }
}
