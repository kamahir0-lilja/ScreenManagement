namespace Lilja.ScreenManagement
{
    /// <summary>
    /// Session を呼べるもの。Session と Screen が当たる。一番下の Session は、<see cref="SessionRoot"/> で呼ぶ。
    /// 誰が呼んだかを基盤が知るために、呼ぶときに自分自身を渡す。
    /// </summary>
    public interface ISessionCaller { }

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
