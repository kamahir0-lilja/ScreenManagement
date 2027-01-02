#nullable enable
using System;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Lilja.ScreenManagement
{
    /// <summary> プレハブのアセットを読み込むローダー </summary>
    /// <remarks>
    /// Screen と先読みが、それぞれ読み込みを頼む。同じキーを、使われている間にも、読み込みの途中にも、重ねて頼まれる。
    /// <list type="bullet">
    /// <item> 頼まれるたびに、新しい <see cref="PrefabHandle"/> を返す。前に返した物を使い回すと、読み込めなかったとして扱う </item>
    /// <item> 1つが要らなくなっても、同じキーのほかの分のアセットは残す。使われている数を数えない仕組みで読むなら、読み込みの途中の分も入れて、ローダーが数える </item>
    /// <item> 使われているキーをもう一度頼まれたら、待たずに返す。待つと、先読みしても、Screen を出すときに待つ </item>
    /// </list>
    /// </remarks>
    public interface IPrefabLoader
    {
        /// <summary> プレハブを読み込む。失敗したら、片付けてから例外を投げる </summary>
        /// <remarks>
        /// キャンセルされたら、頼まれた1回分だけをやめて、<see cref="OperationCanceledException"/> を投げる。
        /// 最後まで読み込んで返してもよく、返した物はすぐに Dispose される。ただし、Screen を出す途中や、再生成の途中なら、返すまで Session が閉じ終わらない
        /// </remarks>
        UniTask<PrefabHandle> LoadAsync(string key, CancellationToken cancellationToken);
    }
}
