using UnityEngine;
using UnityEngine.UI;

namespace SocialGameSample
{
    // Frame.prefab に付ける
    public sealed class FrameView : MonoBehaviour
    {
        public Text Title;
        public Text Coins;

        // OutGameTab と同じ順に並べる
        public Button[] TabButtons;
    }
}
