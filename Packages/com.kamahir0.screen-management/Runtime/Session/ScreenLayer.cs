using System;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Lilja.ScreenManagement
{
    /// <summary>
    /// Session の中の、Screen の置き場。1つの Layer に載る Screen は1つ。
    /// Layer を足した順が、奥から手前の順になる。
    /// </summary>
    public sealed class ScreenLayer
    {
        internal ScreenLayer(SessionBase owner, int index)
        {
            Owner = owner;
            Index = index;
        }

        /// <summary>
        /// この Layer を持つ Session。
        /// </summary>
        public ISession Session => Owner;

        /// <summary>
        /// Session の中での順番。0 が一番奥。
        /// </summary>
        public int Index { get; }

        /// <summary>
        /// 今載っている Screen。載っていなければ null。
        /// </summary>
        public IScreen Current => CurrentScreen;

        /// <summary>
        /// まとめて出すための割り当てを作る。<see cref="SessionBase.ShowAsync(ScreenAssignment[])"/> に渡す。
        /// </summary>
        /// <param name="screen">出す Screen</param>
        /// <param name="args">Screen に渡す引数。初期化は最初の1回だけ行われ、2回目以降に出すときの引数は使われない</param>
        /// <param name="disposePrevious">この Layer に載っていた Screen を破棄するか。false なら、閉じるだけで残す</param>
        public ScreenAssignment With<TArgs, TResult>(
            Screen<TArgs, TResult> screen,
            TArgs args = default,
            bool disposePrevious = true
        )
        {
            if (screen == null)
            {
                throw new ArgumentNullException(nameof(screen));
            }

            return new ScreenAssignment(
                this,
                screen,
                cancellationToken => screen.InvokeInitializeAsync(args, cancellationToken),
                disposePrevious
            );
        }

        /// <summary>
        /// この Layer に Screen を出す。すでに別の Screen が載っていれば、それを閉じてから出す（入れ替え）。
        /// 入場が終わると返る。
        /// </summary>
        /// <param name="screen">出す Screen</param>
        /// <param name="args">Screen に渡す引数。初期化は最初の1回だけ行われる</param>
        /// <param name="transition">出す前に画面を覆う演出。null なら覆わない</param>
        /// <param name="disposePrevious">載っていた Screen を破棄するか。false なら、閉じるだけで残す</param>
        public UniTask ShowAsync<TArgs, TResult>(
            Screen<TArgs, TResult> screen,
            TArgs args = default,
            ITransition transition = null,
            bool disposePrevious = true
        )
        {
            return SessionProcedures.ShowAsync(
                Owner,
                new[] { With(screen, args, disposePrevious) },
                transition
            );
        }

        /// <summary>
        /// この Layer に Screen を出し、Screen が結果を返すのを待ち、閉じて破棄してから、結果を返す。
        /// </summary>
        /// <param name="screen">出す Screen</param>
        /// <param name="args">Screen に渡す引数</param>
        /// <param name="cancellationToken">待つのをやめるためのトークン</param>
        public async UniTask<TResult> CallAsync<TArgs, TResult>(
            Screen<TArgs, TResult> screen,
            TArgs args = default,
            CancellationToken cancellationToken = default
        )
        {
            await ShowAsync(screen, args);
            try
            {
                return await screen.WaitForResultAsync(cancellationToken);
            }
            finally
            {
                await SessionProcedures.CloseScreenIfShownAsync(this, screen);
            }
        }

        /// <summary>
        /// 今載っている Screen を閉じる。載っていなければ何もしない。
        /// </summary>
        /// <param name="dispose">閉じた Screen を破棄するか。false なら、閉じるだけで残し、後でもう一度出せる</param>
        public UniTask CloseAsync(bool dispose = true)
        {
            return SessionProcedures.CloseLayerAsync(this, dispose);
        }

        internal SessionBase Owner { get; }

        internal ScreenBase CurrentScreen { get; set; }
    }

    /// <summary>
    /// 「どの Layer に、どの Screen を出すか」の1件分。<see cref="ScreenLayer.With{TArgs, TResult}"/> で作る。
    /// </summary>
    public readonly struct ScreenAssignment
    {
        internal ScreenAssignment(
            ScreenLayer layer,
            ScreenBase screen,
            Func<CancellationToken, UniTask> initialize,
            bool disposePrevious
        )
        {
            Layer = layer;
            Screen = screen;
            Initialize = initialize;
            DisposePrevious = disposePrevious;
        }

        internal ScreenLayer Layer { get; }

        internal ScreenBase Screen { get; }

        internal Func<CancellationToken, UniTask> Initialize { get; }

        internal bool DisposePrevious { get; }
    }
}
