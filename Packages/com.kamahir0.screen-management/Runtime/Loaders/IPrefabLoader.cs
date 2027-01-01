using System.Threading;
using Cysharp.Threading.Tasks;

namespace Lilja.ScreenManagement
{
    /// <summary> プレハブのアセットを読み込むローダー </summary>
    /// <remarks> 参照は数えなくてよい。同じキーは、使われている間に1回だけ読み込みを頼まれる。頼まれるたびに、新しい <see cref="PrefabHandle"/> を返す。前に返した物は、使われなくなると Dispose されるので、使い回すと、読み込めなかったとして扱う </remarks>
    public interface IPrefabLoader
    {
        /// <summary> プレハブを読み込む。失敗したら、片付けてから例外を投げる。キャンセルはされない </summary>
        UniTask<PrefabHandle> LoadAsync(string key, CancellationToken cancellationToken);
    }
}
