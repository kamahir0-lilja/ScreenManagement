namespace Lilja.ScreenManagement
{
    /// <summary>
    /// Session を呼んだときの、下にある Session（そのシーンと、中の Screen のプレハブから生成した物）の扱い。呼ばれる側が選ぶ。
    /// </summary>
    public enum BelowMode
    {
        /// <summary>
        /// 下を止める（シーンのルートを非アクティブにする）。閉じたときに元に戻す。既定。
        /// </summary>
        Deactivate,

        /// <summary>
        /// 下を降ろす（シーンごと破棄する）。閉じたときに作り直す。メモリを空けたいときに選ぶ。
        /// </summary>
        Unload,

        /// <summary>
        /// 下をそのまま動かし続ける。
        /// </summary>
        KeepActive,
    }
}
