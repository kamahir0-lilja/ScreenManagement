#nullable enable
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace BasicSample
{
    public enum MenuChoice
    {
        Character,
        Quit,
    }

    // メニューの最初の画面。次にどうするかが決まったら、結果として返す
    public sealed class MenuTopScreen : Screen<ValueTuple, MenuChoice>
    {
        private readonly Func<string, CancellationToken, UniTask<bool>> _confirm;

        public MenuTopScreen(Func<string, CancellationToken, UniTask<bool>> confirm)
        {
            _confirm = confirm;
        }

        protected override string GetPrefabKey(ValueTuple args) => "BasicSample/MenuTop";

        protected override void OnPrefabInstantiated()
        {
            var view = Require<MenuTopView>();
            view.CharacterButton.onClick.AddListener(() => Complete(MenuChoice.Character));
            view.QuitButton.onClick.AddListener(() => QuitAsync().Forget());
        }

        // 「No」なら、この画面の仕事はまだ終わっていないので、結果は返さない
        private async UniTaskVoid QuitAsync()
        {
            if (await _confirm("Return to the title screen?", LifetimeToken))
            {
                Complete(MenuChoice.Quit);
            }
        }
    }
}
