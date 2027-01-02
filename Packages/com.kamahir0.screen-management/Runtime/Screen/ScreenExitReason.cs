#nullable enable
namespace Lilja.ScreenManagement
{
    /// <summary> 退場が届いた理由 </summary>
    public enum ScreenExitReason
    {
        /// <summary> Layer から閉じる </summary>
        Closed,

        /// <summary> Session が背後に回る </summary>
        Paused,
    }
}
