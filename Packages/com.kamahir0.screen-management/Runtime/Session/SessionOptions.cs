namespace Lilja.ScreenManagement
{
    /// <summary>
    /// ルートの Session を呼ぶときに渡す設定。呼んだ時点で写し取られ、動いている間は変えられない。
    /// </summary>
    public sealed class SessionOptions
    {
        /// <summary> Session を呼ぶとき・閉じるときに画面を覆う、既定の演出。null なら覆わない </summary>
        public ITransition Transition { get; set; }

        /// <summary> プレハブの読み込み口。null なら Resources から読む </summary>
        public IPrefabProvider PrefabProvider { get; set; }

        /// <summary> シーンの読み込み口。null なら既定の読み込み方 </summary>
        public ISceneLoader SceneLoader { get; set; }

        /// <summary>
        /// 開発用。true にすると、どの Session を呼んだときも、下を降ろす。
        /// 作り直せない物を、どの呼び出しでも見つけるために使う。
        /// </summary>
        public bool AlwaysUnloadBelow { get; set; }
    }
}
