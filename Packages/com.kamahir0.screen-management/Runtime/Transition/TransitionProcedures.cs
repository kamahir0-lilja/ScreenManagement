#nullable enable
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Lilja.ScreenManagement
{
    /// <summary> 画面を隠す演出と、見せる演出の手続き </summary>
    internal static class TransitionProcedures
    {
        public static async UniTask TransitionOutAsync(
            SessionContext context,
            ITransition? transition
        )
        {
            if (transition == null || context.HidingTransition != null)
            {
                return;
            }

            // 画面を見せる演出は、操作の外でも走る。途中なら、終わるのを待つ
            // 経緯: session-scene / テスト: Cover_waits_until_uncover_finishes
            if (context.TransitioningIn != null)
            {
                await context.TransitioningIn.Task;
            }

            await transition.OutAsync(CancellationToken.None);
            context.HidingTransition = transition;
        }

        public static async UniTask TransitionInAsync(SessionContext context)
        {
            var transition = context.HidingTransition;
            if (transition == null)
            {
                return;
            }

            var transitioningIn = new UniTaskCompletionSource();
            context.HidingTransition = null;
            context.TransitioningIn = transitioningIn;
            await ExceptionGuard.RunSafelyAsync(
                () => transition.InAsync(CancellationToken.None),
                "画面を見せる演出"
            );
            context.TransitioningIn = null;
            transitioningIn.TrySetResult();
        }

        /// <summary> 最前面の Session に見せる物があり、用意も済んでいれば、画面を見せる </summary>
        public static UniTask TransitionInIfVisibleAsync(SessionContext context)
        {
            var top = context.Top;
            return top is { IsEnding: false, IsReadyToShow: true, HasVisibleContent: true }
                ? TransitionInAsync(context)
                : UniTask.CompletedTask;
        }
    }
}
