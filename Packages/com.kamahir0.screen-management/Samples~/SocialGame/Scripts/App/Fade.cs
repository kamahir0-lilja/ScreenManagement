#nullable enable
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;
using UnityEngine;

namespace SocialGameSample
{
    // 画面を隠す演出。Session をまたいで使うので、Session の外（起動のシーン）に置く
    public sealed class Fade : MonoBehaviour, ITransition
    {
        [SerializeField]
        private CanvasGroup _group = null!;

        [SerializeField]
        private float _duration = 0.2f;

        public UniTask OutAsync(CancellationToken cancellationToken) => FadeToAsync(1f);

        public UniTask InAsync(CancellationToken cancellationToken) => FadeToAsync(0f);

        private async UniTask FadeToAsync(float alpha)
        {
            // 再生を止めたときは、画面を閉じる前に、これが破棄されている
            while (_group != null)
            {
                _group.alpha = Mathf.MoveTowards(
                    _group.alpha,
                    alpha,
                    Time.unscaledDeltaTime / _duration
                );
                // 少しでも隠している間は、入力も遮る
                _group.blocksRaycasts = _group.alpha > 0f;
                if (_group.alpha == alpha)
                {
                    // 次のフレームまで待たない。待つと、画面は見えて押せるのに、まだ切り替えの途中という時間ができる
                    return;
                }
                await UniTask.Yield();
            }
        }
    }
}
