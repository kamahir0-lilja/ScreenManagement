#nullable enable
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
                // cancelImmediately を付けないと、UniTask は、待つのをやめた部品を、この読み込みにつないだまま使い回す。
                // 次に頼まれた別のキーの読み込みが、このキーのプレハブで終わってしまう
                // 経緯: remove-prefab-refcount / テスト: Load_after_canceled_load_returns_its_own_prefab
                var prefab = await handle.WithCancellation(
                    cancellationToken,
                    cancelImmediately: true
                );
                return new PrefabHandle(prefab, () => ReleaseHandle(handle));
            }
            catch
            {
                // 別のスレッドでキャンセルされると、ここへはそのスレッドで来る
                // 経緯: remove-prefab-refcount / テスト: Load_canceled_from_another_thread_ends_on_main_thread
                await UniTask.SwitchToMainThread(CancellationToken.None);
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
