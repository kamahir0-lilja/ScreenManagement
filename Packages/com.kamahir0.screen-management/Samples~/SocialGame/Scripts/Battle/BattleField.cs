using UnityEngine;

namespace SocialGameSample
{
    // ステージのシーンに置く。敵を揺らすだけで、画面の流れは知らない
    public sealed class BattleField : MonoBehaviour
    {
        public bool IsPaused { get; set; }

        [SerializeField]
        private RectTransform _enemy;

        private float _time;

        private void Update()
        {
            if (!IsPaused)
            {
                _time += Time.deltaTime;
                _enemy.anchoredPosition = new Vector2(0f, Mathf.Sin(_time * 4f) * 30f);
            }
        }
    }
}
