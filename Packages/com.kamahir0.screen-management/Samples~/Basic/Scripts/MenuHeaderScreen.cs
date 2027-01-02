#nullable enable
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;
using UnityEngine.UI;

namespace BasicSample
{
    // 出たままのヘッダー。表示を変えるメソッドを、Session に向けて公開する
    public sealed class MenuHeaderScreen : Screen<string>
    {
        private string _title = "";

        public void SetTitle(string title)
        {
            _title = title;
            if (HasPrefabInstance)
            {
                Require<Text>().text = _title;
            }
        }

        protected override string GetPrefabKey(string title) => "BasicSample/MenuHeader";

        protected override UniTask InitializeAsync(
            string title,
            CancellationToken cancellationToken
        )
        {
            _title = title;
            return UniTask.CompletedTask;
        }

        // 再生成されたときも、今のタイトルを出す
        protected override void OnPrefabInstantiated() => SetTitle(_title);
    }
}
