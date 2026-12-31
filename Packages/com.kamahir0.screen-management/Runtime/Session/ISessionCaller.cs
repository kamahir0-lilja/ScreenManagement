namespace Lilja.ScreenManagement
{
    /// <summary>
    /// Session を呼べるもの。Session と Screen が当たる。一番下の Session は、<see cref="SessionRoot"/> で呼ぶ。
    /// 誰が呼んだかを基盤が知るために、呼ぶときに自分自身を渡す。
    /// </summary>
    public interface ISessionCaller { }
}
