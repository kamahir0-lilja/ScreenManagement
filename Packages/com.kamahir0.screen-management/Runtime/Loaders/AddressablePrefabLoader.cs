#if LILJA_SCREEN_MANAGEMENT_ADDRESSABLES_SUPPORT
using System;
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
        public async UniTask<LoadedPrefab> LoadAsync(
            string key,
            CancellationToken cancellationToken
        )
        {
            var handle = Addressables.LoadAssetAsync<GameObject>(key);
            try
            {
                var prefab = await handle.WithCancellation(cancellationToken);
                return new LoadedPrefab(prefab, new HandleRelease(handle));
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

        private sealed class HandleRelease : IDisposable
        {
            private readonly AsyncOperationHandle<GameObject> _handle;
            private bool _isReleased;

            public HandleRelease(AsyncOperationHandle<GameObject> handle)
            {
                _handle = handle;
            }

            // 同じキーを読み込んだ側がほかにいると、解放した後もハンドルは有効なままなので、自分で覚える
            // 経緯: prefab-provider-lease / テスト: Load_holds_one_handle_and_release_gives_it_back_once
            public void Dispose()
            {
                if (!_isReleased)
                {
                    _isReleased = true;
                    ReleaseHandle(_handle);
                }
            }
        }
    }
}
#endif
