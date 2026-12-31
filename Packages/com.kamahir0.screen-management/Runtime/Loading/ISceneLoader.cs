using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine.SceneManagement;

namespace Lilja.ScreenManagement
{
    /// <summary>
    /// シーンアセットのロード・アンロードを抽象化するインターフェース。
    /// </summary>
    public interface ISceneLoader
    {
        /// <summary>
        /// 指定された名前のシーンを非同期で加算ロードします。
        /// </summary>
        /// <remarks>
        /// キャンセルで中断する場合は、ロードしたシーンを残さないでください。
        /// 返したシーンは、<see cref="UnloadSceneAsync"/> でアンロードされます。
        /// </remarks>
        /// <param name="sceneName">シーン名</param>
        /// <param name="cancellationToken">キャンセル用トークン</param>
        /// <returns>ロードされたシーン情報</returns>
        UniTask<Scene> LoadSceneAsync(string sceneName, CancellationToken cancellationToken);

        /// <summary>
        /// 指定されたシーンを非同期でアンロードします。
        /// </summary>
        /// <param name="scene">アンロード対象 of シーン情報</param>
        /// <param name="cancellationToken">キャンセル用トークン</param>
        /// <returns>非同期タスク</returns>
        UniTask UnloadSceneAsync(Scene scene, CancellationToken cancellationToken);
    }
}
