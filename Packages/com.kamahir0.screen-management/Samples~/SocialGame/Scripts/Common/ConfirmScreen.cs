#nullable enable
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;
using UnityEngine.UI;

namespace SocialGameSample
{
    public sealed record ConfirmArgs(
        string Message,
        string YesLabel = "Yes",
        string NoLabel = "No"
    );

    // 2つのボタンで答えるポップアップ。奥の Layer への入力は、プレハブに置いた全画面の Image が遮る
    public sealed class ConfirmScreen : Screen<ConfirmArgs>
    {
        private readonly UniTaskCompletionSource<bool> _answer = new();

        // InitializeAsync で受け取る
        private ConfirmArgs _args = null!;

        // 出した側が、答えを待つ
        public UniTask<bool> WaitForAnswerAsync(CancellationToken cancellationToken) =>
            _answer.Task.AttachExternalCancellation(cancellationToken);

        protected override string GetPrefabKey(ConfirmArgs args) => "SocialGameSample/Confirm";

        protected override UniTask InitializeAsync(
            ConfirmArgs args,
            CancellationToken cancellationToken
        )
        {
            _args = args;
            return UniTask.CompletedTask;
        }

        protected override void OnPrefabInstantiated()
        {
            var view = Require<ConfirmView>();
            view.Message.text = _args.Message;
            view.YesButton.GetComponentInChildren<Text>().text = _args.YesLabel;
            view.NoButton.GetComponentInChildren<Text>().text = _args.NoLabel;
            view.YesButton.onClick.AddListener(() => _answer.TrySetResult(true));
            view.NoButton.onClick.AddListener(() => _answer.TrySetResult(false));
        }

        // 答えが出ないまま閉じても、待っている側を止めたままにしない
        protected override void DisposeCore() => _answer.TrySetCanceled();
    }
}
