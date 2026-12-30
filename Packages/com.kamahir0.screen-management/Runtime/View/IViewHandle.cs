using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Lilja.ScreenManagement
{
    /// <summary>
    /// 画面の具象的なビューのロード・配置・解放など、物理的インフラライフサイクルを抽象化するハンドルインターフェース。
    /// </summary>
    public interface IViewHandle
    {
        /// <summary>
        /// ロードされインスタンス化されたビューのルート GameObject 群を取得します。
        /// </summary>
        GameObject[] RootObjects { get; }

        /// <summary>
        /// ビューアセットがロードされ、物理的な実体が配置されているかを示す値。
        /// </summary>
        bool IsLoaded { get; }

        /// <summary>
        /// ハンドルの初期設定を行い、持ち主になる Screen の型を紐付けます。
        /// </summary>
        /// <param name="ownerType">持ち主になる Screen の型</param>
        void Initialize(Type ownerType);

        /// <summary>
        /// Screen を出す前に、ビューのアセットのみを事前に非同期ロードしてキャッシュします。
        /// </summary>
        /// <param name="context">ロード時コンテキスト</param>
        /// <param name="cancellationToken">キャンセル用トークン</param>
        /// <returns>非同期タスク</returns>
        UniTask PreloadAsync(IViewLoadContext context, CancellationToken cancellationToken);

        /// <summary>
        /// ビューアセットをロードし、GameObject を生成してアクティベートします。
        /// </summary>
        /// <param name="context">ロード時コンテキスト</param>
        /// <param name="cancellationToken">キャンセル用トークン</param>
        /// <returns>非同期タスク</returns>
        UniTask LoadAsync(IViewLoadContext context, CancellationToken cancellationToken);

        /// <summary>
        /// 生成された GameObject を破棄し、ロードされたビューアセットをメモリから非同期でアンロード（解放）します。
        /// </summary>
        /// <param name="cancellationToken">キャンセル用トークン</param>
        /// <returns>非同期タスク</returns>
        UniTask UnloadAsync(CancellationToken cancellationToken);
    }
}
