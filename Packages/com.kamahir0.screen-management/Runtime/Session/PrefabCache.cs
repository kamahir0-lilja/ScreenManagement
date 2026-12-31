using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Lilja.ScreenManagement
{
    /// <summary>
    /// 読み込んだプレハブのアセットの、キーごとのキャッシュ。コンテキストに1つ。
    /// キーごとに、参照（<see cref="PrefabReference"/>）の数を数える。最初の参照で読み込み、最後の参照が手放されたら、解放する。
    /// </summary>
    internal sealed class PrefabCache
    {
        internal sealed class Entry
        {
            public string Key;
            public IPrefabProvider Provider;
            public GameObject Prefab;

            /// <summary> 読み込み口が返した、解放する参照。解放が要らなければ null </summary>
            public IDisposable Release;
            public int Count;
            public bool IsLoaded;
            public UniTaskCompletionSource Completion = new();
        }

        public PrefabCache(Func<IPrefabProvider> provider)
        {
            _provider = provider;
        }

        /// <summary> 参照されているキーの数（テストと診断用） </summary>
        public int ReferencedKeyCount => _entries.Count;

        /// <summary>
        /// キーのアセットへの参照を、1つ取る。そのキーの最初の参照なら、読み込みを始める。読み込みの終わりは、待たない。
        /// </summary>
        public PrefabReference Acquire(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                throw new ArgumentException("[Lilja.ScreenManagement] プレハブのキーが空です。", nameof(key));
            }

            // 同じキーの参照を同時に取ろうとしても、読み込みは1回にまとめる。後から来た側は、最初の読み込みの終わりを待つ
            // 経緯: session-scene / テスト: Same_prefab_key_is_loaded_once_while_loading
            var isFirst = !_entries.TryGetValue(key, out var entry);
            if (isFirst)
            {
                entry = new Entry { Key = key, Provider = _provider() };
                _entries.Add(key, entry);
            }

            // 数えてから、読み込みを始める。読み込みがその場で終わる読み込み口だと、数える前に「誰も参照していない」と判断して、すぐ解放してしまう
            entry.Count++;
            var reference = new PrefabReference(this, entry);
            if (isFirst)
            {
                LoadAsync(entry).Forget();
            }

            return reference;
        }

        /// <summary>
        /// キーのアセットへの参照を取り、読み込みが終わるのを待つ。
        /// 待つのをやめたとき、読み込めなかったときは、参照を手放してから、例外を投げる。
        /// </summary>
        public async UniTask<PrefabReference> AcquireAsync(string key, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var reference = Acquire(key);
            try
            {
                await reference.WhenLoadedAsync(cancellationToken);
            }
            catch
            {
                // 別のスレッドでキャンセルされると、ここへはそのスレッドで来る。参照を数える所と、この後の片付けは、メインスレッドで行う
                // 経緯: session-scene / テスト: Show_canceled_from_another_thread_cleans_up_on_main_thread
                await UniTask.SwitchToMainThread(CancellationToken.None);
                reference.Dispose();
                throw;
            }

            return reference;
        }

        internal void Release(Entry entry)
        {
            entry.Count--;
            // 読み込みの途中なら、片付けは読み込みが終わったときに行う。途中で片付けると、続いている読み込みをキャッシュが忘れ、
            // その間に同じキーを参照した側が、もう一度読み込みを始める
            // 経緯: simplify-types / テスト: Prefab_reacquired_while_loading_joins_the_same_load
            if (entry.Count > 0 || !entry.IsLoaded)
            {
                return;
            }

            Unload(entry);
        }

        private async UniTaskVoid LoadAsync(Entry entry)
        {
            try
            {
                // 参照している側が1人でも残っているかもしれないので、読み込みは途中で止めない
                var load = await entry.Provider.LoadAsync(entry.Key, CancellationToken.None);
                await UniTask.SwitchToMainThread();
                var prefab = load.Prefab;
                if (prefab == null)
                {
                    // プレハブの無い結果。解放する物だけ返されていたら、破棄してから失敗にする
                    load.Release?.Dispose();
                    throw new FileNotFoundException(
                        $"[Lilja.ScreenManagement] キー '{entry.Key}' のプレハブを読み込めませんでした。"
                    );
                }

                entry.Prefab = prefab;
                entry.Release = load.Release;
                entry.IsLoaded = true;
            }
            catch (Exception exception)
            {
                Forget(entry);
                if (entry.Count > 0)
                {
                    entry.Completion.TrySetException(exception);
                }
                else
                {
                    // 待っている側がいない。誰にも届かないので、ここで記録する
                    SessionProcedures.Log($"プレハブ '{entry.Key}' の読み込み", exception);
                    entry.Completion.TrySetCanceled();
                }

                return;
            }

            if (entry.Count == 0)
            {
                // 読み込んでいる間に、全員が手放した
                Unload(entry);
                entry.Completion.TrySetCanceled();
                return;
            }

            entry.Completion.TrySetResult();
        }

        private void Unload(Entry entry)
        {
            Forget(entry);
            entry.IsLoaded = false;
            entry.Prefab = null;
            // 読み込み口が返した、解放する物を、1回だけ破棄する。解放が要らない読み込み口は、それを返さない
            // 経緯: prefab-provider-lease / テスト: Prefab_asset_is_loaded_and_released_once_per_screen, Provider_without_release_works
            var release = entry.Release;
            entry.Release = null;
            try
            {
                release?.Dispose();
            }
            catch (Exception exception)
            {
                SessionProcedures.Log($"プレハブ '{entry.Key}' の解放", exception);
            }
        }

        private void Forget(Entry entry)
        {
            if (_entries.TryGetValue(entry.Key, out var current) && current == entry)
            {
                _entries.Remove(entry.Key);
            }
        }

        private readonly Func<IPrefabProvider> _provider;
        private readonly Dictionary<string, Entry> _entries = new();
    }
}
