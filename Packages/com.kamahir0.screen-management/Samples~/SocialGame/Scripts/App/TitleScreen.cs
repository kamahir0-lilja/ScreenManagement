#nullable enable
using System;
using Lilja.ScreenManagement;
using UnityEngine.UI;

namespace SocialGameSample
{
    public sealed class TitleScreen : Screen<ValueTuple>
    {
        public event Action? Pressed;

        protected override string GetPrefabKey(ValueTuple args) => "SocialGameSample/Title";

        protected override void OnPrefabInstantiated()
        {
            Require<Button>().onClick.AddListener(() => Pressed?.Invoke());
        }
    }
}
