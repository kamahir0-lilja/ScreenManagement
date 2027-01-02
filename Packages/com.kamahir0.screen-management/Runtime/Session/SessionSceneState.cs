#nullable enable
namespace Lilja.ScreenManagement
{
    /// <summary> 上の Session の選び方で決まる、シーンの状態 </summary>
    internal enum SessionSceneState
    {
        /// <summary> 動いている。シーンができる前もここ </summary>
        Active,

        /// <summary> ルートを非アクティブにしてある </summary>
        Inactive,

        /// <summary> アンロードしてある </summary>
        Unloaded,
    }
}
