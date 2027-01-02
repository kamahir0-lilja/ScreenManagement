#nullable enable
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace BasicSample
{
    // 「Yes」か「No」を答えるポップアップ。奥の Layer への入力は、プレハブに置いた全画面の Image が遮る
    public sealed class ConfirmScreen : Screen<string, bool>
    {
        private string _question = "";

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
            view.YesButton.onClick.AddListener(() => Complete(true));
            view.NoButton.onClick.AddListener(() => Complete(false));
        }
    }
}
