#nullable enable
using UnityEngine;
using UnityEngine.UI;

namespace SocialGameSample
{
    // BattleHud.prefab に付ける
    public sealed class BattleHudView : MonoBehaviour
    {
        public Text Title = null!;
        public Button PauseButton = null!;
    }
}
