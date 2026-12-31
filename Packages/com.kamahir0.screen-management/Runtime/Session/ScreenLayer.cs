using System;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Lilja.ScreenManagement
{
    /// <summary>
    /// Session の中の置き場の実体。載っている Screen を持つ。外には <see cref="SessionLayer"/> として見せる。
    /// </summary>
    internal sealed class ScreenLayer
    {
        internal ScreenLayer(SessionBase owner, int index)
        {
            Owner = owner;
            Index = index;
        }

        internal SessionBase Owner { get; }

        internal int Index { get; }

        internal ScreenBase CurrentScreen { get; set; }

        internal SessionLayer Value => new SessionLayer(Owner, Index);
    }
}
