#nullable enable
namespace Lilja.ScreenManagement
{
    /// <summary> 入場が届いた理由 </summary>
    public enum EnterReason
    {
        /// <summary> 出た。Session なら呼ばれた、Screen なら Layer に出た </summary>
        Opened,

        /// <summary> Session が最前面に戻った </summary>
        Resumed,
    }
}
