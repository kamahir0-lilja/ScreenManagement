using System;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Lilja.ScreenManagement
{
    /// <summary>
    /// Session の中の、Screen の置き場を指す値。持ち主の Session と、奥から数えた番号だけを持つ。
    /// Layer を足した順が、奥から手前の順になる。1つの Layer に載る Screen は1つ。
    /// </summary>
    /// <remarks>
    /// 値そのものは変わらない。Screen を出す、閉じるといった操作は、Session のメソッドで行う。
    /// 外へ渡しても、渡された側は中身を動かせない。
    /// </remarks>
    public readonly struct SessionLayer : IEquatable<SessionLayer>
    {
        internal SessionLayer(SessionBase owner, int index)
        {
            _owner = owner;
            Index = index;
        }

        /// <summary>
        /// 今ある Layer を指しているかどうか。<c>default</c> は、どの Layer も指さない。
        /// 持ち主の Session が閉じた後は、false になる。
        /// </summary>
        // 持ち主が閉じたことを、値から分かるようにする。外すと、値を持ち続けた側が、閉じた Session の Layer を、空いている Layer と見分けられない
        // 経緯: session-operations / テスト: Layer_value_becomes_invalid_when_session_closes
        public bool IsValid => _owner != null && _owner.State != SessionState.Closed;

        /// <summary>
        /// この Layer を持つ Session。どの Layer も指していなければ null。
        /// </summary>
        public ISession Session => _owner;

        /// <summary>
        /// Session の中での順番。0 が一番奥。
        /// </summary>
        public int Index { get; }

        /// <summary>
        /// 今載っている Screen。載っていなければ null。
        /// </summary>
        public IScreen Current => _owner?.LayerList[Index].CurrentScreen;

        /// <summary>
        /// 「この Layer に、この Screen を出す」という割り当てを作る。Session の <c>ShowAsync</c> に渡す。
        /// 割り当てを作るだけで、何も動かさない。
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
                Slot,
                screen,
                cancellationToken => screen.InvokeInitializeAsync(args, cancellationToken),
                disposePrevious
            );
        }

        internal SessionBase Owner => _owner;

        /// <summary>
        /// この値が指す、Session の中の置き場。
        /// </summary>
        internal ScreenLayer Slot =>
            _owner != null
                ? _owner.LayerList[Index]
                : throw new ScreenOperationException(
                    "どの Layer も指していません。Session の AddLayer で足した Layer を使ってください。"
                );

        #region IEquatable

        public bool Equals(SessionLayer other)
        {
            return ReferenceEquals(_owner, other._owner) && Index == other.Index;
        }

        public override bool Equals(object obj)
        {
            return obj is SessionLayer other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(_owner, Index);
        }

        public static bool operator ==(SessionLayer left, SessionLayer right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(SessionLayer left, SessionLayer right)
        {
            return !left.Equals(right);
        }

        #endregion

        public override string ToString()
        {
            return _owner != null ? $"{_owner.GetType().Name} の Layer {Index}" : "（どの Layer も指していない）";
        }

        private readonly SessionBase _owner;
    }
}
