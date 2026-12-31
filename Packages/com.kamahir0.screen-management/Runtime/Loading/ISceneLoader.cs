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

    /// <summary>
    /// Unity標準の SceneManager を使用してシーンをロード・アンロードするデフォルトのシーンローダー。
    /// </summary>
    internal sealed class DefaultSceneLoader : ISceneLoader
    {
        #region ISceneLoader

        /// <inheritdoc />
        public async UniTask<Scene> LoadSceneAsync(
            string sceneName,
            CancellationToken cancellationToken
        )
        {
            cancellationToken.ThrowIfCancellationRequested();

            var op = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Additive);
            if (op == null)
            {
                throw new System.IO.FileNotFoundException(
                    $"[Lilja.ScreenManagement] シーン '{sceneName}' をロードできませんでした。ビルド設定（Build Settings）にシーンが登録されているか確認してください。"
                );
            }

            // 加算ロードを始めた直後、対象のシーンは一覧の末尾に入っている。
            // 同名のシーンが既にロードされていても取り違えないよう、名前ではなく位置で取得する。
            var scene = SceneManager.GetSceneAt(SceneManager.sceneCount - 1);

            // シーンのロードは途中で止められない。キャンセルされても完了まで待ち、
            // ロードされたシーンを片付けてから中断する（誰にも管理されないシーンを残さない）。
            await op.ToUniTask();

            if (!scene.IsValid() || !scene.isLoaded)
            {
                scene = SceneManager.GetSceneByName(sceneName);
            }

            if (cancellationToken.IsCancellationRequested)
            {
                if (scene.IsValid() && scene.isLoaded)
                {
                    var unloadOp = SceneManager.UnloadSceneAsync(scene);
                    if (unloadOp != null)
                    {
                        await unloadOp.ToUniTask();
                    }
                }
                cancellationToken.ThrowIfCancellationRequested();
            }

            return scene;
        }

        /// <inheritdoc />
        public async UniTask UnloadSceneAsync(Scene scene, CancellationToken cancellationToken)
        {
            if (scene.IsValid() && scene.isLoaded)
            {
                var op = SceneManager.UnloadSceneAsync(scene);
                if (op != null)
                {
                    await op.WithCancellation(cancellationToken);
                }
            }
        }

        #endregion
    }
}
