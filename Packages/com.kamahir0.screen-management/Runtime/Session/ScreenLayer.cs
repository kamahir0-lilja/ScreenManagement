namespace Lilja.ScreenManagement
{
    /// <summary> Layer の実体。利用者には、値の <see cref="SessionLayer"/> として見せる </summary>
    internal sealed class ScreenLayer
    {
        public SessionCore Session { get; }

        /// <summary> 奥から数えた番号 </summary>
        public int Index { get; }

        /// <summary> 出ている Screen。無ければ null </summary>
        public ScreenCore Screen { get; set; }

        public SessionLayer Value => new(Session.Owner, Index);

        public ScreenLayer(SessionCore session, int index)
        {
            Session = session;
            Index = index;
        }
    }
}
