#nullable enable
namespace Lilja.ScreenManagement
{
    /// <summary> Session が、呼ばれてから閉じるまでのどこにいるか </summary>
    internal enum SessionState
    {
        Created,
        Opening,
        Running,
        Closing,
        Closed,
    }
}
