using System;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Lilja.ScreenManagement
{
    /// <summary>
    /// Resources から読み込む、既定の読み込み口。
    /// Resources のプレハブは、個別には降ろせないので、解放する物は返さない。
    /// </summary>
    internal sealed class ResourcesPrefabProvider : IPrefabProvider
    {
        #region IPrefabProvider

        /// <inheritdoc />
        public async UniTask<LoadedPrefab> LoadAsync(string key, CancellationToken cancellationToken)
        {
            var request = Resources.LoadAsync<GameObject>(key);
            await request.WithCancellation(cancellationToken);
            var prefab = request.asset as GameObject;

            if (prefab == null)
            {
                throw new FileNotFoundException($"Prefab not found in Resources at key: '{key}'");
            }

            return new LoadedPrefab(prefab);
        }

        #endregion
    }
}
