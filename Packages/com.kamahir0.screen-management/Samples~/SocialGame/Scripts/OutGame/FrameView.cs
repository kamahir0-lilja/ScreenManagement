#nullable enable
using UnityEngine;
using UnityEngine.UI;

namespace SocialGameSample
{
    // Frame.prefab に付ける
    public sealed class FrameView : MonoBehaviour
    {
        public Text Title = null!;
        public Text Coins = null!;

        // OutGameTab と同じ順に並べる
        public Button[] TabButtons = null!;
    }
}
