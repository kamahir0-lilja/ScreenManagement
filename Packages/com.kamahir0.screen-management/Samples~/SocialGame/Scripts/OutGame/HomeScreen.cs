#nullable enable
using System;
using Lilja.ScreenManagement;

namespace SocialGameSample
{
    public sealed class HomeScreen(PlayerData player) : Screen<ValueTuple>
    {
        public event Action? PlayPressed;
        public event Action? LogOutPressed;

        protected override string GetPrefabKey(ValueTuple args) => "SocialGameSample/Home";

        // バトルから戻ったときも、再生成されて、ここに来る。今の結果を出す
        protected override void OnPrefabInstantiated()
        {
            var view = Require<HomeView>();
            view.LastBattle.text = player.LastBattle;
            view.PlayButton.onClick.AddListener(() => PlayPressed?.Invoke());
            view.LogOutButton.onClick.AddListener(() => LogOutPressed?.Invoke());
        }
    }
}
