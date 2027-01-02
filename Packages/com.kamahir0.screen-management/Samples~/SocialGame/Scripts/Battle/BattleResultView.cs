#nullable enable
using UnityEngine;
using UnityEngine.UI;

namespace SocialGameSample
{
    // BattleResult.prefab に付ける
    public sealed class BattleResultView : MonoBehaviour
    {
        public Text Message = null!;
        public Button OkButton = null!;
    }
}
