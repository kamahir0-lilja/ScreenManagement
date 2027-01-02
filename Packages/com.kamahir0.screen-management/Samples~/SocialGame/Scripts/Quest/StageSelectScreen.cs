#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;

namespace SocialGameSample
{
    public sealed class StageSelectScreen : Screen<ValueTuple>
    {
        public event Action<Stage>? StageSelected;
        public event Action? BackPressed;

        private IReadOnlyList<Stage> _stages = [];

        protected override string GetPrefabKey(ValueTuple args) => "SocialGameSample/StageSelect";

        // Session が最初に出す画面なので、読み込みが終わるまで、画面は隠れたまま待つ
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
                list.Add($"{stage.Name}  Reward {stage.Reward}", () =>
                    StageSelected?.Invoke(stage)
                );
            }

            list.Add("Back", () => BackPressed?.Invoke());
        }
    }
}
