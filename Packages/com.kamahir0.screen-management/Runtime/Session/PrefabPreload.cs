using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Lilja.ScreenManagement
{
    /// <summary>
    /// 先読みの握り1つ分。破棄すると、握りを手放す。読み込みの途中で破棄したら、読み込みを待つのをやめる。
    /// </summary>
    internal sealed class PrefabPreload : IDisposable
    {
        internal PrefabPreload(string key, Action<PrefabPreload> onDisposed)
        {
            _key = key;
            _onDisposed = onDisposed;
        }

        internal async UniTaskVoid RunAsync(PrefabAssets assets)
        {
            try
            {
                var hold = await assets.AcquireAsync(_key, _cancellation.Token);
                if (_disposed)
                {
                    hold.Dispose();
                    return;
                }

                _hold = hold;
            }
            catch (OperationCanceledException)
            {
                // 読み込みの途中で手放された
            }
            catch (Exception exception)
            {
                // 先読みは、速くするための物。失敗しても、流れは止めない。出すときに、もう一度読み込む。
                // ここで受けなくても流れは止まらないが、何の先読みで失敗したかを、ログに残す
                SessionProcedures.Log($"プレハブ '{_key}' の先読み", exception);
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            try
            {
                _cancellation.Cancel();
            }
            catch (Exception exception)
            {
                SessionProcedures.Log($"プレハブ '{_key}' の先読みの取りやめ", exception);
            }

            _cancellation.Dispose();
            var hold = _hold;
            _hold = null;
            hold?.Dispose();
            // 持ち主の一覧から外す。先読みと破棄を繰り返しても、一覧が増え続けないようにする
            _onDisposed?.Invoke(this);
        }

        private readonly string _key;
        private readonly Action<PrefabPreload> _onDisposed;
        private readonly CancellationTokenSource _cancellation = new();
        private PrefabHold _hold;
        private bool _disposed;
    }

    /// <summary>
    /// 先読みの握りを、まとめて手放すための入れ物。
    /// </summary>
    internal sealed class PreloadGroup : IDisposable
    {
        internal void Add(IDisposable item)
        {
            _items.Add(item);
        }

        public void Dispose()
        {
            foreach (var item in _items)
            {
                item.Dispose();
            }

            _items.Clear();
        }

        private readonly List<IDisposable> _items = new();
    }
}
