namespace Lilja.ScreenManagement
{
    /// <summary> ルートの Session を呼ぶときの設定。呼んだ後に変えても、効かない </summary>
    public sealed class SessionOptions
    {
        /// <summary> 呼ぶときと閉じるときに画面を隠す、既定の演出。null なら隠さない </summary>
        public ITransition Transition { get; set; }

        /// <summary> プレハブの読み込み方。null なら Resources </summary>
        public IPrefabProvider PrefabProvider { get; set; }

        /// <summary> シーンの読み込み方。null なら SceneManager </summary>
        public ISceneLoader SceneLoader { get; set; }
    }
}
