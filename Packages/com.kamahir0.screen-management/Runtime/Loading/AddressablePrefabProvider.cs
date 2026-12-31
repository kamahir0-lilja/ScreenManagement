#if LILJA_SCREEN_MANAGEMENT_ADDRESSABLES_SUPPORT
using System;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace Lilja.ScreenManagement
{
    /// <summary>
    /// Addressables から読み込む読み込み口。
    /// 読み込み1回につき、Addressables のハンドルを1つ持ち、返した <see cref="LoadedPrefab.Release"/> が破棄されたときに、そのハンドルを解放する。
    /// </summary>
    public sealed class AddressablePrefabProvider : IPrefabProvider
    {
        #region IPrefabProvider

        /// <inheritdoc />
        public async UniTask<LoadedPrefab> LoadAsync(string key, CancellationToken cancellationToken)
        {
            var handle = Addressables.LoadAssetAsync<GameObject>(key);
            GameObject prefab;
            try
            {
                prefab = await handle.WithCancellation(cancellationToken);
            }
            catch
            {
                // 読み込めなかった。または、待つのをやめた（読み込みは止まらない）。どちらも、ハンドルを解放しないと、アセットが残る
                // 経緯: prefab-provider-lease / テスト: Canceled_load_does_not_leave_a_handle
                ReleaseHandle(handle);
                throw;
            }

            if (prefab == null)
            {
                ReleaseHandle(handle);
                throw new FileNotFoundException($"Prefab not found in Addressables at key: '{key}'");
            }

            return new LoadedPrefab(prefab, new HandleRelease(handle));
        }

        #endregion

        private static void ReleaseHandle(AsyncOperationHandle<GameObject> handle)
        {
            if (handle.IsValid())
            {
                Addressables.Release(handle);
            }
        }

        /// <summary>
        /// 破棄されたときに、ハンドルを解放する。何度破棄されても、解放は1回だけ。
        /// </summary>
        private sealed class HandleRelease : IDisposable
        {
            public HandleRelease(AsyncOperationHandle<GameObject> handle)
            {
                _handle = handle;
            }

            public void Dispose()
            {
                // 経緯: prefab-provider-lease / テスト: Load_holds_one_handle_and_release_gives_it_back_once
                if (_released)
                {
                    return;
                }

                _released = true;
                ReleaseHandle(_handle);
            }

            private readonly AsyncOperationHandle<GameObject> _handle;
            private bool _released;
        }
    }
}
#endif
