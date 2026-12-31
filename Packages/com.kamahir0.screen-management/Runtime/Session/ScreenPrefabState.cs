using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Lilja.ScreenManagement
{
    /// <summary>
    /// Screen のプレハブから生成した物の状態。
    /// </summary>
    internal enum ScreenPrefabState
    {
        /// <summary> 出ていない </summary>
        NotLoaded,

        /// <summary> 出ている（プレハブを持たない Screen も、出ている間はここ） </summary>
        Loaded,

        /// <summary> 上の Session の都合で、降ろされている </summary>
        TemporarilyUnloaded,
    }
}
