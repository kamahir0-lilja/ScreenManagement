#nullable enable
using UnityEngine;
using UnityEngine.UI;

namespace SocialGameSample
{
    // Home.prefab に付ける
    public sealed class HomeView : MonoBehaviour
    {
        public Text LastBattle = null!;
        public Button PlayButton = null!;
        public Button LogOutButton = null!;
    }
}
