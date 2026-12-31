namespace Lilja.ScreenManagement
{
    /// <summary>
    /// Layer に出ている Screen。
    /// </summary>
    public interface IScreen
    {
        /// <summary>
        /// 載っている Layer。出ていなければ null。
        /// </summary>
        SessionLayer? Layer { get; }

        /// <summary>
        /// プレハブから生成した物があるかどうか。プレハブを持たない Screen と、降ろされている間は false。
        /// </summary>
        bool IsPrefabLoaded { get; }
    }
}
