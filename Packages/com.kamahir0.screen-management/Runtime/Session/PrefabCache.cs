using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Lilja.ScreenManagement
{
    /// <summary> プレハブのアセットの、キーごとのキャッシュ。最後の参照が手放されたら解放する </summary>
    internal sealed class PrefabCache
    {
        private readonly IPrefabProvider _provider;
        private readonly Dictionary<string, Entry> _entries = new();

        /// <summary> 参照されているキーの数。テストで使う </summary>
        public int ReferencedKeyCount => _entries.Count;

        public PrefabCache(IPrefabProvider provider)
        {
            _provider = provider;
        }

        /// <summary> 参照を1つ取る。最初の参照なら読み込みを始める。終わりは待たない </summary>
        public PrefabReference Acquire(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                throw new ArgumentException(
                    "[Lilja.ScreenManagement] プレハブのキーが空です。",
                    nameof(key)
                );
            }

            // 読み込みの途中なら、同じ読み込みに相乗りする
            // 経緯: session-scene / テスト: Same_prefab_key_is_loaded_once_while_loading
            if (_entries.TryGetValue(key, out var entry))
            {
                entry.Count++;
                return new PrefabReference(this, entry);
            }

            entry = new Entry { Key = key, Count = 1 };
            _entries.Add(key, entry);
            LoadAsync(entry).Forget();
            return new PrefabReference(this, entry);
        }

        /// <summary> 参照を1つ取り、読み込みの終わりを待つ。失敗したら、手放してから例外を投げる </summary>
        public async UniTask<PrefabReference> AcquireAsync(
            string key,
            CancellationToken cancellationToken
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            var reference = Acquire(key);
            try
            {
                await reference.WhenLoadedAsync(cancellationToken);
                return reference;
            }
            catch
            {
                // 別のスレッドでキャンセルされると、ここへはそのスレッドで来る
                // 経緯: session-scene / テスト: Show_canceled_from_another_thread_cleans_up_on_main_thread
                await UniTask.SwitchToMainThread(CancellationToken.None);
                reference.Dispose();
                throw;
            }
        }

        public void Release(Entry entry)
        {
            entry.Count--;
            // 読み込みの途中なら、解放は読み込みが終わったときに行う。途中で忘れると、同じキーを二重に読み込む
            // 経緯: simplify-types / テスト: Prefab_reacquired_while_loading_joins_the_same_load
            if (entry.Count == 0 && entry.IsLoaded)
            {
                Unload(entry);
            }
        }

        private async UniTaskVoid LoadAsync(Entry entry)
        {
            try
            {
                var loaded = await _provider.LoadAsync(entry.Key, CancellationToken.None);
                await UniTask.SwitchToMainThread();
                entry.Unloader = loaded.Release;
                entry.Prefab = loaded.Prefab;
                if (entry.Prefab == null)
                {
                    throw new FileNotFoundException(
                        $"[Lilja.ScreenManagement] キー '{entry.Key}' のプレハブを読み込めませんでした。"
                    );
                }

                entry.IsLoaded = true;
            }
            catch (Exception exception)
            {
                Unload(entry);
                if (entry.Count > 0)
                {
                    entry.Loaded.TrySetException(exception);
                }
                else
                {
                    // 待っている側がいないので、例外は誰にも届かない
                    SessionProcedures.Log($"プレハブ '{entry.Key}' の読み込み", exception);
                    entry.Loaded.TrySetCanceled();
                }

                return;
            }

            // 読み込んでいる間に、全員が手放していた
            if (entry.Count == 0)
            {
                Unload(entry);
                entry.Loaded.TrySetCanceled();
                return;
            }

            entry.Loaded.TrySetResult();
        }

        private void Unload(Entry entry)
        {
            _entries.Remove(entry.Key);
            entry.Prefab = null;
            entry.IsLoaded = false;
            // 経緯: prefab-provider-lease / テスト: Prefab_asset_is_loaded_and_released_once_per_screen
            var unloader = entry.Unloader;
            entry.Unloader = null;
            try
            {
                unloader?.Dispose();
            }
            catch (Exception exception)
            {
                SessionProcedures.Log($"プレハブ '{entry.Key}' の解放", exception);
            }
        }

        public sealed class Entry
        {
            public string Key { get; set; }

            public int Count { get; set; }

            public bool IsLoaded { get; set; }

            public GameObject Prefab { get; set; }

            /// <summary> アセットを解放する物。解放が要らなければ null </summary>
            public IDisposable Unloader { get; set; }

            public UniTaskCompletionSource Loaded { get; } = new();
        }
    }
}
