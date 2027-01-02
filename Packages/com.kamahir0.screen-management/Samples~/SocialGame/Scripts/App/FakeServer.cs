#nullable enable
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace SocialGameSample
{
    public sealed record Stage(int Id, string Name, int Reward);

    // 通信のつもり。少し待ってから、決まったデータを返す
    public static class FakeServer
    {
        public static async UniTask<IReadOnlyList<Stage>> LoadStagesAsync(
            CancellationToken cancellationToken
        )
        {
            await UniTask.Delay(1000, cancellationToken: cancellationToken);
            return new[] { new Stage(1, "Forest", 200), new Stage(2, "Volcano", 500) };
        }
    }
}
