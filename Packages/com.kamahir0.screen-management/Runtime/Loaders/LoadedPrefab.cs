using System;
using UnityEngine;

namespace Lilja.ScreenManagement
{
    /// <summary> 1回の読み込みの結果。プレハブと、それを解放する物の組 </summary>
    public readonly struct LoadedPrefab
    {
        /// <summary> 読み込んだプレハブ </summary>
        public GameObject Prefab { get; }

        /// <summary> アセットを解放する物。基盤が1回だけ Dispose する。要らなければ null </summary>
        public IDisposable Release { get; }

        public LoadedPrefab(GameObject prefab, IDisposable release = null)
        {
            Prefab = prefab;
            Release = release;
        }
    }
}
