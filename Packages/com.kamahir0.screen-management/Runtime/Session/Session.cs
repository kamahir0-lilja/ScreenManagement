using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace Lilja.ScreenManagement
{
    /// <summary>
    /// 呼んで結果を待つ単位。中身（どの Layer に、どの Screen を、いつ出すか。何を結果にするか）を <see cref="RunAsync"/> に書く。
    /// </summary>
    /// <typeparam name="TArgs">引数の型。要らなければ <see cref="ValueTuple"/></typeparam>
    /// <typeparam name="TResult">結果の型。要らなければ <see cref="Session{TArgs}"/> を使う</typeparam>
    public abstract class Session<TArgs, TResult> : SessionBase<TArgs, TResult>
    {
        /// <summary>
        /// Session の中身。戻り値が、この Session の結果になる。
        /// 待つ処理には、渡されたトークンを渡す。Session が閉じられると、キャンセルされる。
        /// </summary>
        /// <param name="args">呼ぶときに渡された引数</param>
        /// <param name="cancellationToken">この Session が閉じ始めるとキャンセルされるトークン</param>
        protected abstract UniTask<TResult> RunAsync(TArgs args, CancellationToken cancellationToken);

        internal sealed override UniTask<TResult> InvokeRunAsync(
            TArgs args,
            CancellationToken cancellationToken
        )
        {
            return RunAsync(args, cancellationToken);
        }
    }

    /// <summary>
    /// 結果を返さない Session。<see cref="RunAsync"/> が終わると、閉じる。
    /// </summary>
    /// <typeparam name="TArgs">引数の型。要らなければ <see cref="ValueTuple"/></typeparam>
    public abstract class Session<TArgs> : SessionBase<TArgs, ValueTuple>
    {
        /// <summary>
        /// Session の中身。終わると、この Session が閉じる。
        /// 待つ処理には、渡されたトークンを渡す。Session が閉じられると、キャンセルされる。
        /// </summary>
        /// <param name="args">呼ぶときに渡された引数</param>
        /// <param name="cancellationToken">この Session が閉じ始めるとキャンセルされるトークン</param>
        protected abstract UniTask RunAsync(TArgs args, CancellationToken cancellationToken);

        /// <summary>
        /// この Session を呼び、閉じるのを待つ。同じ実体を2回呼ぶことはできない。
        /// </summary>
        /// <param name="caller">呼ぶ側。Session か Screen。その中からは <c>this</c> を渡す。一番下の Session は、<see cref="SessionRoot"/> で呼ぶ</param>
        /// <param name="args">引数</param>
        /// <param name="cancellationToken">キャンセルすると、この Session と、その上に呼ばれた Session が閉じる</param>
        public new UniTask CallAsync(
            ISessionCaller caller,
            TArgs args = default,
            CancellationToken cancellationToken = default
        )
        {
            return base.CallAsync(caller, args, cancellationToken).AsUniTask();
        }

        internal sealed override async UniTask<ValueTuple> InvokeRunAsync(
            TArgs args,
            CancellationToken cancellationToken
        )
        {
            await RunAsync(args, cancellationToken);
            return default;
        }
    }
}
