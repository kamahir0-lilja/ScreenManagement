using System;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Lilja.ScreenManagement
{
    /// <summary>
    /// 一番下の Session（ルート）を呼ぶ入口。アプリの起動の所から呼ぶ。
    /// 呼ぶたびに、新しいコンテキスト（Session を積む場所）を作り、ルートが閉じたら捨てる。
    /// ルートより上の Session は、先頭の Session か、その Screen を、呼ぶ側として渡して呼ぶ。
    /// </summary>
    /// <remarks>
    /// static な状態は持たない。同時に走らせるルートは、1つにすること。2つ走らせると、描画の順とアクティブなシーンが重なる。
    /// </remarks>
    public static class SessionRoot
    {
        /// <summary>
        /// Session をルートとして呼び、結果を待つ。
        /// </summary>
        /// <param name="session">ルートにする Session。使い捨てなので、呼ぶたびに新しく作る</param>
        /// <param name="args">引数</param>
        /// <param name="options">設定。null なら既定（演出なし、Resources から読む）</param>
        /// <param name="cancellationToken">キャンセルすると、ルートと、その上に呼ばれた Session が全部閉じる</param>
        public static UniTask<TResult> RunAsync<TArgs, TResult>(
            SessionBase<TArgs, TResult> session,
            TArgs args = default,
            SessionOptions options = null,
            CancellationToken cancellationToken = default
        )
        {
            return RunAsync(SessionContext.Create(options), session, args, cancellationToken);
        }

        /// <summary>
        /// 結果を持たない Session をルートとして呼び、閉じるのを待つ。
        /// </summary>
        public static UniTask RunAsync<TArgs>(
            Session<TArgs> session,
            TArgs args = default,
            SessionOptions options = null,
            CancellationToken cancellationToken = default
        )
        {
            return RunAsync(
                    SessionContext.Create(options),
                    (SessionBase<TArgs, ValueTuple>)session,
                    args,
                    cancellationToken
                )
                .AsUniTask();
        }

        /// <summary>
        /// Screen を単独で、ルートとして呼び、結果を待つ。Screen を1つだけ出す Session に包んで呼ぶ。
        /// </summary>
        public static UniTask<TResult> RunAsync<TArgs, TResult>(
            Screen<TArgs, TResult> screen,
            TArgs args = default,
            SessionOptions options = null,
            CancellationToken cancellationToken = default
        )
        {
            // 呼べないときの例外は、呼んだ時点では投げず、待ったときに届ける（Session を渡す入口と、そろえる）
            if (screen == null)
            {
                return UniTask.FromException<TResult>(new ArgumentNullException(nameof(screen)));
            }

            return RunAsync(
                SessionContext.Create(options),
                new SingleScreenSession<TArgs, TResult>(screen),
                args,
                cancellationToken
            );
        }

        /// <summary>
        /// 結果を持たない Screen を単独で、ルートとして呼び、閉じるのを待つ。
        /// </summary>
        public static UniTask RunAsync<TArgs>(
            Screen<TArgs> screen,
            TArgs args = default,
            SessionOptions options = null,
            CancellationToken cancellationToken = default
        )
        {
            return RunAsync((Screen<TArgs, ValueTuple>)screen, args, options, cancellationToken).AsUniTask();
        }

        /// <summary>
        /// 用意済みのコンテキストで、ルートを呼ぶ。テストが、コンテキストの状態を外から読むために使う。
        /// </summary>
        internal static UniTask<TResult> RunAsync<TArgs, TResult>(
            SessionContext context,
            SessionBase<TArgs, TResult> session,
            TArgs args,
            CancellationToken cancellationToken
        )
        {
            return SessionProcedures.RunRootAsync(session, context, args, cancellationToken);
        }

        /// <inheritdoc cref="RunAsync{TArgs, TResult}(SessionContext, SessionBase{TArgs, TResult}, TArgs, CancellationToken)"/>
        internal static UniTask<TResult> RunAsync<TArgs, TResult>(
            SessionContext context,
            Screen<TArgs, TResult> screen,
            TArgs args,
            CancellationToken cancellationToken
        )
        {
            if (screen == null)
            {
                return UniTask.FromException<TResult>(new ArgumentNullException(nameof(screen)));
            }

            return RunAsync(context, new SingleScreenSession<TArgs, TResult>(screen), args, cancellationToken);
        }
    }
}
