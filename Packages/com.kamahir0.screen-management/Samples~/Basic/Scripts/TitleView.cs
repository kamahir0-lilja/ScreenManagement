#nullable enable
using UnityEngine;
using UnityEngine.UI;

namespace BasicSample
{
    // Title.prefab に付ける。画面の流れは知らない
    public sealed class TitleView : MonoBehaviour
    {
        public Text StartLabel = null!;
        public Button StartButton = null!;
    }
}
