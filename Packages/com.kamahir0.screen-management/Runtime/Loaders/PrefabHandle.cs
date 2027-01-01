using System;
using UnityEngine;

namespace Lilja.ScreenManagement
{
    /// <summary> プレハブの読み込み1回分。Dispose すると、その分のアセットを解放する </summary>
    /// <remarks> ローダーが作って返す。そのプレハブを使う Screen と先読みが無くなると、Dispose される </remarks>
    public sealed class PrefabHandle : IDisposable
    {
        /// <summary> 読み込んだプレハブ。Dispose した後は null </summary>
        public GameObject Prefab { get; private set; }

        /// <summary> プレハブと、アセットを解放する処理を渡して作る。解放が要らなければ、処理は省く </summary>
        public PrefabHandle(GameObject prefab, Action release = null)
        {
            Prefab = prefab;
            _release = release;
        }

        /// <summary> アセットの解放。何度呼んでも、解放は1回だけ </summary>
        public void Dispose()
        {
            // 残すと、ローダーが破棄済みの PrefabHandle をもう一度返したときに、解放したプレハブで画面を出してしまう
            // 経緯: clear-disposed-prefab-handle / テスト: Loader_reusing_a_disposed_handle_fails_the_show
            Prefab = null;

            // 2回解放すると、同じキーを読み込んだほかの側の分まで解放する。Addressables のハンドルは、
            // ほかの側がいると、解放した後も有効なままなので、有効かどうかでは防げない。自分で覚える
            // 経緯: prefab-handle / テスト: Load_holds_one_handle_and_release_gives_it_back_once
            var release = _release;
            _release = null;
            release?.Invoke();
        }

        private Action _release;
    }
}
