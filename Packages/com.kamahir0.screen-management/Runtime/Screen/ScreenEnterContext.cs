#nullable enable
namespace Lilja.ScreenManagement
{
    /// <summary> 入場のときに渡される情報 </summary>
    public readonly struct ScreenEnterContext
    {
        /// <summary> 入場が届いた理由 </summary>
        public ScreenEnterReason Reason { get; }

        /// <summary> 背後にいる間に、インスタンスが再生成されたか </summary>
        public bool IsReloaded { get; }

        internal ScreenEnterContext(ScreenEnterReason reason, bool isReloaded)
        {
            Reason = reason;
            IsReloaded = isReloaded;
        }
    }
}
