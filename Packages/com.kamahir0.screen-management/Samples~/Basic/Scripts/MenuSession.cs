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
        protected override async UniTask RunAsync(
            ValueTuple args,
            CancellationToken cancellationToken
        )
        {
            // 重なりの位置を決める。ヘッダーは、中身の1つ手前
            var content = NextLayer;
            var header = content.Next;

            // 2つの Layer に、まとめて出す
            var top = new MenuTopScreen(ConfirmAsync);
            var headerScreen = new MenuHeaderScreen();
            await ShowAsync(content.With(top), header.With(headerScreen, "Menu"));

            while (await top.WaitForResultAsync(cancellationToken) == MenuChoice.Character)
            {
                // content だけを入れ替える。ヘッダーは出たまま
                var character = new CharacterScreen();
                await ShowAsync(content, character);
                headerScreen.SetTitle("Character");
                await character.WaitForResultAsync(cancellationToken);

                top = new MenuTopScreen(ConfirmAsync);
                await ShowAsync(content, top);
                headerScreen.SetTitle("Menu");
            }
        }

        // 確認を出して、答えを待つ。ポップアップを重ねるのは Session なので、画面に、このメソッドを渡す
        private async UniTask<bool> ConfirmAsync(
            string question,
            CancellationToken cancellationToken
        )
        {
            // 画面が切り替わる途中か、一番手前にもう確認が出ているときは、出さずに「No」と答える
            if (Context is not { IsOperating: false } || Screens is [.., ConfirmScreen])
            {
                return false;
            }

            // 今の一番手前に重ねて、答えを待つ。答えが出ると、閉じて破棄される
            return await ShowAndWaitAsync(
                NextLayer,
                new ConfirmScreen(),
                question,
                cancellationToken
            );
        }
    }
}
