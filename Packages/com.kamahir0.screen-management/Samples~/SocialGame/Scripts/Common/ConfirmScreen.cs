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
    public sealed class ConfirmScreen : Screen<ConfirmArgs, bool>
    {
        // InitializeAsync で受け取る
        private ConfirmArgs _args = null!;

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
            view.YesButton.onClick.AddListener(() => Complete(true));
            view.NoButton.onClick.AddListener(() => Complete(false));
        }
    }
}
