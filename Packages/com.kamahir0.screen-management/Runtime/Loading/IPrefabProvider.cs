using System;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
#if LILJA_SCREEN_MANAGEMENT_ADDRESSABLES_SUPPORT
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
#endif

namespace Lilja.ScreenManagement
{
    /// <summary>
    /// プレハブのアセットの読み込み口。
    /// </summary>
    /// <remarks>
    /// 読み込み口は、参照を数えなくてよい。基盤が、キーごとに、握っている Screen と先読みを数え、
    /// 同じキーは1回だけ読み込み、最後の1つが手放したときに、返された <see cref="PrefabLoad.Release"/> を1回だけ破棄する。
    /// </remarks>
    public interface IPrefabProvider
    {
        /// <summary>
        /// キーのプレハブを読み込む。読み込んだプレハブと、それを解放する握りを返す。
        /// 読み込めなかったとき、キャンセルされたときは、読み込み口の中で片付けてから、例外を投げる。
        /// </summary>
        /// <param name="key">アセットのキー</param>
        /// <param name="cancellationToken">キャンセル用のトークン</param>
        UniTask<PrefabLoad> LoadAsync(string key, CancellationToken cancellationToken);
    }

    /// <summary>
    /// 読み込み口が返す、1回の読み込みの結果。プレハブと、それを解放する握りの組。
    /// </summary>
    public readonly struct PrefabLoad
    {
        /// <param name="prefab">読み込んだプレハブ</param>
        /// <param name="release">破棄すると、この読み込みの分を解放する握り。解放が要らなければ null</param>
        public PrefabLoad(GameObject prefab, IDisposable release = null)
        {
            Prefab = prefab;
            Release = release;
        }

        /// <summary> 読み込んだプレハブ </summary>
        public GameObject Prefab { get; }

        /// <summary> 破棄すると、この読み込みの分を解放する握り。解放が要らなければ null。基盤が、1回だけ破棄する </summary>
        public IDisposable Release { get; }
    }

    /// <summary>
    /// Resources から読み込む、既定の読み込み口。
    /// Resources のプレハブは、個別には降ろせないので、解放する握りは返さない。
    /// </summary>
    internal sealed class ResourcesPrefabProvider : IPrefabProvider
    {
        #region IPrefabProvider

        /// <inheritdoc />
        public async UniTask<PrefabLoad> LoadAsync(string key, CancellationToken cancellationToken)
        {
            var request = Resources.LoadAsync<GameObject>(key);
            await request.WithCancellation(cancellationToken);
            var prefab = request.asset as GameObject;

            if (prefab == null)
            {
                throw new FileNotFoundException($"Prefab not found in Resources at key: '{key}'");
            }

            return new PrefabLoad(prefab);
        }

        #endregion
    }

#if LILJA_SCREEN_MANAGEMENT_ADDRESSABLES_SUPPORT
    /// <summary>
    /// Addressables から読み込む読み込み口。
    /// 読み込み1回につき、Addressables のハンドルを1つ持ち、握りが破棄されたときに、そのハンドルを解放する。
    /// </summary>
    public sealed class AddressablePrefabProvider : IPrefabProvider
    {
        #region IPrefabProvider

        /// <inheritdoc />
        public async UniTask<PrefabLoad> LoadAsync(string key, CancellationToken cancellationToken)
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

            return new PrefabLoad(prefab, new HandleRelease(handle));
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
#endif
}
