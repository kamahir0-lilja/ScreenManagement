#nullable enable
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Lilja.ScreenManagement
{
    /// <summary> 例外を外へ出さずに続けるための手続き </summary>
    internal static class ExceptionGuard
    {
        public static void CancelSafely(CancellationTokenSource? source, string what)
        {
            try
            {
                source?.Cancel();
            }
            catch (Exception exception)
            {
                Log(what, exception);
            }
        }

        /// <returns> 例外なく終わったか </returns>
        public static async UniTask<bool> RunSafelyAsync(Func<UniTask> action, string what)
        {
            try
            {
                await action();
                return true;
            }
            catch (Exception exception)
            {
                Log(what, exception);
                return false;
            }
        }

        public static void Log(string what, Exception exception)
        {
            // 閉じられたことによるキャンセルは、失敗ではない
            if (exception is OperationCanceledException)
            {
                return;
            }

            Debug.LogException(
                new InvalidOperationException(
                    $"[Lilja.ScreenManagement] {what}の途中で例外が発生しました。処理は続けます。",
                    exception
                )
            );
        }
    }
}
