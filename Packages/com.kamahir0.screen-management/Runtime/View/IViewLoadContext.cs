namespace Lilja.ScreenManagement
{
    /// <summary>
    /// ビューの読み込みに使う物をまとめたもの。ビューハンドルは、ここからプレハブとシーンの読み込み方を受け取る。
    /// </summary>
    public interface IViewLoadContext
    {
        /// <summary>
        /// プレハブのロードに使用されるアセットプロバイダー。
        /// </summary>
        IPrefabProvider PrefabProvider { get; }

        /// <summary>
        /// シーンのロードに使用されるサービス。
        /// </summary>
        ISceneLoader SceneLoader { get; }
    }
}
