using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

// README に載せているコード例のうち、Screen と Session の書き方（2章、3章、5章）を置いたもの。コンパイルできることを確かめる。
// README では別々に載せている MenuSession の2つの例は、1つのクラスにまとめてある。
// ルートの呼び方（1章）は、最後に置いてある。下の扱いの選び方（4章）、DI の例は、置いていない。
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

    public readonly struct BattleArgs { }

    public enum BattleResult
    {
        Win,
        Lose,
    }

    public sealed class MenuTopScreen : Screen<ValueTuple, MenuTopResult>
    {
        public const string Key = "Screens/MenuTop";

        protected override string PrefabKey => Key;
    }

    public sealed class MenuHeaderScreen : Screen<ValueTuple>
    {
        public const string Key = "Screens/MenuHeader";

        protected override string PrefabKey => Key;
    }

    public sealed class MenuCharacterScreen : Screen<ValueTuple>
    {
        public const string Key = "Screens/MenuCharacter";

        protected override string PrefabKey => Key;
    }

    public sealed class BattleHudScreen : Screen<ValueTuple>
    {
        public const string Key = "Screens/BattleHud";

        protected override string PrefabKey => Key;
    }

    #endregion

    #region 2. Screen を書いて、呼ぶ

    public sealed class NameInputScreen : Screen<string, string>
    {
        // プレハブのキー。定数にしておくと、先読みするときに、同じ文字列を指せる
        public const string Key = "Screens/NameInput";

        protected override string PrefabKey => Key;

        protected override UniTask InitializeAsync(string defaultName, CancellationToken cancellationToken)
        {
            _name = defaultName;
            return UniTask.CompletedTask;
        }

        protected override void OnPrefabLoaded()
        {
            // プレハブから生成した物の中の部品を、型で受け取る。見つからなければ例外になる
            _input = Require<NameInput>();
            _input.SetName(_name);
            _input.OkButton.onClick.AddListener(OnClickOk);
        }

        protected override void OnPrefabUnload()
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
        protected override string SceneName => "Menu";

        // 呼ばれる側が、自分が使うプレハブのキーを並べておく。呼ぶ側は、中身を知らなくてよい
        public static readonly string[] PreloadKeys =
        {
            MenuTopScreen.Key,
            MenuHeaderScreen.Key,
            MenuCharacterScreen.Key,
        };

        protected override async UniTask<MenuResult> RunAsync(MenuArgs args, CancellationToken cancellationToken)
        {
            // Layer を足す。足した順が、奥から手前の順になる。シーンに置いた Canvas は、どの Layer よりも奥に描かれる
            var content = AddLayer();
            var header = AddLayer();

            // まとめて出す。奥の Layer から生成し、全部が揃ってから入場が届き、覆いが外れる
            var top = new MenuTopScreen();
            await ShowAsync(content.With(top), header.With(new MenuHeaderScreen()));

            while (true)
            {
                // Screen の結果を見て、次を決める
                switch (await top.WaitForResultAsync(cancellationToken))
                {
                    case MenuTopResult.Character:
                        // 中身の Layer だけを入れ替える。ヘッダーは出たまま
                        await ShowAndWaitAsync(content, new MenuCharacterScreen(), default, cancellationToken);
                        top = new MenuTopScreen();
                        await ShowAsync(content.With(top));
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
        protected override string SceneName => "Battle";

        // 下のシーンを降ろして、メモリを空ける。閉じると、下は作り直される
        protected override BelowMode BelowMode => BelowMode.Unload;

        protected override async UniTask<BattleResult> RunAsync(BattleArgs args, CancellationToken cancellationToken)
        {
            // シーンの中の部品を、型で受け取る
            var battle = Require<BattleDirector>();
            await ShowAsync(AddLayer().With(new BattleHudScreen()));
            return await battle.PlayAsync(args, cancellationToken);
        }
    }

    /// <summary>
    /// 呼ぶ側の例（探索の Session）。README の、呼ぶ行と、先読みの行をまとめた。
    /// </summary>
    public sealed class ExploreSession : Session<ValueTuple>
    {
        protected override async UniTask RunAsync(ValueTuple args, CancellationToken cancellationToken)
        {
            // メニューを開く前に、メニューが使うプレハブを読んでおく
            Preload(MenuSession.PreloadKeys);

            // Screen を1つだけ読んでおく
            var preload = Preload(MenuCharacterScreen.Key);

            var name = await new NameInputScreen().CallAsync(this, "ななし", cancellationToken);
            var menu = await new MenuSession().CallAsync(this, default, cancellationToken);
            var battle = await new BattleSession().CallAsync(this, default, cancellationToken);
            preload.Dispose();
            Debug.Log($"{name} {menu} {battle}");
        }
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
        protected override async UniTask RunAsync(ValueTuple args, CancellationToken cancellationToken)
        {
            // Session か Screen の中から呼ぶ。呼ぶ側として、自分を渡す
            var name = await new NameInputScreen().CallAsync(this, "ななし", cancellationToken);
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
