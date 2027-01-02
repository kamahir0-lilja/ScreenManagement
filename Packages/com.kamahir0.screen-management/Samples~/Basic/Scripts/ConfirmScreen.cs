#nullable enable
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace BasicSample
{
    // 「Yes」か「No」を答えるポップアップ。奥の Layer への入力は、プレハブに置いた全画面の Image が遮る
    public sealed class ConfirmScreen : Screen<string>
    {
        private readonly UniTaskCompletionSource<bool> _answer = new();
        private string _question = "";

        // 出した側が、答えを待つ
        public UniTask<bool> WaitForAnswerAsync(CancellationToken cancellationToken) =>
            _answer.Task.AttachExternalCancellation(cancellationToken);

        protected override string GetPrefabKey(string question) => "BasicSample/Confirm";

        protected override UniTask InitializeAsync(
            string question,
            CancellationToken cancellationToken
        )
        {
            _question = question;
            return UniTask.CompletedTask;
        }

        protected override void OnPrefabInstantiated()
        {
            var view = Require<ConfirmView>();
            view.Question.text = _question;
            view.YesButton.onClick.AddListener(() => _answer.TrySetResult(true));
            view.NoButton.onClick.AddListener(() => _answer.TrySetResult(false));
        }

        // 答えが出ないまま閉じても、待っている側を止めたままにしない
        protected override void DisposeCore() => _answer.TrySetCanceled();
    }
}
