using System;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Lilja.ScreenManagement
{
    /// <summary>
    /// プレハブのアセットの読み込み口。
    /// </summary>
    /// <remarks>
    /// 読み込み口は、参照を数えなくてよい。基盤が、キーごとに、使っている Screen と先読みを数え、
    /// 同じキーは1回だけ読み込み、最後の1つが手放したときに、返された <see cref="LoadedPrefab.Release"/> を1回だけ破棄する。
    /// </remarks>
    public interface IPrefabProvider
    {
        /// <summary>
        /// キーのプレハブを読み込む。読み込んだプレハブと、それを解放する物（<see cref="LoadedPrefab.Release"/>）を返す。
        /// 読み込めなかったとき、キャンセルされたときは、読み込み口の中で片付けてから、例外を投げる。
        /// </summary>
        /// <param name="key">アセットのキー</param>
        /// <param name="cancellationToken">キャンセル用のトークン</param>
        UniTask<LoadedPrefab> LoadAsync(string key, CancellationToken cancellationToken);
    }
}
