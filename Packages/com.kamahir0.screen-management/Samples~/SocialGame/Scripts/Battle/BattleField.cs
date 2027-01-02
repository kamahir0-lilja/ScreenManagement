#nullable enable
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace SocialGameSample
{
    // ステージのシーンに置く。戦いの中身で、勝ち負けは、ここで決まる。画面の流れは知らない
    public sealed class BattleField : MonoBehaviour
    {
        public bool IsPaused { get; set; }

        [SerializeField]
        private RectTransform _enemy = null!;

        [SerializeField]
        private Button _winButton = null!;

        [SerializeField]
        private Button _loseButton = null!;

        private readonly UniTaskCompletionSource<bool> _result = new();
        private float _time;

        // 決着するまで待ち、勝ったかどうかを返す
        public UniTask<bool> PlayAsync(CancellationToken cancellationToken) =>
            _result.Task.AttachExternalCancellation(cancellationToken);

        public void GiveUp() => _result.TrySetResult(false);

        // 戦う代わりに、ボタンで勝ち負けを決める
        private void Awake()
        {
            _winButton.onClick.AddListener(() => Finish(true));
            _loseButton.onClick.AddListener(() => Finish(false));
        }

        private void Update()
        {
            if (!IsPaused)
            {
                _time += Time.deltaTime;
                _enemy.anchoredPosition = new Vector2(0f, Mathf.Sin(_time * 4f) * 30f);
            }
        }

        // 一時停止している間は、決着しない
        private void Finish(bool isWin)
        {
            if (!IsPaused)
            {
                _result.TrySetResult(isWin);
            }
        }
    }
}
