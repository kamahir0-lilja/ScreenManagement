#nullable enable
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;
using UnityEngine;

namespace SocialGameSample
{
    // 起動。最初のシーンに置いて、一番下の Session（ルート）を呼ぶ。
    // ビルドするときは、SocialGame.unity を先頭に、Scenes フォルダの3つのシーンも、Build Profiles のシーンの一覧に足す
    public sealed class Bootstrap : MonoBehaviour
    {
        [SerializeField]
        private Fade _fade = null!;

        [SerializeField]
        private GoHomeButton _goHomeButton = null!;

        private async UniTaskVoid Start()
        {
            var options = new SessionOptions { Transition = _fade };
#if UNITY_EDITOR
            options.SceneLoader = new EditorSceneLoader(gameObject.scene);
#endif
            await SessionRoot.RunAsync(
                new AppSession(_goHomeButton),
                options: options,
                cancellationToken: destroyCancellationToken
            );
        }
    }
}
