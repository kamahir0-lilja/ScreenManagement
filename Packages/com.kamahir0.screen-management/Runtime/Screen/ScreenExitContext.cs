#nullable enable
namespace Lilja.ScreenManagement
{
    /// <summary> 退場のときに渡される情報 </summary>
    public readonly struct ScreenExitContext
    {
        /// <summary> 退場が届いた理由 </summary>
        public ScreenExitReason Reason { get; }

        internal ScreenExitContext(ScreenExitReason reason)
        {
            Reason = reason;
        }
    }
}
