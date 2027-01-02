#nullable enable
using System;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Lilja.ScreenManagement
{
    /// <summary> 呼んで結果を待つ単位。シーンを1つ持ち、Layer に Screen を並べる </summary>
    /// <remarks> 使い捨て。同じ実体を2回呼ぶことはできない </remarks>
    /// <typeparam name="TArgs">引数の型。要らなければ <see cref="ValueTuple"/></typeparam>
    /// <typeparam name="TResult">結果の型。要らなければ <see cref="Session{TArgs}"/></typeparam>
    public abstract class Session<TArgs, TResult> : SessionBase
    {
        /// <summary> シーンの名前。最初に1回だけ呼ばれる。null なら空のシーンを作る </summary>
        protected virtual string? GetSceneName(TArgs args) => null;

        /// <summary> Session の中身。戻り値が結果になり、終わると閉じる </summary>
        /// <param name="args">呼ぶときに渡された引数</param>
        /// <param name="cancellationToken">この Session が閉じ始めるとキャンセルされる</param>
        protected abstract UniTask<TResult> RunAsync(
            TArgs args,
            CancellationToken cancellationToken
        );

        internal SessionCall<TResult> Bind(TArgs args) =>
            new(Core, () => GetSceneName(args), token => RunAsync(args, token));
    }

    /// <summary> 結果を返さない Session </summary>
    /// <typeparam name="TArgs">引数の型。要らなければ <see cref="ValueTuple"/></typeparam>
    public abstract class Session<TArgs> : SessionBase
    {
        /// <inheritdoc cref="Session{TArgs, TResult}.GetSceneName"/>
        protected virtual string? GetSceneName(TArgs args) => null;

        /// <summary> Session の中身。終わると閉じる </summary>
        /// <param name="args">呼ぶときに渡された引数</param>
        /// <param name="cancellationToken">この Session が閉じ始めるとキャンセルされる</param>
        protected abstract UniTask RunAsync(TArgs args, CancellationToken cancellationToken);

        internal SessionCall<ValueTuple> Bind(TArgs args) =>
            new(
                Core,
                () => GetSceneName(args),
                async token =>
                {
                    await RunAsync(args, token);
                    return default;
                }
            );
    }
}
