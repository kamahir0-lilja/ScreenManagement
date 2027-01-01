using System;

namespace Lilja.ScreenManagement
{
    /// <summary> 重なりの1段。Session のシーンか、Screen 1つが載る。操作は、持ち主の Session が行う </summary>
    public sealed class SessionLayer
    {
        /// <summary> まだ使えるか。持ち主の Session が閉じると false </summary>
        // 経緯: session-operations / テスト: Layer_becomes_invalid_when_session_closes
        public bool IsValid => Session.Core.State != SessionState.Closed;

        /// <summary> 持ち主の Session </summary>
        public SessionBase Session { get; }

        /// <summary> 出ている Screen。出ていなければ null </summary>
        public ScreenBase Current => Screen?.Owner;

        /// <summary> スタック全体で、奥から数えた番号。描画の順は、これで決まる </summary>
        internal int Number { get; }

        internal ScreenCore Screen { get; set; }

        internal SessionLayer(SessionBase session, int number)
        {
            Session = session;
            Number = number;
        }

        /// <summary> この Layer に Screen を出す割り当て。Session の ShowAsync に渡す </summary>
        /// <param name="screen">出す Screen</param>
        /// <param name="args">Screen の引数。初めて出すときだけ使う</param>
        /// <param name="disposePrevious">前からあった Screen を破棄するか。false なら、閉じて残す</param>
        public ScreenAssignment With<TArgs, TResult>(
            Screen<TArgs, TResult> screen,
            TArgs args = default,
            bool disposePrevious = true
        )
        {
            ArgumentNullException.ThrowIfNull(screen);
            return screen.AssignTo(this, args, disposePrevious);
        }
    }
}
