#nullable enable
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace BasicSample
{
    // アプリ全体の流れ。画面を順番に呼び、次にどこへ行くかを決める
    public sealed class AppSession : Session<ValueTuple>
    {
        protected override async UniTask StartAsync(CancellationToken cancellationToken)
        {
            await CallAsync(new TitleSession(), "Start", cancellationToken);
            await CallAsync(new MenuSession(), default, cancellationToken);
            // 閉じる。Bootstrap が、もう一度タイトルから始める
            Complete();
        }
    }
}
