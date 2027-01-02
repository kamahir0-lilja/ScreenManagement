#nullable enable
using System;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Lilja.ScreenManagement
{
    /// <summary> 「この Layer に、この Screen を出す」の1件分。<see cref="Layer.With{TArgs, TResult}"/> で作る </summary>
    public readonly struct ScreenAssignment
    {
        internal Layer Layer { get; }

        internal ScreenCore Screen { get; }

        internal Func<string?> GetPrefabKey { get; }

        internal Func<CancellationToken, UniTask> InitializeAsync { get; }

        internal ScreenAssignment(
            Layer layer,
            ScreenCore screen,
            Func<string?> getPrefabKey,
            Func<CancellationToken, UniTask> initializeAsync
        )
        {
            Layer = layer;
            Screen = screen;
            GetPrefabKey = getPrefabKey;
            InitializeAsync = initializeAsync;
        }
    }
}
