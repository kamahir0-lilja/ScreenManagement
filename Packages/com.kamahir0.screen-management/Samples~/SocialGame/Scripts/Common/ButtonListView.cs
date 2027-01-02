#nullable enable
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace SocialGameSample
{
    // 数が決まっていないボタンの並び。CharacterList、Shop、StageSelect の各プレハブに付ける
    public sealed class ButtonListView : MonoBehaviour
    {
        // 複製する元。プレハブの中で、非アクティブにしておく
        [SerializeField]
        private Button _template = null!;

        public void Add(string label, UnityAction onClick)
        {
            var button = Instantiate(_template, _template.transform.parent);
            button.GetComponentInChildren<Text>(true).text = label;
            button.onClick.AddListener(onClick);
            button.gameObject.SetActive(true);
        }
    }
}
