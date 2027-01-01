using System;
using Lilja.ScreenManagement;

namespace SocialGameSample
{
    public enum HomeChoice
    {
        Play,
        LogOut,
    }

    public sealed class HomeScreen(PlayerData player) : Screen<ValueTuple, HomeChoice>
    {
        protected override string GetPrefabKey(ValueTuple args) => "SocialGameSample/Home";

        protected override void OnPrefabInstantiated()
        {
            var view = Require<HomeView>();
            view.LastBattle.text = player.LastBattle;
            view.PlayButton.onClick.AddListener(() => Complete(HomeChoice.Play));
            view.LogOutButton.onClick.AddListener(() => Complete(HomeChoice.LogOut));
        }
    }
}
