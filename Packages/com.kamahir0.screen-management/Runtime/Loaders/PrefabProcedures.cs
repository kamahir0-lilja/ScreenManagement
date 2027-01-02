#nullable enable
using System;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Lilja.ScreenManagement
{
    /// <summary> プレハブのアセットを、ローダーで読み込み、解放する手続き。Screen と先読みが使う </summary>
    internal static class PrefabProcedures
    {
        /// <summary> プレハブを読み込む。プレハブを使えなければ、片付けてから例外を投げる。どちらもメインスレッドで終わる </summary>
        public static async UniTask<PrefabHandle> LoadAsync(
            IPrefabLoader loader,
            string key,
            CancellationToken cancellationToken
        )
        {
            if (string.IsNullOrEmpty(key))
            {
                throw new ArgumentException(
                    "[Lilja.ScreenManagement] プレハブのキーが空です。",
                    nameof(key)
                );
            }

            cancellationToken.ThrowIfCancellationRequested();
            PrefabHandle handle;
            try
            {
                handle = await loader.LoadAsync(key, cancellationToken);
            }
            finally
            {
                // 別のスレッドでキャンセルされると、ローダーによっては、ここへそのスレッドで来る
                // 経緯: remove-prefab-refcount / テスト: Show_canceled_from_another_thread_cleans_up_on_main_thread
                await UniTask.SwitchToMainThread(CancellationToken.None);
            }

            // ローダーは、キャンセルされても、最後まで読み込んで返してよい。受け取る側はもういないので、ここで破棄する
            // 経緯: remove-prefab-refcount / テスト: Prefab_released_while_loading_is_unloaded_after_load
            if (handle?.Prefab != null && !cancellationToken.IsCancellationRequested)
            {
                return handle;
            }

            Release(handle, key);
            cancellationToken.ThrowIfCancellationRequested();
            throw new FileNotFoundException(
                $"[Lilja.ScreenManagement] キー '{key}' のプレハブを読み込めませんでした。"
            );
        }

        /// <summary> 読み込んだ分を解放する。ローダーの渡した処理が例外を投げても、ログに出して続ける </summary>
        public static void Release(PrefabHandle? handle, string? key)
        {
            try
            {
                handle?.Dispose();
            }
            catch (Exception exception)
            {
                ExceptionGuard.Log($"プレハブ '{key}' の解放", exception);
            }
        }
    }
}
