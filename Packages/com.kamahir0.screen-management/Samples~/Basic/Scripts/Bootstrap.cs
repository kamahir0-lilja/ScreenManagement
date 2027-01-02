#nullable enable
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;
using UnityEngine;

namespace BasicSample
{
    // 起動。シーンに置いて、一番下の Session（ルート）を呼ぶ
    public sealed class Bootstrap : MonoBehaviour
    {
        [SerializeField]
        private Fade _fade = null!;

        private async UniTaskVoid Start()
        {
            var options = new SessionOptions { Transition = _fade };
            while (!destroyCancellationToken.IsCancellationRequested)
            {
                // AppSession が終わったら、最初からやり直す
                await SessionRoot.RunAsync(
                    new AppSession(),
                    options: options,
                    cancellationToken: destroyCancellationToken
                );
            }
        }
    }
}
