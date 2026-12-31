using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace Lilja.ScreenManagement
{
    /// <summary>
    /// 上に載っている Session の都合で決まる、Session のシーンの状態。
    /// </summary>
    internal enum SessionSceneState
    {
        /// <summary> 動いている（呼ばれた直後で、まだシーンができていない間も、ここ） </summary>
        Active,

        /// <summary> 止めてある（シーンのルートを非アクティブにしてある） </summary>
        Inactive,

        /// <summary> 降ろしてある（シーンごと破棄してある） </summary>
        Unloaded,
    }
}
