using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Lilja.ScreenManagement
{
    /// <summary>
    /// キャッシュ（<see cref="PrefabCache"/>）の中の、プレハブのアセットへの参照1つ分。
    /// 破棄すると、参照を1つ手放す。何度破棄しても、手放すのは1回だけ。
    /// Screen は、出ている間、自分のプレハブへの参照を1つ持つ。先読みは、Session が参照を持っておくこと。
    /// </summary>
    internal sealed class PrefabReference : IDisposable
    {
        internal PrefabReference(PrefabCache owner, PrefabCache.Entry entry)
        {
            _owner = owner;
            _entry = entry;
        }

        /// <summary> 参照しているキー </summary>
        public string Key => _entry.Key;

        /// <summary> 読み込んだプレハブ。読み込みが終わるまでは null </summary>
        public GameObject Prefab => _entry.Prefab;

        /// <summary>
        /// 読み込みが終わるのを待つ。読み込めなかったら、その例外を投げる。読み込みの途中で、全員が参照を手放したら、キャンセルになる。
        /// </summary>
        public UniTask WhenLoadedAsync(CancellationToken cancellationToken)
        {
            return _entry.Completion.Task.AttachExternalCancellation(cancellationToken);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _owner.Release(_entry);
        }

        private readonly PrefabCache _owner;
        private readonly PrefabCache.Entry _entry;
        private bool _disposed;
    }
}
