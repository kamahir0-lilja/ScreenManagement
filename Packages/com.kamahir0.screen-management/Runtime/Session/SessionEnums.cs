namespace Lilja.ScreenManagement
{
    /// <summary>
    /// Session を呼んだときの、下にある Session のビューの扱い。呼ばれる側が選ぶ。
    /// </summary>
    public enum BelowMode
    {
        /// <summary>
        /// 下のビューを止める（非アクティブにする）。閉じたときに元に戻す。既定。
        /// </summary>
        Deactivate,

        /// <summary>
        /// 下のビューを降ろす（破棄する）。閉じたときに作り直す。メモリを空けたいときに選ぶ。
        /// </summary>
        Unload,

        /// <summary>
        /// 下のビューをそのまま動かし続ける。
        /// </summary>
        KeepActive,
    }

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

    /// <summary>
    /// 入場のときに渡される情報。
    /// </summary>
    public readonly struct ScreenEnterContext
    {
        internal ScreenEnterContext(ScreenEnterReason reason, bool isViewReloaded)
        {
            Reason = reason;
            IsViewReloaded = isViewReloaded;
        }

        /// <summary>
        /// 入場が届いた理由。
        /// </summary>
        public ScreenEnterReason Reason { get; }

        /// <summary>
        /// 覆われている間にビューが降ろされ、作り直されたかどうか。<see cref="ScreenEnterReason.Resumed"/> のときだけ true になりうる。
        /// </summary>
        public bool IsViewReloaded { get; }
    }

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
