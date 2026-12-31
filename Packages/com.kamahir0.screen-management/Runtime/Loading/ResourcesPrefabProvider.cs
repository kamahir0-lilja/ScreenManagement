using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Lilja.ScreenManagement
{
    /// <summary> Resources から読み込む、既定の読み込み方。個別には解放できない </summary>
    internal sealed class ResourcesPrefabProvider : IPrefabProvider
    {
        public async UniTask<LoadedPrefab> LoadAsync(
            string key,
            CancellationToken cancellationToken
        )
        {
            var request = Resources.LoadAsync<GameObject>(key);
            await request.WithCancellation(cancellationToken);
            return request.asset is GameObject prefab
                ? new LoadedPrefab(prefab)
                : throw new FileNotFoundException(
                    $"[Lilja.ScreenManagement] Resources に、キー '{key}' のプレハブがありません。"
                );
        }
    }
}
