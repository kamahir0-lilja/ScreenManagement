#nullable enable
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace SocialGameSample
{
    // お知らせからホームへ移るつもりのボタン。Session の外（起動のシーン）に置き、画面を隠す演出よりも手前に描く。
    // 画面を出したり閉じたりする途中にも押せる。その間は次の画面を呼べないので、トークンのキャンセルだけを行う
    public sealed class GoHomeButton : MonoBehaviour
    {
        [SerializeField]
        private Button _button = null!;

        public void Show(UnityAction onClick)
        {
            _button.onClick.RemoveAllListeners();
            _button.onClick.AddListener(onClick);
            gameObject.SetActive(true);
        }

        public void Hide() => gameObject.SetActive(false);
    }
}
