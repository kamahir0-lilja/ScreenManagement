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
    /// Screen を1つだけ出して、その結果を返す Session。Screen を単独で呼ぶときに使われる。
    /// </summary>
    internal sealed class SingleScreenSession<TArgs, TResult> : Session<TArgs, TResult>
    {
        public SingleScreenSession(Screen<TArgs, TResult> screen)
        {
            _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        }

        protected override BelowMode BelowMode => _screen.GetBelowModeWhenCalledAlone();

        protected override ITransition Transition => _screen.GetTransitionWhenCalledAlone();

        internal override string SceneLabel => _screen.GetType().Name;

        protected override async UniTask<TResult> RunAsync(
            TArgs args,
            CancellationToken cancellationToken
        )
        {
            // 閉じるのは、Session を閉じる手続きに任せる。退場してから覆う、の順にするため
            await ShowAsync(AddLayer().With(_screen, args));
            return await _screen.WaitForResultAsync(cancellationToken);
        }

        private readonly Screen<TArgs, TResult> _screen;
    }
}
