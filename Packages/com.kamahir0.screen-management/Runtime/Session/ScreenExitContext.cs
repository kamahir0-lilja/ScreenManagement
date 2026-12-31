namespace Lilja.ScreenManagement
{
    /// <summary>
    /// 退場のときに渡される情報。
    /// </summary>
    public readonly struct ScreenExitContext
    {
        internal ScreenExitContext(ScreenExitReason reason)
        {
            Reason = reason;
        }

        /// <summary>
        /// 退場が届いた理由。
        /// </summary>
        public ScreenExitReason Reason { get; }
    }
}
