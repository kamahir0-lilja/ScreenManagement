#nullable enable
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace SocialGameSample
{
    public sealed class TitleSession : Session<ValueTuple>
    {
        protected override UniTask StartAsync(CancellationToken cancellationToken)
        {
            var title = new TitleScreen();
            title.Pressed += Complete;
            return ShowAsync(NextLayer, title);
        }
    }
}
