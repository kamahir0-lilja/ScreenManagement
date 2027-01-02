#nullable enable
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace BasicSample
{
    // 中身、ヘッダー、ポップアップを重ねる画面。「Return to Title」に「Yes」と答えると閉じる
    public sealed class MenuSession : Session<ValueTuple>
    {
        private readonly UniTaskCompletionSource _quit = new();
        private readonly MenuHeaderScreen _header = new();

        // RunAsync の最初で決める
        private Layer _contentLayer;

        // 画面が切り替わる途中か、確認が出ているときは、ボタンが押されても何もしない
        private bool IsBusy =>
            Context is not { IsOperating: false } || Screens is [.., ConfirmScreen];

        protected override async UniTask RunAsync(
            ValueTuple args,
            CancellationToken cancellationToken
        )
        {
            // 重なりの位置を決める。ヘッダーは、中身の1つ手前
            _contentLayer = NextLayer;
            var headerLayer = _contentLayer.Next;

            // 2つの Layer に、まとめて出す
            await ShowAsync(_contentLayer.With(CreateTop()), headerLayer.With(_header, "Menu"));
            await _quit.Task.AttachExternalCancellation(cancellationToken);
        }

        private MenuTopScreen CreateTop()
        {
            var top = new MenuTopScreen();
            top.CharacterPressed += () => ShowCharacterAsync().Forget();
            top.QuitPressed += () => QuitAsync().Forget();
            return top;
        }

        private async UniTaskVoid ShowTopAsync()
        {
            if (!IsBusy)
            {
                await ShowAsync(_contentLayer, CreateTop());
                _header.SetTitle("Menu");
            }
        }

        // 中身だけを入れ替える。ヘッダーは出たまま
        private async UniTaskVoid ShowCharacterAsync()
        {
            if (!IsBusy)
            {
                var character = new CharacterScreen();
                character.BackPressed += () => ShowTopAsync().Forget();
                await ShowAsync(_contentLayer, character);
                _header.SetTitle("Character");
            }
        }

        private async UniTaskVoid QuitAsync()
        {
            if (!IsBusy && await ConfirmAsync("Return to the title screen?"))
            {
                _quit.TrySetResult();
            }
        }

        // 今の一番手前に確認を出して、答えが出たら閉じる
        private async UniTask<bool> ConfirmAsync(string question)
        {
            var layer = NextLayer;
            var confirm = new ConfirmScreen();
            await ShowAsync(layer, confirm, question);
            var isYes = await confirm.WaitForAnswerAsync(LifetimeToken);
            // 別の操作の途中に答えが来たら、終わるのを待ってから閉じる
            await UniTask.WaitUntil(
                () => IsTop && Context is { IsOperating: false },
                cancellationToken: LifetimeToken
            );
            await CloseScreenAsync(layer);
            return isYes;
        }
    }
}
