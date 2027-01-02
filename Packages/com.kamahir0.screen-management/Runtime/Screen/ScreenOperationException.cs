#nullable enable
using System;

namespace Lilja.ScreenManagement
{
    /// <summary> 今は受け付けられない操作の例外。別の操作の途中、背後や閉じた Session への操作など </summary>
    public sealed class ScreenOperationException : InvalidOperationException
    {
        public ScreenOperationException(string message)
            : base("[Lilja.ScreenManagement] " + message) { }
    }
}
