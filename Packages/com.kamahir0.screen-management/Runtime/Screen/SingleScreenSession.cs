#nullable enable
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Lilja.ScreenManagement
{
    /// <summary> Screen を1つだけ出す Session。Screen を単独で呼ぶときに使う </summary>
    internal sealed class SingleScreenSession<TArgs, TResult> : Session<TArgs, TResult>
    {
        private readonly Screen<TArgs, TResult> _screen;

        internal override string Label => _screen.GetType().Name;

        protected override BelowMode BelowMode => _screen.GetBelowModeWhenCalledAlone();

        protected override ITransition? Transition => _screen.GetTransitionWhenCalledAlone();

        public SingleScreenSession(Screen<TArgs, TResult> screen)
        {
            _screen = screen;
        }

        protected override async UniTask<TResult> RunAsync(
            TArgs args,
            CancellationToken cancellationToken
        )
        {
            await ShowAsync(AddLayer(), _screen, args);
            return await _screen.WaitForResultAsync(cancellationToken);
        }
    }
}
