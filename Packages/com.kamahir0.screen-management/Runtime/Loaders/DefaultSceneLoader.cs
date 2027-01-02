#nullable enable
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine.SceneManagement;

namespace Lilja.ScreenManagement
{
    /// <summary> SceneManager で読み込む、既定のシーンのローダー </summary>
    internal sealed class DefaultSceneLoader : ISceneLoader
    {
        public async UniTask<Scene> LoadSceneAsync(
            string sceneName,
            CancellationToken cancellationToken
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            var operation = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Additive)
                ?? throw new FileNotFoundException(
                    $"[Lilja.ScreenManagement] シーン '{sceneName}' を読み込めませんでした。Build Settings に登録されているか確認してください。"
                );

            // 読み込みを始めた直後は、一覧の末尾にある。名前で探すと、同じ名前の別のシーンと取り違える
            var scene = SceneManager.GetSceneAt(SceneManager.sceneCount - 1);
            // 読み込みは途中で止められない。キャンセルされても最後まで待ち、読み込んだシーンを片付ける
            await operation.ToUniTask();
            if (cancellationToken.IsCancellationRequested)
            {
                await UnloadSceneAsync(scene, CancellationToken.None);
                cancellationToken.ThrowIfCancellationRequested();
            }

            return scene;
        }

        public async UniTask UnloadSceneAsync(Scene scene, CancellationToken cancellationToken)
        {
            if (scene.isLoaded && SceneManager.UnloadSceneAsync(scene) is { } operation)
            {
                await operation.ToUniTask();
            }
        }
    }
}
