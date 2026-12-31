using System.Threading;
using Cysharp.Threading.Tasks;

namespace Lilja.ScreenManagement
{
    /// <summary> プレハブのアセットの読み込み方 </summary>
    /// <remarks> 参照は数えなくてよい。同じキーは、使われている間に1回だけ読み込みを頼まれる </remarks>
    public interface IPrefabProvider
    {
        /// <summary> プレハブを読み込む。失敗したら、片付けてから例外を投げる。キャンセルはされない </summary>
        UniTask<LoadedPrefab> LoadAsync(string key, CancellationToken cancellationToken);
    }
}
