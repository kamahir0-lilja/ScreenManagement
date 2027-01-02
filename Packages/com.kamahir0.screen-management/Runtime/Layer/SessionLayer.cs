#nullable enable
using System;

namespace Lilja.ScreenManagement
{
    /// <summary> 重なりの1段。Screen を1つ載せる。Session が足し、出す、閉じる操作も、その Session が行う </summary>
    public sealed class SessionLayer
    {
        /// <summary> 出ている Screen。出ていなければ null </summary>
        public ScreenBase? Current => Screen?.Owner;

        /// <summary> スタック全体で、奥から数えた番号。描画の順は、これで決まる </summary>
        internal int Number { get; }

        internal ScreenCore? Screen { get; set; }

        internal SessionLayer(int number)
        {
            Number = number;
        }

        /// <summary> この Layer に Screen を出す割り当て。Session の ShowAsync に渡す </summary>
        /// <param name="screen">出す Screen。もうこの Layer に出ていれば、そのまま残る</param>
        /// <param name="args">Screen の引数。もう出ていれば、使わない</param>
        public ScreenAssignment With<TArgs, TResult>(
            Screen<TArgs, TResult> screen,
            TArgs args = default!
        )
        {
            ArgumentNullException.ThrowIfNull(screen);
            return screen.AssignTo(this, args);
        }
    }
}
