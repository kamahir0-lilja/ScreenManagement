using System;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Lilja.ScreenManagement
{
    /// <summary>
    /// 読み込み口が返す、1回の読み込みの結果。プレハブと、それを解放する物の組。
    /// </summary>
    public readonly struct LoadedPrefab
    {
        /// <param name="prefab">読み込んだプレハブ</param>
        /// <param name="release">破棄すると、この読み込みの分を解放する物。解放が要らなければ null</param>
        public LoadedPrefab(GameObject prefab, IDisposable release = null)
        {
            Prefab = prefab;
            Release = release;
        }

        /// <summary> 読み込んだプレハブ </summary>
        public GameObject Prefab { get; }

        /// <summary> 破棄すると、この読み込みの分を解放する物。解放が要らなければ null。基盤が、1回だけ破棄する </summary>
        public IDisposable Release { get; }
    }
}
