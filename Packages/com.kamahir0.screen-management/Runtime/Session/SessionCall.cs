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

        public Func<CancellationToken, UniTask> InitializeAsync { get; }

        public Func<string?> GetSceneName { get; }

        /// <summary> 終わり方。結果、失敗、キャンセルのうち、最初に来た1つだけが入る </summary>
        public UniTaskCompletionSource<TResult> Completion { get; }

        /// <summary> 終わり方が決まったか。まだ閉じていないこともある </summary>
        public bool IsCompleted => Completion.Task.Status.IsCompleted();

        public SessionCall(
            SessionCore session,
            Func<CancellationToken, UniTask> initializeAsync,
            Func<string?> getSceneName,
            UniTaskCompletionSource<TResult> completion
        )
        {
            Session = session;
            InitializeAsync = initializeAsync;
            GetSceneName = getSceneName;
            Completion = completion;
        }
    }
}
