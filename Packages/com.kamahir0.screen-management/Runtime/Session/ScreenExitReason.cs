namespace Lilja.ScreenManagement
{
    /// <summary>
    /// Screen に退場が届いた理由。
    /// </summary>
    public enum ScreenExitReason
    {
        /// <summary>
        /// Layer から閉じられる。
        /// </summary>
        Closed,

        /// <summary>
        /// 上に Session が呼ばれ、載っている Session が覆われる。
        /// </summary>
        Paused,
    }
}
