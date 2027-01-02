#nullable enable
using UnityEngine;
using UnityEngine.EventSystems;

namespace SocialGameSample
{
    // プロジェクトの入力の設定に合う InputModule を付ける。自分のプロジェクトでは、EventSystem に直接付ければよい
    [RequireComponent(typeof(EventSystem))]
    public sealed class SampleInputModule : MonoBehaviour
    {
        private void Awake()
        {
#if SOCIAL_GAME_SAMPLE_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
            gameObject.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
            gameObject.AddComponent<StandaloneInputModule>();
#endif
        }
    }
}
