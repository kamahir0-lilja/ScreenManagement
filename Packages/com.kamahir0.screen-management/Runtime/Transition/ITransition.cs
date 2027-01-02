#nullable enable
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Lilja.ScreenManagement
{
    /// <summary> 画面を隠す演出。フェードなど。どちらも最後まで待ち、途中ではキャンセルしない </summary>
    public interface ITransition
    {
        /// <summary> 何もしない演出。既定の演出を使わない Session に指定する </summary>
        static readonly ITransition None = new NoneTransition();

        /// <summary> 画面を隠す </summary>
        UniTask OutAsync(CancellationToken cancellationToken);

        /// <summary> 隠した画面を見せる </summary>
        UniTask InAsync(CancellationToken cancellationToken);

        private sealed class NoneTransition : ITransition
        {
            public UniTask OutAsync(CancellationToken cancellationToken) => UniTask.CompletedTask;

            public UniTask InAsync(CancellationToken cancellationToken) => UniTask.CompletedTask;
        }
    }
}
