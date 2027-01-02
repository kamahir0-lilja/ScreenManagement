#nullable enable
namespace Lilja.ScreenManagement
{
    /// <summary> 入場のときに渡される情報 </summary>
    public readonly struct EnterContext
    {
        /// <summary> 入場が届いた理由 </summary>
        public EnterReason Reason { get; }

        /// <summary> 背後にいる間に、自分のシーンやインスタンスが再生成されたか </summary>
        public bool IsReloaded { get; }

        internal EnterContext(EnterReason reason, bool isReloaded)
        {
            Reason = reason;
            IsReloaded = isReloaded;
        }
    }
}
