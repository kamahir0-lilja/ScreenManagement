#nullable enable
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Lilja.ScreenManagement
{
    /// <summary> 一番下の Session（ルート）を呼ぶ入口。アプリの起動の所から呼ぶ </summary>
    /// <remarks> 同時に走らせるルートは1つにする。2つでは、描画の順とアクティブなシーンが重なる </remarks>
    public static class SessionRoot
    {
        /// <summary> Session をルートとして呼び、閉じるまで待って、結果を受け取る </summary>
        /// <param name="session">ルートにする Session。使い捨てなので、呼ぶたびに作る</param>
        /// <param name="args">引数</param>
        /// <param name="options">設定。null なら既定（演出なし、Resources から読み込む）</param>
        /// <param name="cancellationToken">キャンセルすると、スタックの全部の Session が閉じる</param>
        public static UniTask<TResult> RunAsync<TArgs, TResult>(
            Session<TArgs, TResult> session,
            TArgs args = default!,
            SessionOptions? options = null,
            CancellationToken cancellationToken = default
        ) => RunAsync(new SessionContext(options), session?.Bind(args), cancellationToken);

        // テストは、コンテキストの状態を外から読むために、ここから呼ぶ
        internal static UniTask<TResult> RunAsync<TResult>(
            SessionContext context,
            SessionCall<TResult>? call,
            CancellationToken cancellationToken
        ) => SessionProcedures.RunRootAsync(context, call, cancellationToken);
    }
}
