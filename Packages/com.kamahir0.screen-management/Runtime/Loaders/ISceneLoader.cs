#nullable enable
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine.SceneManagement;

namespace Lilja.ScreenManagement
{
    /// <summary> シーンのアセットを読み込み、アンロードするローダー </summary>
    public interface ISceneLoader
    {
        /// <summary> シーンを追加で読み込む。キャンセルされたら、読み込んだシーンを残さない </summary>
        /// <remarks> 読み込みが終わったら、すぐに返す。遅れると、OnSceneLoaded より先に Start が走る </remarks>
        UniTask<Scene> LoadSceneAsync(string sceneName, CancellationToken cancellationToken);

        /// <summary> <see cref="LoadSceneAsync"/> で読み込んだシーンのアンロード。キャンセルはされない </summary>
        UniTask UnloadSceneAsync(Scene scene, CancellationToken cancellationToken);
    }
}
