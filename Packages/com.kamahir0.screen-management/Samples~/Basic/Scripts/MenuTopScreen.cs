#nullable enable
using System;
using Lilja.ScreenManagement;

namespace BasicSample
{
    // メニューの最初の画面。押されたことを知らせるだけで、次に何が出るかは知らない
    public sealed class MenuTopScreen : Screen<ValueTuple>
    {
        public event Action? CharacterPressed;
        public event Action? QuitPressed;

        protected override string GetPrefabKey(ValueTuple args) => "BasicSample/MenuTop";

        protected override void OnPrefabInstantiated()
        {
            var view = Require<MenuTopView>();
            view.CharacterButton.onClick.AddListener(() => CharacterPressed?.Invoke());
            view.QuitButton.onClick.AddListener(() => QuitPressed?.Invoke());
        }
    }
}
