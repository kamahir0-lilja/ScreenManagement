#nullable enable
using System;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Lilja.ScreenManagement
{
    /// <summary> 引数を結び付けた、Session の1回分の呼び出し </summary>
    internal sealed class SessionCall<TResult>
    {
        public SessionCore Session { get; }

        public Func<string?> GetSceneName { get; }

        public Func<CancellationToken, UniTask<TResult>> RunAsync { get; }

        public SessionCall(
            SessionCore session,
            Func<string?> getSceneName,
            Func<CancellationToken, UniTask<TResult>> runAsync
        )
        {
            Session = session;
            GetSceneName = getSceneName;
            RunAsync = runAsync;
        }
    }
}
