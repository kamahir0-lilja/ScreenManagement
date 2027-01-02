#nullable enable
using System;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Lilja.ScreenManagement
{
    /// <summary> Session が Layer に出す1つの画面。起きたことを、Session に知らせる。本体は pure C# で、プレハブのインスタンスより長生きする </summary>
    /// <typeparam name="TArgs">引数の型。要らなければ <see cref="ValueTuple"/></typeparam>
    public abstract class Screen<TArgs> : ScreenBase
    {
        /// <summary> プレハブのキー。出すときに1回だけ呼ばれる。null ならプレハブを持たない </summary>
        protected virtual string? GetPrefabKey(TArgs args) => null;

        /// <summary> 初期化。出すときに1回だけ呼ばれる。インスタンスはまだ無い </summary>
        /// <param name="args">出すときに渡された引数</param>
        /// <param name="cancellationToken">Session が閉じ始めるとキャンセルされる</param>
        protected virtual UniTask InitializeAsync(
            TArgs args,
            CancellationToken cancellationToken
        ) => UniTask.CompletedTask;

        internal ScreenAssignment AssignTo(Layer layer, TArgs args) =>
            new(layer, Core, () => GetPrefabKey(args), token => InitializeAsync(args, token));
    }
}
