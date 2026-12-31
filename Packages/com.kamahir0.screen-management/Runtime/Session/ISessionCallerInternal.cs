namespace Lilja.ScreenManagement
{
    /// <summary>
    /// 呼び出し元から、属しているコンテキストと Session を取り出す。
    /// </summary>
    internal interface ISessionCallerInternal : ISessionCaller
    {
        /// <summary> 属しているコンテキスト。まだ属していなければ null </summary>
        SessionContext CallerContext { get; }

        /// <summary> 呼び出し元の Session。まだ属していなければ null </summary>
        SessionBase CallerSession { get; }

        /// <summary> 呼び出し元が Screen のとき、その Screen </summary>
        ScreenBase CallerScreen { get; }
    }
}
