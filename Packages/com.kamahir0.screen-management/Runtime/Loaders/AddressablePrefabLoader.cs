#if LILJA_SCREEN_MANAGEMENT_ADDRESSABLES_SUPPORT
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace Lilja.ScreenManagement
{
    /// <summary> Addressables から読み込む、プレハブのローダー </summary>
    public sealed class AddressablePrefabLoader : IPrefabLoader
    {
        public async UniTask<PrefabHandle> LoadAsync(
            string key,
            CancellationToken cancellationToken
        )
        {
            var handle = Addressables.LoadAssetAsync<GameObject>(key);
            try
            {
                var prefab = await handle.WithCancellation(cancellationToken);
                return new PrefabHandle(prefab, () => ReleaseHandle(handle));
            }
            catch
            {
                // 待つのをやめても、読み込みは止まらない。ハンドルを解放しないと、アセットが残る
                // 経緯: prefab-provider-lease / テスト: Canceled_load_does_not_leave_a_handle
                ReleaseHandle(handle);
                throw;
            }
        }

        private static void ReleaseHandle(AsyncOperationHandle<GameObject> handle)
        {
            if (handle.IsValid())
            {
                Addressables.Release(handle);
            }
        }
    }
}
#endif
