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
        protected override UniTask StartAsync(CancellationToken cancellationToken)
        {
            var list = new StageSelectScreen();
            list.StageSelected += Complete;
            list.BackPressed += () => Complete(null);
            return ShowAsync(NextLayer, list);
        }
    }
}
