namespace Lilja.ScreenManagement
{
    /// <summary>
    /// 呼ばれている Session。
    /// </summary>
    public interface ISession
    {
        /// <summary>
        /// この Session が足した Layer。奥から手前の順。
        /// </summary>
        System.Collections.Generic.IReadOnlyList<SessionLayer> Layers { get; }

        /// <summary>
        /// 先頭の Session（覆われていない Session）かどうか。
        /// </summary>
        bool IsTop { get; }

        /// <summary>
        /// この Session のシーン。Screen のプレハブから生成した物も、ここに置かれる。
        /// シーンができる前と、上の Session の都合で降ろされている間は、無効な値になる。
        /// </summary>
        UnityEngine.SceneManagement.Scene Scene { get; }
    }
}
