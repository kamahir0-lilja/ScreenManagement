using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Lilja.ScreenManagement
{
    /// <summary> <see cref="PrefabCache"/> にあるアセットへの参照1つ分。Dispose で手放す </summary>
    /// <remarks> 読み込み1回分の <see cref="PrefabHandle"/> を、同じキーの参照どうしで分け合う。最後の1つを手放すと、解放される </remarks>
    internal sealed class PrefabReference : IDisposable
    {
        private readonly PrefabCache _cache;
        private readonly PrefabCache.Entry _entry;
        private bool _isDisposed;

        /// <summary> 読み込んだプレハブ。読み込みが終わるまでは null </summary>
        public GameObject Prefab => _entry.Handle?.Prefab;

        public PrefabReference(PrefabCache cache, PrefabCache.Entry entry)
        {
            _cache = cache;
            _entry = entry;
        }

        /// <summary> 読み込みの終わりを待つ。失敗していたら、その例外を投げる </summary>
        public UniTask WhenLoadedAsync(CancellationToken cancellationToken) =>
            _entry.Loaded.Task.AttachExternalCancellation(cancellationToken);

        public void Dispose()
        {
            if (!_isDisposed)
            {
                _isDisposed = true;
                _cache.Release(_entry);
            }
        }
    }
}
