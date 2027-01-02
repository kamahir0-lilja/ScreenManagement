#nullable enable
using System;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Lilja.ScreenManagement
{
    /// <summary> 呼んで結果を待つ単位。シーンを1つ持ち、その手前に Screen を重ねる。<see cref="Complete"/> で閉じる </summary>
    /// <remarks> 使い捨て。同じ実体を2回呼ぶことはできない </remarks>
    /// <typeparam name="TArgs">引数の型。要らなければ <see cref="ValueTuple"/></typeparam>
    /// <typeparam name="TResult">結果の型。要らなければ <see cref="Session{TArgs}"/></typeparam>
    public abstract class Session<TArgs, TResult> : SessionBase
    {
        private readonly UniTaskCompletionSource<TResult> _completion = new();

        /// <summary> 初期化。最初に1回だけ呼ばれる。シーンはまだ無い。引数を、自分の状態にする </summary>
        /// <param name="args">呼ぶときに渡された引数</param>
        /// <param name="cancellationToken">この Session が閉じ始めるとキャンセルされる</param>
        protected virtual UniTask InitializeAsync(
            TArgs args,
            CancellationToken cancellationToken
        ) => UniTask.CompletedTask;

        /// <summary> シーンの名前。初期化の後に1回だけ呼ばれる。null なら空のシーンを作る </summary>
        protected virtual string? GetSceneName(TArgs args) => null;

        /// <summary> 結果を返して、閉じる。最初の1回だけが有効 </summary>
        /// <remarks> 操作の途中や、背後にいる間に呼ぶと、操作が終わり、最前面に戻ってから閉じる </remarks>
        protected void Complete(TResult result) => _completion.TrySetResult(result);

        /// <summary> 失敗で閉じる。呼んだ側に、例外が届く。<see cref="Complete"/> と合わせて、最初の1回だけが有効 </summary>
        protected void Fail(Exception exception)
        {
            ArgumentNullException.ThrowIfNull(exception);
            _completion.TrySetException(exception);
        }

        internal SessionCall<TResult> Bind(TArgs args) =>
            new(Core, token => InitializeAsync(args, token), () => GetSceneName(args), _completion);
    }

    /// <summary> 結果を返さない Session </summary>
    /// <typeparam name="TArgs">引数の型。要らなければ <see cref="ValueTuple"/></typeparam>
    public abstract class Session<TArgs> : Session<TArgs, ValueTuple>
    {
        /// <summary> 閉じる。呼んだ側が再開する </summary>
        protected void Complete() => Complete(default);
    }
}
