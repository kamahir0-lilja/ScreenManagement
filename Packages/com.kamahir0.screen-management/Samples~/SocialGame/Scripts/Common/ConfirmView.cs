#nullable enable
using UnityEngine;
using UnityEngine.UI;

namespace SocialGameSample
{
    // Confirm.prefab に付ける
    public sealed class ConfirmView : MonoBehaviour
    {
        public Text Message = null!;
        public Button YesButton = null!;
        public Button NoButton = null!;
    }
}
