using System;
using Lilja.ScreenManagement;

namespace BasicSample
{
    public enum MenuChoice
    {
        Character,
        Quit,
    }

    // メニューの最初の画面。選ばれた物を結果として返す
    public sealed class MenuTopScreen : Screen<ValueTuple, MenuChoice>
    {
        protected override string GetPrefabKey(ValueTuple args) => "BasicSample/MenuTop";

        protected override void OnPrefabInstantiated()
        {
            var view = Require<MenuTopView>();
            view.CharacterButton.onClick.AddListener(() => Complete(MenuChoice.Character));
            view.QuitButton.onClick.AddListener(() => Complete(MenuChoice.Quit));
        }
    }
}
