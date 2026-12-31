using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Lilja.ScreenManagement
{
    /// <summary>
    /// プレハブのアセットを握っている、という印。破棄すると、握りを1つ手放す。
    /// 何度破棄しても、手放すのは1回だけ。
    /// </summary>
    internal sealed class PrefabHold : IDisposable
    {
        internal PrefabHold(PrefabAssets owner, PrefabAssets.Entry entry)
        {
            _owner = owner;
            _entry = entry;
        }

        /// <summary> 握っているキー </summary>
        public string Key => _entry.Key;

        /// <summary> 読み込んだプレハブ。読み込みが終わるまでは null </summary>
        public GameObject Prefab => _entry.Prefab;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _owner.Release(_entry);
        }

        private readonly PrefabAssets _owner;
        private readonly PrefabAssets.Entry _entry;
        private bool _disposed;
    }

    /// <summary>
    /// プレハブのアセットの握りを、キーごとに数える。数える場所は、コンテキストにつき、ここ1つ。
    /// 最初の握りでアセットを読み込み、最後の握りが手放されたら、読み込み口に解放を頼む。
    /// </summary>
    internal sealed class PrefabAssets
    {
        internal sealed class Entry
        {
            public string Key;
            public IPrefabProvider Provider;
            public GameObject Prefab;

            /// <summary> 読み込み口が返した、解放する握り。解放が要らなければ null </summary>
            public IDisposable Release;
            public int Count;
            public bool IsLoaded;
            public UniTaskCompletionSource Completion = new();
        }

        public PrefabAssets(Func<IPrefabProvider> provider)
        {
            _provider = provider;
        }

        /// <summary> 握られているキーの数（テストと診断用） </summary>
        public int HeldKeyCount => _entries.Count;

        /// <summary>
        /// キーのアセットを握り、読み込みが終わるのを待つ。
        /// 待つのをやめたとき、読み込めなかったときは、握りを手放してから、例外を投げる。
        /// </summary>
        public async UniTask<PrefabHold> AcquireAsync(string key, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(key))
            {
                throw new ArgumentException("[Lilja.ScreenManagement] プレハブのキーが空です。", nameof(key));
            }

            cancellationToken.ThrowIfCancellationRequested();
            // 同じキーを同時に握ろうとしても、読み込みは1回にまとめる。後から来た側は、最初の読み込みの終わりを待つ
            // 経緯: session-scene / テスト: Same_prefab_key_is_loaded_once_while_loading
            var isFirst = !_entries.TryGetValue(key, out var entry);
            if (isFirst)
            {
                entry = new Entry { Key = key, Provider = _provider() };
                _entries.Add(key, entry);
            }

            // 数えてから、読み込みを始める。読み込みがその場で終わる読み込み口だと、数える前に「誰も握っていない」と見えてしまう
            entry.Count++;
            var hold = new PrefabHold(this, entry);
            if (isFirst)
            {
                LoadAsync(entry).Forget();
            }
            try
            {
                await entry.Completion.Task.AttachExternalCancellation(cancellationToken);
            }
            catch
            {
                // 別のスレッドでキャンセルされると、ここへはそのスレッドで来る。握りを数える所と、この後の片付けは、メインスレッドで行う
                // 経緯: session-scene / テスト: Show_canceled_from_another_thread_cleans_up_on_main_thread
                await UniTask.SwitchToMainThread();
                hold.Dispose();
                throw;
            }

            return hold;
        }

        internal void Release(Entry entry)
        {
            entry.Count--;
            // 読み込みの途中なら、解放は読み込みが終わったときに行う。途中で頼むと、読み込み口が、まだ読み込んでいないキーの解放を受け取る
            // 経緯: session-scene / テスト: Prefab_released_while_loading_is_unloaded_after_load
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
                // 握っている側が1人でも残っているかもしれないので、読み込みは途中で止めない
                var load = await entry.Provider.LoadAsync(entry.Key, CancellationToken.None);
                await UniTask.SwitchToMainThread();
                var prefab = load.Prefab;
                if (prefab == null)
                {
                    // プレハブの無い結果。握りだけ返されていたら、破棄してから失敗にする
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
            // 読み込み口が返した握りを、1回だけ破棄する。解放が要らない読み込み口は、握りを返さない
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
