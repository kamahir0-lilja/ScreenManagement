#nullable enable
namespace Lilja.ScreenManagement
{
    /// <summary> 退場のときに渡される情報 </summary>
    public readonly struct ExitContext
    {
        /// <summary> 退場が届いた理由 </summary>
        public ExitReason Reason { get; }

        internal ExitContext(ExitReason reason)
        {
            Reason = reason;
        }
    }
}
