#nullable enable
#if UNITY_EDITOR
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace SocialGameSample
{
    // ビルドのシーンの一覧に足さなくても、エディタで再生できるように、シーンを場所で読み込む。
    // 取り込んですぐ動かすための物なので、自分のプロジェクトでは要らない
    public sealed class EditorSceneLoader : ISceneLoader
    {
        private readonly string _folder;

        // 起動のシーンの隣の Scenes フォルダから読む
        public EditorSceneLoader(Scene bootScene)
        {
            _folder = bootScene.path[..bootScene.path.LastIndexOf('/')] + "/Scenes";
        }

        public async UniTask<Scene> LoadSceneAsync(
            string sceneName,
            CancellationToken cancellationToken
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            var operation = EditorSceneManager.LoadSceneAsyncInPlayMode(
                $"{_folder}/{sceneName}.unity",
                new LoadSceneParameters(LoadSceneMode.Additive)
            );
            // 読み込みを始めた直後は、一覧の末尾にある
            var scene = SceneManager.GetSceneAt(SceneManager.sceneCount - 1);
            await operation.ToUniTask();
            if (cancellationToken.IsCancellationRequested)
            {
                // 読み込みは途中で止められない。終わるのを待ってから片付ける
                await UnloadSceneAsync(scene, CancellationToken.None);
                cancellationToken.ThrowIfCancellationRequested();
            }

            return scene;
        }

        public async UniTask UnloadSceneAsync(Scene scene, CancellationToken cancellationToken)
        {
            await SceneManager.UnloadSceneAsync(scene).ToUniTask();
        }
    }
}
#endif
