namespace Lilja.ScreenManagement
{
    /// <summary>
    /// Screen に入場が届いた理由。
    /// </summary>
    public enum ScreenEnterReason
    {
        /// <summary>
        /// Layer に出された。
        /// </summary>
        Opened,

        /// <summary>
        /// 上に呼ばれていた Session が閉じ、載っている Session が先頭に戻った。
        /// </summary>
        Resumed,
    }
}
