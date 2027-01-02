#nullable enable
using System;

namespace Lilja.ScreenManagement
{
    /// <summary> 重なりの位置。奥から何段目か、だけを表す値。取っても、何も増えない </summary>
    /// <remarks> Session の NextLayer で取り、その手前の段は <see cref="Next"/> でたどる </remarks>
    public readonly record struct Layer
    {
        /// <summary> 1つ手前の段 </summary>
        public Layer Next => new(Number + 1);

        /// <summary> スタック全体で、奥から数えた番号。一番奥は 0。描画の順は、これで決まる </summary>
        internal int Number { get; }

        internal Layer(int number)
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

        // 自動で作られる物は、Next の中の Next も文字にしようとして、止まらない。番号は利用者に見せないので、型の名前だけにする
        public override string ToString() => nameof(Layer);
    }
}
