using System;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Lilja.ScreenManagement
{
    /// <summary>
    /// 「どの Layer に、どの Screen を出すか」の1件分。<see cref="SessionLayer.With{TArgs, TResult}"/> で作る。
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
