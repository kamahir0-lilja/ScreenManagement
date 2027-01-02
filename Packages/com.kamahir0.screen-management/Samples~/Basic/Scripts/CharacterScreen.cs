#nullable enable
using System;
using Lilja.ScreenManagement;
using UnityEngine.UI;

namespace BasicSample
{
    // 「Back」だけの画面。触るコンポーネントが1つなら、専用の MonoBehaviour は要らない
    public sealed class CharacterScreen : Screen<ValueTuple>
    {
        public event Action? BackPressed;

        protected override string GetPrefabKey(ValueTuple args) => "BasicSample/Character";

        protected override void OnPrefabInstantiated()
        {
            Require<Button>().onClick.AddListener(() => BackPressed?.Invoke());
        }
    }
}
