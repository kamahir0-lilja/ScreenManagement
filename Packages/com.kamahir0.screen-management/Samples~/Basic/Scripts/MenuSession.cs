#nullable enable
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace BasicSample
{
    // Layer を3枚重ねる画面。「Return to Title」に「Yes」と答えると閉じる
    public sealed class MenuSession : Session<ValueTuple>
    {
        // RunAsync の最初で足す
        private SessionLayer _popup = null!;

        protected override async UniTask RunAsync(
            ValueTuple args,
            CancellationToken cancellationToken
        )
        {
            // 足した順に、奥から手前へ重なる
            var content = AddLayer();
            var header = AddLayer();
            _popup = AddLayer();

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

        // 確認を出して、答えを待つ。ポップアップの Layer は Session が持つので、画面に、このメソッドを渡す
        private async UniTask<bool> ConfirmAsync(
            string question,
            CancellationToken cancellationToken
        )
        {
            // 画面が切り替わる途中に押されたら、出さずに「No」と答える
            if (Context is not { IsOperating: false })
            {
                return false;
            }

            // 一番手前に出し、答えを待つ。答えが出ると、閉じて破棄される
            return await ShowAndWaitAsync(_popup, new ConfirmScreen(), question, cancellationToken);
        }
    }
}
