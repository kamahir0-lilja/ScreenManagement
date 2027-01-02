# Lilja Screen Management

[![license](https://img.shields.io/badge/LICENSE-MIT-green.svg)](LICENSE)
![unity-version](https://img.shields.io/badge/unity-7000.0+-blue.svg)

Unity の画面遷移を、関数の呼び出しのように書くためのパッケージです。画面を呼び、その場で `await` し、結果を受け取ります。
呼ばれる画面は、どこから呼ばれたかを知らずに、自分のことだけを書けます。待っている間は、背後の画面のシーンとプレハブをアンロードして、メモリを空けることもできます。

```csharp
var stageId = await CallAsync(new TitleScreen(), "はじめる", cancellationToken);
var won = await CallAsync(new BattleSession(), stageId, cancellationToken);
```

## インストール

Unity 7（7000.0）以降と、[UniTask](https://github.com/Cysharp/UniTask) 2.5.11 以降が要ります。

1. Package Manager の **+ > Install package from git URL...** に、次を入力します。末尾に `#<タグ名かコミット>` を付けると、版を固定できます。

   ```text
   https://github.com/kamahir0-lilja/ScreenManagement.git?path=/Packages/com.kamahir0.screen-management
   ```

2. UniTask が無ければ、メニューの **Lilja > Dependencies > ScreenManagement > Install UniTask** で入れます。入れるまで、このパッケージのコードはコンパイルされません。`.unitypackage` で `Assets/` に入れた UniTask は、認識されません。
3. 自分のコードをアセンブリ定義（asmdef）で分けているなら、参照に `Lilja.ScreenManagement` と `UniTask` を足します。

プレハブを Addressables から読み込むなら、`com.unity.addressables` も入れます。

すぐに動かして見たいときは、Package Manager のこのパッケージのページにある **Samples** から「Basic」を取り込み、`Basic.unity` を開いて再生してください。タイトル、メニュー、確認のポップアップが動きます。実際のゲームに近い流れは、「Social Game」（`SocialGame.unity`）にあります。枠を出したままのタブの切り替え、メニューのシーンとプレハブをアンロードして始まるバトル、どこからでもホームへ戻る移動の例です。

## 考え方

```text
スタック（上にある物ほど、手前に見える）

  MenuSession     最前面
    Layer   ConfirmScreen      プレハブ Screens/Confirm
    Layer   MenuHeaderScreen   プレハブ Screens/MenuHeader
    Layer   MenuTopScreen      プレハブ Screens/MenuTop
    Layer   （空のシーン）
  ─────────────────────────────────────────────────
  BattleSession   背後
    Layer   BattleHudScreen    プレハブ Screens/BattleHud
    Layer   シーン Battle3
  ─────────────────────────────────────────────────
  AppSession      背後（ルート）
    Layer   （空のシーン）
```

| 言葉 | 意味 |
| --- | --- |
| Session | 呼んで結果を待つ単位。シーンを1つ持つ。呼ぶと、スタックの一番上に入る |
| Screen | Session の中に出す画面。プレハブを1つ持つ |
| Layer | 重なりの位置。スタック全体で、奥から何段目か、だけを表す値。この README では「段」とも書く。1つの段に、Session のシーンか、Screen が1つ入る。Unity の GameObject のレイヤーとは別の物 |
| 単独で呼ぶ | Screen を `CallAsync` に渡すこと。その Screen だけを出す Session が作られ、スタックに入る |
| スタック | Session が積み重なったもの |
| ルート | スタックの一番下の Session |
| 最前面の Session | スタックの一番上 |
| 背後の Session | ある Session より下にあるもの全部（直下だけではない） |
| インスタンス | プレハブから生成した GameObject |
| 非アクティブ化 | シーンのルートの GameObject を非アクティブにする |
| アンロード | シーンとインスタンスを破棄する。最前面に戻るときに再生成する |
| 再生成 | アンロードした物を新しく作る。前の状態は戻らない |
| 画面を隠す | フェードなどの演出で、画面の切り替わりを見えなくする |
| ローダー | プレハブやシーンのアセットを読み込む物。`SessionOptions` で選べる。プレハブは、読み込み1回ごとに `PrefabHandle` で返す |

Session と Screen は、MonoBehaviour ではなく、普通の C# のクラスとして書きます。

### 画面の一生

画面（Session と Screen）は、次のように生きます。

- **Session は、呼ばれてから、結果を返すまで生きます。** 出ている Screen の一覧を持ちます（`Screens`。奥から手前の順）。
- **Screen は、Layer に出てから、閉じるまで生きます。** 属する Session と、出ている Layer は、その間ずっと同じです。閉じるのは、Session が Screen を閉じるか入れ替えたときと、Session が終わったときです。
- **Layer は、画面ではなく、ただの位置です。** 作る、閉じる、はありません。
- **シーンとインスタンスは、画面の見た目です。** 背後にいる間に、メモリを空けるためにアンロードされることがあります。その間も画面は出たままで、最前面に戻ると、見た目だけが再生成されます。
- **結果は、画面の仕事が終わったときに、1回だけ返します。** Session が Layer に出した Screen は、結果を返しただけでは閉じず、出たままです。単独で呼んだ Screen は、結果を返すと閉じます。
- **Session と Screen は、使い捨てです。** 閉じた物と、出すのに失敗した物は、もう一度使えません。そのたびに、新しく `new` します。

重いプレハブを早めに読み込んでおく[先読み](#先読み)もあります。読み込むのはアセットだけで、画面は作りません。

## 使い方

### 起動する

最初のシーンに、次の MonoBehaviour を1つ置きます。ルートの Session を呼ぶ入口は、`SessionRoot.RunAsync` だけです。

```csharp
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Lilja.ScreenManagement;
using UnityEngine;
using UnityEngine.UI;

public sealed class Bootstrap : MonoBehaviour
{
    private async UniTaskVoid Start()
    {
        while (!destroyCancellationToken.IsCancellationRequested)
        {
            // AppSession が終わったら、最初からやり直す
            await SessionRoot.RunAsync(new AppSession(), cancellationToken: destroyCancellationToken);
        }
    }
}

// アプリ全体の流れ。引数と結果が要らないので、引数の型は ValueTuple にする
public sealed class AppSession : Session<ValueTuple>
{
    protected override async UniTask RunAsync(ValueTuple args, CancellationToken cancellationToken)
    {
        // TitleScreen は、次の節で書く
        var stageId = await CallAsync(new TitleScreen(), "はじめる", cancellationToken);
        Debug.Log($"ステージ {stageId} を始める");
    }
}
```

- 最初のシーンは、アンロードされずに残ります。EventSystem のように、どの画面でも使う物は、このシーンに置きます。AudioListener も、このシーンだけに置きます。
- `CallAsync` を呼べるのは、Session と Screen の中からだけです。呼ぶ Session と Screen は、そのたびに `new` します。
- 同時に動かすルートは、1つにしてください。作り直すときは、上の例のようにトークンを渡して、前のルートを終わらせます。終わらせずに捨てたルートの物は、メモリに残ります。

### プレハブだけの画面

`Screen<引数, 結果>` を継承します。

```csharp
public sealed class TitleScreen : Screen<string, int>
{
    private string _label = "";

    protected override string GetPrefabKey(string label) => "Screens/Title";

    protected override UniTask InitializeAsync(string label, CancellationToken cancellationToken)
    {
        _label = label;
        return UniTask.CompletedTask;
    }

    // インスタンスができた直後
    protected override void OnPrefabInstantiated()
    {
        var view = Require<TitleView>();
        view.Label.text = _label;
        // 結果を返す。この画面が閉じて、呼んだ側の await が再開する
        view.StartButton.onClick.AddListener(() => Complete(3));
    }
}

// TitleView.cs に書く。画面の流れは知らない
public sealed class TitleView : MonoBehaviour
{
    public Text Label = null!;
    public Button StartButton = null!;
}
```

プレハブは、次のように用意します。

1. UI の Canvas を作り、中に Text と Button を置きます。Canvas には GraphicRaycaster が付いています。
2. Canvas に `TitleView` を付け、`Label` と `StartButton` を Inspector で割り当てます。
3. `Assets/Resources/Screens/Title.prefab` に保存します。プレハブは、既定では `Resources` から読み込みます。

これで、最初のシーンを再生すると、タイトルが出ます。

- `Require<T>()` は、インスタンスの中からコンポーネントを探します。見つからなければ例外になります。
- 結果は `Complete(結果)`、失敗は `Fail(例外)`、取り消しは `Cancel()` で返します。結果が要らない画面は、`Screen<引数>` を継承し、`Complete()` で終わりを知らせます。
- **結果を返すのは、画面の仕事が終わったときだけにします。** ボタンが押されたことを知らせる物ではありません。途中の確認や、ほかの画面を呼ぶことは、その画面が自分で行います。
- 次の画面に代わって閉じるときは、画面の仕事は終わっているので、行き先を結果で返します。出たまま Session に知らせるには、C# のイベントか、作るときに渡したメソッドを使います。
- Screen の中からも、別の画面を呼べます。ボタンから呼ぶときは、次のように書きます。

```csharp
view.MenuButton.onClick.AddListener(() => OpenMenuAsync().Forget());

private async UniTaskVoid OpenMenuAsync()
{
    // 画面が切り替わる途中に押されたら、何もしない。Context は、この画面が閉じた後は null
    if (Context is { IsOperating: false })
    {
        await CallAsync(new MenuSession(), default, LifetimeToken);
    }
}
```

- ボタンから始めた処理の例外は、この画面の結果を待っている側には届かず、ログに出ます。画面はそのまま使えます。画面を終わらせるなら、受け止めて `Fail` で返します。

### シーンを持つ画面

`Session<引数, 結果>` を継承し、中身を `RunAsync` に書きます。戻り値が結果になります。

```csharp
public sealed class BattleSession : Session<int, bool>
{
    // Build Profiles のシーンの一覧に登録しておく
    protected override string GetSceneName(int stageId) => $"Battle{stageId}";

    protected override async UniTask<bool> RunAsync(int stageId, CancellationToken cancellationToken)
    {
        await ShowAsync(NextLayer, new BattleHudScreen(), stageId);
        // Session の Require は、シーンの中から探す
        return await Require<BattleDirector>().PlayAsync(cancellationToken);
    }
}

public sealed class BattleHudScreen : Screen<int>
{
    protected override string GetPrefabKey(int stageId) => "Screens/BattleHud";
}

// シーンに置くコンポーネント
public sealed class BattleDirector : MonoBehaviour
{
    public async UniTask<bool> PlayAsync(CancellationToken cancellationToken)
    {
        await UniTask.Delay(3000, cancellationToken: cancellationToken);
        return true;
    }
}
```

`AppSession` では、タイトルに続けて呼びます。

```csharp
var won = await CallAsync(new BattleSession(), stageId, cancellationToken);
```

- `GetSceneName` を上書きしない Session には、空のシーンが作られます。
- Session のシーンにカメラを置くなら、最初のシーンのカメラより手前に描かれる設定にします。

### Screen を重ねる画面

ヘッダーを出したまま中身だけを入れ替えるときや、ポップアップを重ねるときは、1つの Session の中で、Screen ごとに重なりの位置（Layer）を決めて出します。

```csharp
public sealed class MenuSession : Session<ValueTuple>
{
    protected override async UniTask RunAsync(ValueTuple args, CancellationToken cancellationToken)
    {
        // 重なりの位置を決める。ヘッダーは、中身の1つ手前
        var content = NextLayer;
        var header = content.Next;

        // 2つの Layer に、まとめて出す
        var top = new MenuTopScreen(ConfirmAsync);
        await ShowAsync(content.With(top), header.With(new MenuHeaderScreen(), "メニュー"));

        while (await top.WaitForResultAsync(cancellationToken) == MenuChoice.Character)
        {
            // content だけを入れ替える。ヘッダーは出たまま
            var character = new CharacterScreen();
            await ShowAsync(content, character);
            await character.WaitForResultAsync(cancellationToken);

            top = new MenuTopScreen(ConfirmAsync);
            await ShowAsync(content, top);
        }
    }

    // ポップアップを重ねるのは Session なので、画面に、このメソッドを渡す
    private async UniTask<bool> ConfirmAsync(string question, CancellationToken cancellationToken)
    {
        // 画面が切り替わる途中か、もう確認が出ているときは、出さずに「いいえ」と答える
        if (Context is not { IsOperating: false } || Screens is [.., ConfirmScreen])
        {
            return false;
        }

        // 今の一番手前に重ねて、答えを待つ。答えが出ると閉じる
        return await ShowAndWaitAsync(NextLayer, new ConfirmScreen(), question, cancellationToken);
    }
}

public enum MenuChoice
{
    Character,
    Quit,
}

public sealed class MenuTopScreen : Screen<ValueTuple, MenuChoice>
{
    private readonly Func<string, CancellationToken, UniTask<bool>> _confirm;

    public MenuTopScreen(Func<string, CancellationToken, UniTask<bool>> confirm)
    {
        _confirm = confirm;
    }

    protected override string GetPrefabKey(ValueTuple args) => "Screens/MenuTop";

    protected override void OnPrefabInstantiated()
    {
        var view = Require<MenuTopView>();
        view.CharacterButton.onClick.AddListener(() => Complete(MenuChoice.Character));
        view.QuitButton.onClick.AddListener(() => QuitAsync().Forget());
    }

    // 「いいえ」なら、この画面の仕事はまだ終わっていないので、結果は返さない
    private async UniTaskVoid QuitAsync()
    {
        if (await _confirm("やめますか？", LifetimeToken))
        {
            Complete(MenuChoice.Quit);
        }
    }
}
```

| 書き方 | すること |
| --- | --- |
| `NextLayer` | 出ている中で一番手前の Screen の、次の段。Screen が無ければ、シーンの次の段 |
| `layer.Next` | その1つ手前の段 |
| `ShowAsync(layer, screen, args)` | Layer に Screen を出す。前からあった Screen は、閉じて破棄する |
| `ShowAsync(a.With(...), b.With(...))` | 複数の Layer に、まとめて出す |
| `screen.WaitForResultAsync(token)` | 出した Screen の結果を待つ。Screen は出たまま。もう一度待つと、同じ結果がすぐ届く |
| `ShowAndWaitAsync(layer, screen, args, token)` | 出して、結果を待って、閉じる |
| `CloseScreenAsync(layer)` | Layer に出ている Screen を、閉じて破棄する |
| `Screens` | 出ている Screen の一覧。奥から手前の順 |

**`NextLayer` は、読むだけでは進みません。** Screen を出すまで、何度読んでも同じ段です。いくつかの段を先に決めるときは、上の例のように `Next` でたどります。

- `NextLayer` を2回読んで、別々に出すと、どちらも同じ段なので、後の Screen が前の Screen を閉じます。前の Screen の結果を待っていた所には `OperationCanceledException` が届くので、何も出ないまま Session が終わったように見えます。1回の `ShowAsync` にまとめて渡したときは、例外で分かります。
- 中身だけを出した時点の `NextLayer` は、ヘッダー用に決めた段と同じです。先にそこへポップアップを出すと、ヘッダーを出したときに閉じます。中身とヘッダーは、上の例のように、先にまとめて出します。
- Layer は、取った Session の中だけで使います。別の Session に渡しても、間違いだと分からないことがあります。
- 出した Screen を後で閉じるときは、`screen.Layer` を使います。閉じた後は null になるので、後から同じ段に出た別の Screen を、間違って閉じません。

同じポップアップを二重に出したくないときは、上の例のように `Screens` で確かめます。`Screens is [.., ConfirmScreen]` は、一番手前が `ConfirmScreen` なら true です。

もう出ている Screen を、同じ Layer にもう一度渡すと、そのまま残ります（引数は使いません）。中身の Screen と、出したままの枠を、毎回まとめて渡せます。

共通の背景は、一番奥の段に出すほかに、Session のシーンに Canvas を置くだけでも出せます。シーンの Canvas は、その Session のどの Screen よりも奥に描かれます。

**同じ Session の中で重ねた Screen は、奥の Layer への入力を止めません。** ポップアップのプレハブには、全画面の Image（`raycastTarget` を有効にする。透明でもよい）を敷いて、奥への入力を遮ってください。キーやパッドで操作する UI なら、奥の Screen の CanvasGroup の `interactable` も切ります。

## 残る物と消える物

Session を呼ぶと、呼んだ側は背後に回ります。呼ばれた側が、背後をアンロードすると決めていると（[`BelowMode.Unload`](#背後の-session-の扱い)）、背後のシーンとインスタンスだけが消えます。画面は出たままで、Session と Screen は生きています。

| 残る物 | 消える物 |
| --- | --- |
| Session と Screen の本体（C# のオブジェクト）と、そのフィールド | シーンと、プレハブのインスタンス |
| `RunAsync` の中で結果を待っている `await` の続き | その上の MonoBehaviour と、その中で待っている処理 |
| | シーンやプレハブに置いた DI のスコープと、そこから取り出した物 |

最前面に戻るときに、シーンとインスタンスは再生成されます。中身は、最初に作ったときの状態です。ここから、次の決まりが出ます。

- **呼んで待つのは、Session か Screen の本体にする。** プレゼンターなどの MonoBehaviour は、起きたことを Session や Screen に知らせるだけにします。先の `BattleDirector.PlayAsync` のように、MonoBehaviour の処理を待ってよいのは、その間に背後へ回らない画面だけです。
- **コンポーネントは、再生成のたびに届くフックで受け取り直す。** Session なら `OnSceneLoaded`、Screen なら `OnPrefabInstantiated` です。イベントの登録や表示の反映も、ここで行います。
- **残したい状態は、Session か Screen のフィールドに持つ。** フックで表示に反映し、値を変えたときも反映します。
- **Session と Screen の実体は、`new` するか、アンロードされないスコープから取り出す。**

```csharp
public sealed class FieldSession : Session<ValueTuple>
{
    private int _winCount;
    private UniTaskCompletionSource<int> _encounter = new();

    protected override string GetSceneName(ValueTuple args) => "Field";

    // 最初と、再生成のたびに呼ばれる
    protected override void OnSceneLoaded()
    {
        var director = Require<FieldDirector>();
        director.ShowWinCount(_winCount);
        // MonoBehaviour は、敵に当たったことを知らせるだけ
        director.EnemyTouched += stageId => _encounter.TrySetResult(stageId);
    }

    protected override async UniTask RunAsync(ValueTuple args, CancellationToken cancellationToken)
    {
        while (true)
        {
            var stageId = await _encounter.Task.AttachExternalCancellation(cancellationToken);
            _encounter = new UniTaskCompletionSource<int>();

            // この間に Field のシーンがアンロードされても、ここから再開する
            if (!await CallAsync(new BattleSession(), stageId, cancellationToken))
            {
                return;
            }
            _winCount++;
            Require<FieldDirector>().ShowWinCount(_winCount);
        }
    }
}
```

## フックの一覧

`RunAsync` だけは必ず書きます。ほかは、必要な物だけを上書きします。`On` で始まるフックは、過去形が「直後。もう使える」、原形が「直前。まだ使える」です。

**Session**

| フック | いつ呼ばれるか | シーンに触れるか |
| --- | --- | --- |
| `OnSceneLoaded`（待つ処理は `OnSceneLoadedAsync`） | シーンができた直後。再生成のたびに呼ばれる | 触れる。`Start` はまだ走っていない |
| `RunAsync` | 最初の `OnSceneLoaded` の後に1回 | 触れる |
| `OnPausedAsync` | 背後に回ったとき。中の Screen の `ExitAsync` の後 | 触れる |
| `OnResumedAsync` | 最前面に戻ったとき。中の Screen の `EnterAsync` の前。シーンが再生成されたかを、引数で受け取る | 触れる |
| `OnSceneUnload` | シーンをアンロードする直前 | 触れる |

**Screen**

| フック | いつ呼ばれるか | インスタンスに触れるか |
| --- | --- | --- |
| `InitializeAsync` | 出すときに1回。引数を受け取る | まだ無い |
| `OnPrefabInstantiated`（待つ処理は `OnPrefabInstantiatedAsync`） | インスタンスができた直後。再生成のたびに呼ばれる | 触れる。`Start` はまだ走っていない |
| `EnterAsync` | Layer に出たときと、最前面に戻ったとき。`context.Reason`（`Opened`、`Resumed`）で見分ける。再生成されたかは `context.IsReloaded` | 触れる |
| `ExitAsync` | 閉じるときと、背後に回るとき。`context.Reason`（`Closed`、`Paused`）で見分ける | 触れる |
| `OnPrefabInstanceDestroy` | インスタンスを破棄する直前 | 触れる |
| `DisposeCore` | Screen が破棄されるときに1回 | もう無い |

- フックの中から、画面を呼ぶ、出す、閉じる、はできません。
- 背後に回ったまま閉じるときは、`OnResumedAsync` と `ExitAsync(Closed)` は届きません。片付けは `OnSceneUnload`、`OnPrefabInstanceDestroy`、`DisposeCore` に書きます。
- 寿命に合わせて止めたい処理には、`LifetimeToken`（Session や Screen が閉じるまで）、`SceneToken`（今のシーンがあるまで）、`PrefabInstanceToken`（今のインスタンスがあるまで）を渡します。

## 背後の Session の扱い

背後をどうするかは、呼ばれる側が選びます。

| `BelowMode` | 背後の Session | 向いている画面 |
| --- | --- | --- |
| `Deactivate`（既定） | 非アクティブ化する。閉じるとアクティブに戻る | ふつうの画面 |
| `Unload` | シーンとインスタンスをアンロードする。閉じると再生成する | メモリを多く使う画面 |

```csharp
// Session では
protected override BelowMode BelowMode => BelowMode.Unload;

// 単独で呼ぶ Screen では
protected override BelowMode BelowModeWhenCalledAlone => BelowMode.Unload;
```

- どちらでも、背後の UI とコライダーは押せなくなります（背後の退場と、画面を隠す演出が終わったところで、レイキャスターを切り、UI の選択を外します）。キーやパッドを直接読む処理は、`OnPausedAsync` か `ExitAsync` で自分で止めてください。
- アンロードで消えるのは、シーンとインスタンスです。テクスチャなどのアセットまでメモリから消すには、`Resources.UnloadUnusedAssets()` を呼びます。Addressables から読み込んだプレハブは、アンロードのときに解放されます。
- 背後を見せたまま重ねたい画面は、別の Session にせず、同じ Session の手前の Layer に出します。
- 非アクティブ化すると、コルーチンは止まり、再開しません。Animator は初期状態に戻ります。

## 先読み

重いプレハブは、出す前に読み込んでおけます。

```csharp
var preload = PreloadPrefabs("Screens/MenuTop", "Screens/MenuHeader");
```

`RunAsync` の中から呼びます。読み込んだアセットは、呼んだ Session が閉じるか、戻り値を `Dispose` するまで残ります。その間は、`Resources.UnloadUnusedAssets()` を呼んでも消えません。先読みしていない Screen のプレハブも、出す操作の途中と、出ている間は消えません（背後でアンロードしている間は、消えます）。シーンの先読みはありません。

## 画面を隠す演出

`ITransition` を実装して `SessionOptions` に渡すと、Session を呼ぶときと閉じるときに、画面を隠している間に切り替わります。

```csharp
var options = new SessionOptions { Transition = _fade };
await SessionRoot.RunAsync(new AppSession(), options: options, cancellationToken: destroyCancellationToken);
```

- 画面を隠す `OutAsync` と、見せる `InAsync` の2つを書きます。最初のシーンに置いた、全画面の Canvas の透明度を変えるのが簡単です。
- 実装の例は、サンプルの `Fade.cs` にあります。
- 演出の Canvas の `sortingOrder` は 32700 以上にします。それより下は、各画面の描画の順に使われます。
- 演出を画面ごとに変えるには、`Transition`（単独で呼ぶ Screen では `TransitionWhenCalledAlone`）を上書きします。`ITransition.None` を返すと、演出なしになります。
- Layer の Screen の入れ替えでは、演出は使われません。使うときは `ShowAsync(transition, layer.With(...))` と書きます。
- 演出を使わないと、画面が切り替わる間に、何も無い画面が見えることがあります。

`SessionOptions` では、プレハブとシーンのローダーも選べます。Addressables なら `PrefabLoader = new AddressablePrefabLoader()` です。独自のローダーは、`IPrefabLoader` と `ISceneLoader` を実装して渡します。

`IPrefabLoader` は、読み込んだプレハブを `PrefabHandle` で返します。解放が要るなら、`new PrefabHandle(prefab, () => 解放する処理)` のように、解放する処理を渡します。渡した処理は、その読み込みの分が要らなくなると、1回だけ呼ばれます。読み込めなければ、例外を投げます。

読み込みは、Screen と先読みが、それぞれ頼みます。Screen の分は、プレハブのインスタンスと一緒に解放されます。先読みの分は、Session が閉じるか、先読みを `Dispose` すると解放されます。独自のローダーは、次の4つを守ってください。

- 同じキーを、使われている間にも、読み込みの途中にも、重ねて頼まれます。頼まれるたびに、新しい `PrefabHandle` を返します。前に返した物を使い回すと、読み込みに失敗します。
- 1つが解放されても、同じキーのほかの分のアセットは残します。Addressables は、使われている数を自分で数えます。AssetBundle を直接読む場合のように、数えない仕組みで読むなら、ローダーが数えます。頼まれた時点で1つ足し、例外を投げて終わるときか、解放のときに1つ減らし、0になったらアセットを解放します。
- 使われているキーをもう一度頼まれたら、待たずに返します。待つと、先読みしても、Screen を出すときに待ちます。
- 読み込みの途中でキャンセルされたら、頼まれた1回分だけをやめて、片付けてから `OperationCanceledException` を投げます。キャンセルは、別のスレッドから来ることもあります。最後まで読み込んで返してもよく、返した物はすぐに解放されます。ただし、Screen を出す途中や、再生成の途中なら、返すまでの間、Session が閉じ終わりません。

## DI と一緒に使う

Session の中で共有する物は、Session のシーンに置いたスコープに登録します。Screen のプレハブに置いたスコープは、`OnPrefabInstantiated` の中で、シーンのスコープを親にして組み立てます。VContainer の例です。

```csharp
public sealed class BattleHudScreen : Screen<int>
{
    private readonly Func<LifetimeScope> _getParent;

    public BattleHudScreen(Func<LifetimeScope> getParent)
    {
        _getParent = getParent;
    }

    protected override string GetPrefabKey(int stageId) => "Screens/BattleHud";

    protected override void OnPrefabInstantiated()
    {
        // プレハブの LifetimeScope は、Inspector で Auto Run を切っておく
        var scope = Require<BattleHudScope>();
        scope.parentReference.Object = _getParent();
        scope.Build();
    }
}

// BattleSession の中。再生成のたびに呼ばれるので、そのときのシーンのスコープを渡せる
await ShowAsync(NextLayer, new BattleHudScreen(() => Require<BattleScope>()), stageId);
```

- 注入は、プレハブのコンポーネントの `Awake` より後です。注入された物は、`Start` 以降で使います。
- 呼ばれた Session のスコープの親に、呼んだ側のシーンのスコープを使わないでください。アンロードされることがあります。

## 知っておくこと

- **操作は1つずつ行います。** 画面を呼ぶ、出す、閉じる、の途中に別の操作をすると、`ScreenOperationException` になります。演出の途中にボタンを押されて起きることもあるので、演出の Canvas で入力を遮っておくと安全です。演出の無い切り替えと、キーやパッドの決定は、それでは防げません。ボタンから操作を始める所では、`Context is { IsOperating: false }`（操作の途中ではない）を確かめてから始めます。
- **背後の Session は操作できません。** タイトルへ戻るときのように、まとめて閉じるには、呼ぶときに渡したトークンをキャンセルします。上から順に閉じます。

  ```csharp
  // AppSession の中。タイトルへ戻るボタンには、toTitle.Cancel を渡しておく
  using var toTitle = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
  try
  {
      await CallAsync(new FieldSession(), default, toTitle.Token);
  }
  catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
  {
      // FieldSession と、その上の Session が全部閉じた
  }
  ```

- **例外は、呼んだ側の `await` に届きます。** 開けなかった Session はスタックに残らず、呼んだ側は続けられます。画面を隠す演出を使っていて、呼んだ側がシーンもプレハブも出していなければ、次に何かを出すか、呼んだ側が閉じるまで、画面は隠れたままです。閉じる、背後に回る、最前面に戻る、の途中のフックの例外は、ログに出るだけです。
- **戻るときの再生成に失敗すると、ログに出して、シーンやインスタンスが無いまま再開します。** その間、`HasPrefabInstance` は false になり、`Require<T>()` は例外になります。シーンは、次に Screen を出すときに、もう一度読み込みます。シーンは戻ってインスタンスだけが無い Screen は、新しく作って出し直してください。
- **Canvas の `sortingOrder` は、このパッケージが付け直します。** プレハブやシーンの中での、Canvas どうしの重なり方は変わりません。
  - 付け直すのは、親に Canvas が無い Canvas と、`overrideSorting` を付けた入れ子の Canvas です。`overrideSorting` の無い入れ子の Canvas は、親の Canvas の中で描かれます。World Space の Canvas と、その中の Canvas には触りません。
  - 値の大小は保たれ、同じ値だった Canvas は、付け直した後も同じ値になります。前後をはっきり決めたい Canvas には、違う値を付けてください。
  - Layer の順に重なるのは、Render Mode と、描くカメラと、Sorting Layer が同じ Canvas どうしです。
  - カメラに描く Canvas（Screen Space - Camera）では、付け直すと、Sprite やパーティクル、World Space の Canvas との前後が変わることがあります。前後を決めたい物は、Sorting Layer を分けてください。Sorting Layer には触りません。
  - Layer は、スタック全体で 327 段までです。シーンも、Session ごとに1段使います。付け直す Canvas は、1つのプレハブやシーンに 100 までです。
- **アクティブなシーンは、一番上にある、シーンのアセットを持つ Session のシーンになります。** 照明の設定は、これに従います。
- **どの画面でも出し続ける物（通信中の表示など）は、Session の外に置きます。** 最初のシーンか、`DontDestroyOnLoad` に置いた Canvas を使います。
- **null になりうる物には、型に `?` が付いています。** 自分のファイルの先頭に `#nullable enable` と書くと、null かを確かめずに使った所に、警告が出ます。書かなければ、何も変わりません。
  - 「戻る」のように、答えが無いこともある画面は、結果の型に `?` を付けます。ステージを選ぶ画面なら、`Screen<ValueTuple, Stage?>` です（`Stage` は、ステージを表す自分のクラス）。呼んだ側は、null かを確かめてから使うことになります。
  - 引数の型が参照型（`string` など）のときに、引数を省くと、null が渡ります。有効にしていれば、警告（CS8620）が出るので、引数を渡してください。もう出ている Screen をもう一度渡すときは、引数は使われないので、何を渡しても同じです。
  - この README の例は、有効にしても警告が出ません。`= null!` は、Inspector で、使う前に必ず値を入れるフィールドに付けています。
- **`Layer` という名前の型が自分のプロジェクトにもあるときは、** 別の名前を付けて使います。ファイルの先頭に `using ScreenLayer = Lilja.ScreenManagement.Layer;` と書き、フィールドの型を `ScreenLayer` にします。`var content = NextLayer;` のように、型の名前を書かない所では、何もしなくてよいです。

再生成すると壊れる作りは、普段の `Deactivate` では見つかりません。自分のプロジェクトの Session のベースクラスで `BelowMode` を切り替えられるようにしておくと、確かめるときだけ、背後をいつもアンロードできます。

```csharp
public abstract class GameSession<TArgs, TResult> : Session<TArgs, TResult>
{
    protected sealed override BelowMode BelowMode =>
        DebugSwitches.AlwaysUnloadBelow ? BelowMode.Unload : BelowModeInGame;

    protected virtual BelowMode BelowModeInGame => BelowMode.Deactivate;
}
```

結果の無い `Session<TArgs>` と、単独で呼ぶ Screen（`BelowModeWhenCalledAlone`）にも、同じ物を用意します。

ここに無い細かい動作は、[仕様](https://github.com/kamahir0-lilja/ScreenManagement/tree/main/openspec/specs)と、コードの文書コメントにあります。

## 開発の仕方

このリポジトリの直下が、パッケージを埋め込んだ Unity プロジェクトです。

```bash
npm install                                  # 最初に1回
./scripts/dotnet.sh tool restore             # 最初に1回。整形の道具（CSharpier）を入れる
./scripts/test-unity.sh                      # PlayMode のテスト。1件だけなら PlayMode <テスト名> を付ける
./scripts/dotnet.sh csharpier format --no-cache Packages/com.kamahir0.screen-management
npm run verify                               # 書式、解析、テストをまとめて確かめる。コミットのときにも動く
```

Unity のエディタは `ProjectSettings/ProjectVersion.txt` の版を使います。別の場所にあるときは、環境変数 `UNITY_EDITOR` で指定します。要件を人間が決め、仕様とコードを AI が決める進め方で開発しています。決まりは `docs/workflow.md`、要件は `REQUIREMENTS.md`、書き方は `docs/coding-style.md` にあります。

## ライセンス

[MIT License](LICENSE)
