using System;

namespace Lilja.ScreenManagement
{
    /// <summary> Session の中で Screen を出す場所。持ち主と番号だけを持つ値で、操作は持ち主が行う </summary>
    public readonly struct SessionLayer : IEquatable<SessionLayer>
    {
        /// <summary> 今ある Layer を指しているか。default と、閉じた Session の Layer は false </summary>
        // 経緯: session-operations / テスト: Layer_value_becomes_invalid_when_session_closes
        public bool IsValid => Session != null && Session.Core.State != SessionState.Closed;

        /// <summary> この Layer を持つ Session。どの Layer も指していなければ null </summary>
        public SessionBase Session { get; }

        /// <summary> 奥から数えた番号。0 が一番奥 </summary>
        public int Index { get; }

        /// <summary> 出ている Screen。出ていなければ null </summary>
        public ScreenBase Current => Session?.Core.Layers[Index].Screen?.Owner;

        internal SessionLayer(SessionBase session, int index)
        {
            Session = session;
            Index = index;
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
            return screen.AssignTo(Slot, args, disposePrevious);
        }

        public override string ToString() =>
            Session != null ? $"{Session.Label} の Layer {Index}" : "（どの Layer も指していない）";

        internal ScreenLayer Slot =>
            Session != null
                ? Session.Core.Layers[Index]
                : throw new ScreenOperationException(
                    "どの Layer も指していません。Session の AddLayer で足した Layer を使ってください。"
                );

        #region IEquatable

        public bool Equals(SessionLayer other) =>
            ReferenceEquals(Session, other.Session) && Index == other.Index;

        public override bool Equals(object obj) => obj is SessionLayer other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Session, Index);

        public static bool operator ==(SessionLayer left, SessionLayer right) => left.Equals(right);

        public static bool operator !=(SessionLayer left, SessionLayer right) =>
            !left.Equals(right);

        #endregion
    }
}
