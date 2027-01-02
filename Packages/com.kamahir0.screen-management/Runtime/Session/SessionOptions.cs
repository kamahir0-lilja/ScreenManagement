#nullable enable
namespace Lilja.ScreenManagement
{
    /// <summary> ルートの Session を呼ぶときの設定。呼んだ後に変えても、効かない </summary>
    public sealed class SessionOptions
    {
        /// <summary> 呼ぶときと閉じるときに画面を隠す、既定の演出。null なら隠さない </summary>
        public ITransition? Transition { get; set; }

        /// <summary> プレハブのローダー。null なら Resources </summary>
        public IPrefabLoader? PrefabLoader { get; set; }

        /// <summary> シーンのローダー。null なら SceneManager </summary>
        public ISceneLoader? SceneLoader { get; set; }
    }
}
