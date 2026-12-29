using System.Collections.Generic;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
#if LILJA_SCREEN_MANAGEMENT_ADDRESSABLES_SUPPORT
using UnityEngine.AddressableAssets;
#endif

namespace Lilja.ScreenManagement
{
    /// <summary>
    /// プレハブアセットのロード・アンロードを抽象化するインターフェース。
    /// </summary>
    public interface IPrefabProvider
    {
        /// <summary>
        /// 指定されたキーのプレハブを非同期でロードします。
        /// </summary>
        /// <param name="key">アセットのキー</param>
        /// <param name="cancellationToken">キャンセル用トークン</param>
        /// <returns>ロードされたプレハブオブジェクト</returns>
        UniTask<GameObject> LoadAsync(string key, CancellationToken cancellationToken);

        /// <summary>
        /// 指定されたキーのプレハブアセットをアンロードします。
        /// </summary>
        /// <remarks>
        /// 同梱のビューハンドルは、<see cref="LoadAsync"/> が成功した1回につき、1回だけ呼び出します。
        /// </remarks>
        /// <param name="key">対象のキー名</param>
        void Unload(string key);
    }

    /// <summary>
    /// Unity標準の Resources API を使用してプレハブをロード・アンロードするデフォルトのプロバイダー。
    /// </summary>
    internal sealed class ResourcesPrefabProvider : IPrefabProvider
    {
        private readonly Dictionary<string, GameObject> _loadedCache = new();

        #region IPrefabProvider

        /// <inheritdoc />
        public async UniTask<GameObject> LoadAsync(string key, CancellationToken cancellationToken)
        {
            if (_loadedCache.TryGetValue(key, out var cached))
            {
                return cached;
            }

            var request = Resources.LoadAsync<GameObject>(key);
            await request.WithCancellation(cancellationToken);
            var prefab = request.asset as GameObject;

            if (prefab == null)
            {
                throw new FileNotFoundException($"Prefab not found in Resources at key: '{key}'");
            }

            _loadedCache[key] = prefab;
            return prefab;
        }

        /// <inheritdoc />
        public void Unload(string key)
        {
            _loadedCache.Remove(key);
        }

        #endregion
    }

#if LILJA_SCREEN_MANAGEMENT_ADDRESSABLES_SUPPORT
    /// <summary>
    /// Addressables アセットシステムを使用してプレハブをロード・アンロードするプロバイダー。
    /// </summary>
    public sealed class AddressablePrefabProvider : IPrefabProvider
    {
        private readonly Dictionary<string, GameObject> _loadedCache = new();

        // キーごとの利用数。同じキーを使う画面が複数あるとき、最後の1つが解放するまでアセットを保持する
        private readonly Dictionary<string, int> _referenceCounts = new();

        #region IPrefabProvider

        /// <inheritdoc />
        public async UniTask<GameObject> LoadAsync(string key, CancellationToken cancellationToken)
        {
            if (_loadedCache.TryGetValue(key, out var cached))
            {
                _referenceCounts[key]++;
                return cached;
            }

            var op = Addressables.LoadAssetAsync<GameObject>(key);
            var prefab = await op.WithCancellation(cancellationToken);

            if (prefab == null)
            {
                throw new FileNotFoundException(
                    $"Prefab not found in Addressables at key: '{key}'"
                );
            }

            // ロードを待つ間に、同じキーの別のロードが先に終わっていた場合は、そちらに相乗りする
            if (_loadedCache.TryGetValue(key, out cached))
            {
                Addressables.Release(prefab);
                _referenceCounts[key]++;
                return cached;
            }

            _loadedCache[key] = prefab;
            _referenceCounts[key] = 1;
            return prefab;
        }

        /// <inheritdoc />
        public void Unload(string key)
        {
            if (!_loadedCache.TryGetValue(key, out var prefab))
            {
                return;
            }

            var count = _referenceCounts[key] - 1;
            if (count > 0)
            {
                _referenceCounts[key] = count;
                return;
            }

            _referenceCounts.Remove(key);
            _loadedCache.Remove(key);
            Addressables.Release(prefab);
        }

        #endregion
    }
#endif
}
