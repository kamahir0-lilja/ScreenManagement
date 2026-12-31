using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

// README に載せているコード例のうち、Screen と Session の書き方（2章から5章）を置いたもの。コンパイルできることを確かめる。
// README では別々に載せている MenuSession の2つの例は、1つのクラスにまとめてある。
// ルートの呼び方（1章）は、最後に置いてある。DI の例は、置いていない。
// README を直したら、ここも同じに直す。動かすテストではない
namespace Lilja.ScreenManagement.Tests.ReadmeExamples
{
    #region 例が使う、利用者側の型（README には載せていない）

    public sealed class NameInput : MonoBehaviour
    {
        public Button OkButton;

        public string Name { get; private set; }

        public void SetName(string name)
        {
            Name = name;
        }
    }

    public sealed class BattleDirector : MonoBehaviour
    {
        // README の例が呼ぶ形に合わせた、中身の無い見本。引数は使わず、実体のデータにも触らない。
#pragma warning disable CA1822, IDE0060
        public UniTask<BattleResult> PlayAsync(BattleArgs args, CancellationToken cancellationToken)
#pragma warning restore CA1822, IDE0060
        {
            return UniTask.FromResult(BattleResult.Win);
        }
    }

    public readonly struct MenuArgs { }

    public enum MenuResult
    {
        Closed,
        BackToTitle,
    }

    public enum MenuTopResult
    {
        Close,
        Character,
        BackToTitle,
    }

    public readonly struct BattleArgs
    {
        public BattleArgs(int stageId)
        {
            StageId = stageId;
        }

        public int StageId { get; }
    }

    public enum BattleResult
    {
        Win,
        Lose,
    }

    public sealed class MenuTopScreen : Screen<ValueTuple, MenuTopResult>
    {
        public const string Key = "Screens/MenuTop";

        protected override string GetPrefabKey(ValueTuple args) => Key;
    }

    public sealed class MenuHeaderScreen : Screen<ValueTuple>
    {
        public const string Key = "Screens/MenuHeader";

        protected override string GetPrefabKey(ValueTuple args) => Key;
    }

    public sealed class MenuCharacterScreen : Screen<ValueTuple>
    {
        public const string Key = "Screens/MenuCharacter";

        protected override string GetPrefabKey(ValueTuple args) => Key;
    }

    public sealed class BattleHudScreen : Screen<ValueTuple>
    {
        public const string Key = "Screens/BattleHud";

        protected override string GetPrefabKey(ValueTuple args) => Key;
    }

    #endregion

    #region 2. Screen を書いて、呼ぶ

    public sealed class NameInputScreen : Screen<string, string>
    {
        // プレハブのキー。定数にしておくと、先読みするときに、同じ文字列を指せる
        public const string Key = "Screens/NameInput";

        protected override string GetPrefabKey(string defaultName) => Key;

        protected override UniTask InitializeAsync(
            string defaultName,
            CancellationToken cancellationToken
        )
        {
            _name = defaultName;
            return UniTask.CompletedTask;
        }

        protected override void OnPrefabInstantiated()
        {
            // インスタンスの中のコンポーネントを、型で受け取る。見つからなければ例外になる
            _input = Require<NameInput>();
            _input.SetName(_name);
            _input.OkButton.onClick.AddListener(OnClickOk);
        }

        protected override void OnPrefabInstanceDestroy()
        {
            _input.OkButton.onClick.RemoveListener(OnClickOk);
            _input = null;
        }

        private void OnClickOk()
        {
            _name = _input.Name;
            Complete(_name); // 結果を返す。呼んだ側の await が再開する
        }

        private string _name;
        private NameInput _input;
    }

    #endregion

    #region 3. Session を書く／5. 先に読んでおく

    public sealed class MenuSession : Session<MenuArgs, MenuResult>
    {
        // シーンのアセットの名前。共通の背景は、このシーンに置いておけばよい
        protected override string GetSceneName(MenuArgs args) => "Menu";

        // 呼ばれる側が、自分が使うプレハブのキーを並べておく。呼ぶ側は、中身を知らなくてよい
        public static readonly string[] PreloadKeys =
        {
            MenuTopScreen.Key,
            MenuHeaderScreen.Key,
            MenuCharacterScreen.Key,
        };

        protected override async UniTask<MenuResult> RunAsync(
            MenuArgs args,
            CancellationToken cancellationToken
        )
        {
            // Layer を足す。足した順が、奥から手前の順になる。シーンに置いた Canvas は、どの Layer よりも奥に描かれる
            var content = AddLayer();
            var header = AddLayer();

            // まとめて出す。奥の Layer から生成し、全部がそろってから入場が届く
            var top = new MenuTopScreen();
            await ShowAsync(content.With(top), header.With(new MenuHeaderScreen()));

            while (true)
            {
                // Screen の結果を見て、次を決める
                switch (await top.WaitForResultAsync(cancellationToken))
                {
                    case MenuTopResult.Character:
                        // 中身の Layer だけを入れ替える。ヘッダーは出たまま
                        await ShowAndWaitAsync(
                            content,
                            new MenuCharacterScreen(),
                            default,
                            cancellationToken
                        );
                        top = new MenuTopScreen();
                        await ShowAsync(content, top);
                        break;

                    case MenuTopResult.BackToTitle:
                        return MenuResult.BackToTitle;

                    default:
                        return MenuResult.Closed;
                }
            }
        }
    }

    public sealed class BattleSession : Session<BattleArgs, BattleResult>
    {
        // 引数でシーンを選べる
        protected override string GetSceneName(BattleArgs args) => $"Battle{args.StageId}";

        // メモリを空けるため、背後の Session をアンロードする。閉じると、背後は再生成される
        protected override BelowMode BelowMode => BelowMode.Unload;

        protected override async UniTask<BattleResult> RunAsync(
            BattleArgs args,
            CancellationToken cancellationToken
        )
        {
            // シーンの中のコンポーネントを、型で受け取る
            var battle = Require<BattleDirector>();
            await ShowAsync(AddLayer(), new BattleHudScreen());
            return await battle.PlayAsync(args, cancellationToken);
        }
    }

    /// <summary>
    /// 呼ぶ側の例（探索の Session）。README の、呼ぶ行と、先読みの行をまとめた。
    /// </summary>
    public sealed class ExploreSession : Session<ValueTuple>
    {
        protected override async UniTask RunAsync(
            ValueTuple args,
            CancellationToken cancellationToken
        )
        {
            // メニューを開く前に、メニューが使うプレハブを読んでおく
            PreloadPrefabs(MenuSession.PreloadKeys);

            // Screen を1つだけ読んでおく
            var preload = PreloadPrefabs(MenuCharacterScreen.Key);

            var name = await CallAsync(new NameInputScreen(), "ななし", cancellationToken);
            var menu = await CallAsync(new MenuSession(), default, cancellationToken);
            var battle = await CallAsync(new BattleSession(), new BattleArgs(3), cancellationToken);
            preload.Dispose();
            Debug.Log($"{name} {menu} {battle}");
        }
    }

    #endregion

    #region 4. 背後の Session の扱いを選ぶ

    public static class DebugSwitches
    {
        public static bool AlwaysUnloadBelow { get; set; }
    }

    // 自分のプロジェクトの Session は、これを継承する
    public abstract class GameSession<TArgs, TResult> : Session<TArgs, TResult>
    {
        protected sealed override BelowMode BelowMode =>
            DebugSwitches.AlwaysUnloadBelow ? BelowMode.Unload : BelowModeInGame;

        protected virtual BelowMode BelowModeInGame => BelowMode.Deactivate;
    }

    #endregion

    #region 1. ルートを呼ぶ

    public sealed class MyFade : ITransition
    {
        public UniTask OutAsync(CancellationToken cancellationToken) => UniTask.CompletedTask;

        public UniTask InAsync(CancellationToken cancellationToken) => UniTask.CompletedTask;
    }

    public sealed class AppSession : Session<ValueTuple>
    {
        protected override async UniTask RunAsync(
            ValueTuple args,
            CancellationToken cancellationToken
        )
        {
            // 呼べるのは、Session と Screen の中からだけ
            var name = await CallAsync(new NameInputScreen(), "ななし", cancellationToken);
            Debug.Log(name);
        }
    }

    public static class Bootstrap
    {
        public static async UniTask RunAsync(CancellationToken token)
        {
            var options = new SessionOptions { Transition = new MyFade() };

            while (!token.IsCancellationRequested)
            {
                // アプリ全体を表す Session。例外は、ここまで届く
                await SessionRoot.RunAsync(new AppSession(), default, options, token);
                // 終わったら、もう一度呼ぶ（再起動）。呼ぶたびに、まっさらな状態から始まる
            }
        }

        public static async UniTask RunSingleScreenAsync()
        {
            // Screen 1つだけのアプリなら、ルートとして呼ぶこともできる
            var name2 = await SessionRoot.RunAsync(new NameInputScreen(), "ななし");
            Debug.Log(name2);
        }
    }

    #endregion
}
