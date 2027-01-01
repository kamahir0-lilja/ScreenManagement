using UnityEngine;
using UnityEngine.UI;

namespace SocialGameSample
{
    // BattleHud.prefab に付ける
    public sealed class BattleHudView : MonoBehaviour
    {
        public Text Title;
        public Button WinButton;
        public Button LoseButton;
        public Button PauseButton;
    }
}
