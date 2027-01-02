#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace SocialGameSample
{
    // 選ばれたステージを返す。戻るなら null
    public sealed class StageSelectScreen : Screen<ValueTuple, Stage?>
    {
        private IReadOnlyList<Stage> _stages = [];

        protected override string GetPrefabKey(ValueTuple args) => "SocialGameSample/StageSelect";

        // 単独で呼ばれるので、読み込みが終わるまで、画面は隠れたまま待つ
        protected override async UniTask InitializeAsync(
            ValueTuple args,
            CancellationToken cancellationToken
        )
        {
            _stages = await FakeServer.LoadStagesAsync(cancellationToken);
        }

        protected override void OnPrefabInstantiated()
        {
            var list = Require<ButtonListView>();
            foreach (var stage in _stages)
            {
                list.Add($"{stage.Name}  Reward {stage.Reward}", () => Complete(stage));
            }

            list.Add("Back", () => Complete(null));
        }
    }
}
