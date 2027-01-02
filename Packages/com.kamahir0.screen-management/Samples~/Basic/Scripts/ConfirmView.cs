#nullable enable
using UnityEngine;
using UnityEngine.UI;

namespace BasicSample
{
    // Confirm.prefab に付ける
    public sealed class ConfirmView : MonoBehaviour
    {
        public Text Question = null!;
        public Button YesButton = null!;
        public Button NoButton = null!;
    }
}
