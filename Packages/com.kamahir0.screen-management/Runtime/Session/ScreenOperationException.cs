using System;

namespace Lilja.ScreenManagement
{
    /// <summary>
    /// 今は受け付けられない操作をしたときの例外。
    /// 別の操作の途中、覆われている Session への操作、閉じた Session への操作などで投げられる。
    /// </summary>
    public sealed class ScreenOperationException : InvalidOperationException
    {
        /// <summary>
        /// 新しい <see cref="ScreenOperationException"/> を作る。
        /// </summary>
        /// <param name="message">受け付けられない理由</param>
        public ScreenOperationException(string message)
            : base("[Lilja.ScreenManagement] " + message) { }
    }
}
