#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Lilja.ScreenManagement
{
    /// <summary> Resources から読み込む、既定のプレハブのローダー。個別には解放できない </summary>
    internal sealed class ResourcesPrefabLoader : IPrefabLoader
    {
        // 読み込んだことのあるプレハブ。弱い参照なので、使われなくなった物のアンロードを妨げない
        // 経緯: remove-prefab-refcount / テスト: Unused_resource_can_be_unloaded
        private readonly Dictionary<string, WeakReference<GameObject>> _loaded = new();

        public async UniTask<PrefabHandle> LoadAsync(
            string key,
            CancellationToken cancellationToken
        )
        {
            // 読み込み済みでも、Resources.LoadAsync は、ほかの読み込みの後ろに並び、早くても次のフレームまで終わらない
            // 経緯: remove-prefab-refcount / テスト: Preloaded_resource_is_shown_without_waiting
            if (
                _loaded.TryGetValue(key, out var reference)
                && reference.TryGetTarget(out var loaded)
                // アンロードされても、C# のオブジェクトは残っていることがある。そのときは、null と等しい
                // 経緯: remove-prefab-refcount / テスト: Destroyed_resource_is_loaded_again
                && loaded != null
            )
            {
                return new PrefabHandle(loaded);
            }

            var request = Resources.LoadAsync<GameObject>(key);
            await request.WithCancellation(cancellationToken);
            if (request.asset is not GameObject prefab)
            {
                throw new FileNotFoundException(
                    $"[Lilja.ScreenManagement] Resources に、キー '{key}' のプレハブがありません。"
                );
            }

            _loaded[key] = new WeakReference<GameObject>(prefab);
            return new PrefabHandle(prefab);
        }
    }
}
