#nullable enable
namespace Lilja.ScreenManagement
{
    /// <summary> Session を呼んだときの、背後の Session の扱い </summary>
    public enum BelowMode
    {
        /// <summary> シーンのルートを非アクティブにし、最前面に戻るときに戻す。既定 </summary>
        Deactivate,

        /// <summary> シーンとインスタンスを破棄し、最前面に戻るときに再生成する </summary>
        Unload,
    }
}
