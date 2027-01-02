#nullable enable
using System;
using Lilja.ScreenManagement;
using UnityEngine;

namespace SocialGameSample
{
    // 出したままの枠。ヘッダーに所持金、フッターにタブがある
    public sealed class FrameScreen(PlayerData player) : Screen<ValueTuple>
    {
        // タブを押しても、この画面の仕事は終わらない。Complete ではなく、イベントで知らせる
        public event Action<OutGameTab>? TabSelected;

        private static readonly Color SelectedColor = new(0.95f, 0.6f, 0.2f);
        private static readonly Color NormalColor = new(0.3f, 0.36f, 0.5f);

        private OutGameTab _tab;

        public void SetTab(OutGameTab tab)
        {
            _tab = tab;
            if (HasPrefabInstance)
            {
                ShowTab();
            }
        }

        protected override string GetPrefabKey(ValueTuple args) => "SocialGameSample/Frame";

        // バトルから戻ったときも、再生成されて、ここに来る。今の所持金とタブを出す
        protected override void OnPrefabInstantiated()
        {
            var buttons = Require<FrameView>().TabButtons;
            for (var i = 0; i < buttons.Length; i++)
            {
                var tab = (OutGameTab)i;
                buttons[i].onClick.AddListener(() => TabSelected?.Invoke(tab));
            }

            player.CoinsChanged += ShowCoins;
            ShowCoins();
            ShowTab();
        }

        protected override void OnPrefabInstanceDestroy() => player.CoinsChanged -= ShowCoins;

        private void ShowCoins() => Require<FrameView>().Coins.text = $"{player.Coins} coins";

        private void ShowTab()
        {
            var view = Require<FrameView>();
            view.Title.text = _tab.ToString();
            for (var i = 0; i < view.TabButtons.Length; i++)
            {
                view.TabButtons[i].image.color = i == (int)_tab ? SelectedColor : NormalColor;
            }
        }
    }
}
