using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace BasicSample
{
    // Layer を3枚重ねる画面。「Return to Title」に「Yes」と答えると閉じる
    public sealed class MenuSession : Session<ValueTuple>
    {
        protected override async UniTask RunAsync(
            ValueTuple args,
            CancellationToken cancellationToken
        )
        {
            // 足した順に、奥から手前へ重なる
            var content = AddLayer();
            var header = AddLayer();
            var popup = AddLayer();

            // 2つの Layer に、まとめて出す
            var top = new MenuTopScreen();
            var headerScreen = new MenuHeaderScreen();
            await ShowAsync(content.With(top), header.With(headerScreen, "Menu"));

            while (true)
            {
                switch (await top.WaitForResultAsync(cancellationToken))
                {
                    case MenuChoice.Character:
                        // content だけを入れ替える。ヘッダーは出たまま
                        var character = new CharacterScreen();
                        await ShowAsync(content, character);
                        headerScreen.SetTitle("Character");
                        await character.WaitForResultAsync(cancellationToken);
                        break;

                    case MenuChoice.Quit:
                        // 一番手前に出し、答えを待つ。答えが出ると、閉じて破棄される
                        var quits = await ShowAndWaitAsync(
                            popup,
                            new ConfirmScreen(),
                            "Return to the title screen?",
                            cancellationToken
                        );
                        if (quits)
                        {
                            return;
                        }
                        break;
                }

                top = new MenuTopScreen();
                await ShowAsync(content, top);
                headerScreen.SetTitle("Menu");
            }
        }
    }
}
