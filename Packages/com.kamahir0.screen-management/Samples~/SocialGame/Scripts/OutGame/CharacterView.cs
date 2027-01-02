#nullable enable
using UnityEngine;
using UnityEngine.UI;

namespace SocialGameSample
{
    // CharacterDetail.prefab と CharacterEnhance.prefab に付ける
    public sealed class CharacterView : MonoBehaviour
    {
        public Text Description = null!;
        public Button EnhanceButton = null!;
        public Button BackButton = null!;
    }
}
