namespace Lilja.ScreenManagement
{
    /// <summary>
    /// 入場のときに渡される情報。
    /// </summary>
    public readonly struct ScreenEnterContext
    {
        internal ScreenEnterContext(ScreenEnterReason reason, bool isReloaded)
        {
            Reason = reason;
            IsReloaded = isReloaded;
        }

        /// <summary>
        /// 入場が届いた理由。
        /// </summary>
        public ScreenEnterReason Reason { get; }

        /// <summary>
        /// 覆われている間に降ろされ、作り直されたかどうか。<see cref="ScreenEnterReason.Resumed"/> のときだけ true になりうる。
        /// </summary>
        public bool IsReloaded { get; }
    }
}
