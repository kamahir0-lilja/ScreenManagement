# Lilja Screen Management

[![license](https://img.shields.io/badge/LICENSE-MIT-green.svg)](LICENSE)
![unity-version](https://img.shields.io/badge/unity-7000.0+-blue.svg)

Unity の画面遷移を、関数の呼び出しのように書くためのパッケージです。画面を呼び、その場で `await` し、結果を受け取ります。
呼ばれる画面は、どこから呼ばれたかを知らずに、自分のことだけを書けます。待っている間は、背後の画面のシーンとプレハブをアンロードして、メモリを空けることもできます。

```csharp
var stageId = await CallAsync(new TitleSession(), "はじめる", cancellationToken);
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
| Session | 引数を渡して呼び、結果を待つ単位。シーンを1つ持つ。呼ぶと、スタックの一番上に入る |
| Screen | Session の中に出す画面。プレハブを1つ持つ。起きたことを、Session に知らせる |
| Layer | 重なりの位置。スタック全体で、奥から何段目か、だけを表す値。この README では「段」とも書く。1つの段に、Session のシーンか、Screen が1つ入る。Unity の GameObject のレイヤーとは別の物 |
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

- **Session は、呼ばれてから、`Complete` を呼ぶまで生きます。** 引数を渡して呼ばれ、`StartAsync` で始まり、`Complete(結果)` で結果を返して閉じます。`StartAsync` が終わっても、`Complete` を呼ぶまでは開いたままです。結果を返すのは、Session だけです。
- **Screen は、Session が出している間だけ、そこにあります。** 自分では終わりません。Session が閉じるか入れ替えたときと、Session 自身が閉じるときに、閉じます。属する Session と、出ている Layer は、その間ずっと同じです。ヘッダーや HUD のように、Session と始まりも終わりも同じ Screen もあれば、ポップアップのように、途中で出て閉じる Screen もあります。
- **Screen は、起きたことを Session に知らせるだけです。** 次にどうするかは、Session が決めます。
- **Layer は、画面ではなく、ただの位置です。** 作る、閉じる、はありません。
- **シーンとインスタンスは、画面の見た目です。** 背後にいる間に、メモリを空けるためにアンロードされることがあります。その間も画面は出たままで、最前面に戻ると、見た目だけが再生成されます。
- **Session と Screen は、使い捨てです。** 閉じた物と、出すのに失敗した物は、もう一度使えません。そのたびに、新しく `new` します。

Session と Screen には、同じ形のフックがあります。

| | Session | Screen |
| --- | --- | --- |
| 引数を、自分の状態にする（1回） | `InitializeAsync` | `InitializeAsync` |
| 見た目ができた（再生成のたび） | `OnSceneLoaded` | `OnPrefabInstantiated` |
| 前面に出る、背後に回る | `EnterAsync`、`ExitAsync` | `EnterAsync`、`ExitAsync` |
| 始まり（1回。画面を出したり、呼んだりできる） | `StartAsync` | 無い |
| 終わり | `Complete` で閉じる。最後に `DisposeCore` | Session が閉じる。最後に `DisposeCore` |

Session に起きたこと（背後に回る、最前面に戻る、閉じるなど）は、出ている Screen にも届きます。順は[フックの一覧](#フックの一覧)にあります。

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
    protected override async UniTask StartAsync(CancellationToken cancellationToken)
    {
        // TitleSession は、次の節で書く
        var stageId = await CallAsync(new TitleSession(), "はじめる", cancellationToken);
        Debug.Log($"ステージ {stageId} を始める");
        // 閉じる。呼ばないと、開いたままになる
        Complete();
    }
}
```

- 最初のシーンは、アンロードされずに残ります。EventSystem のように、どの画面でも使う物は、このシーンに置きます。AudioListener も、このシーンだけに置きます。
- `CallAsync` を呼べるのは、Session と Screen の中からだけです。呼ぶ Session は、そのたびに `new` します。
- 同時に動かすルートは、1つにしてください。作り直すときは、上の例のようにトークンを渡して、前のルートを終わらせます。終わらせずに捨てたルートの物は、メモリに残ります。

### 画面を1つ出す

`Session<引数, 結果>` を継承し、始めにすることを `StartAsync` に書きます。`Complete` に渡した値が、結果になります。画面は、`Screen<引数>` を継承して書き、Session が出します。

```csharp
// Session。画面を1つ出して、ボタンが押されたら、結果を返して閉じる
public sealed class TitleSession : Session<string, int>
{
    private string _label = "";

    // 引数を、自分の状態にする
    protected override UniTask InitializeAsync(string label, CancellationToken cancellationToken)
    {
        _label = label;
        return UniTask.CompletedTask;
    }

    protected override UniTask StartAsync(CancellationToken cancellationToken)
    {
        var title = new TitleScreen();
        // 押されたら、番号を結果にして閉じる。タイトルも一緒に閉じて、呼んだ側の await が再開する
        title.StartPressed += Complete;
        return ShowAsync(NextLayer, title, _label);
    }
}

// Session の中に出す画面。押されたことを知らせるだけで、次にどうなるかは知らない
public sealed class TitleScreen : Screen<string>
{
    public event Action<int>? StartPressed;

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
        view.StartButton.onClick.AddListener(() => StartPressed?.Invoke(3));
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
- 引数は、`InitializeAsync` と `GetPrefabKey` に届きます。引数や結果が要らなければ、引数の型は `ValueTuple` にし、結果の型は書きません（`Session<引数>`）。
- **画面で起きたことを Session に知らせる方法は、決めていません。** この README は、C# の `event` で書いています。pub/sub でも、Session のメソッドを渡す形でも、プロジェクトに合う物を使ってください。
- **`Complete` は、どこから何度呼んでも構いません。** 有効なのは、最初の1回だけです。画面が切り替わる途中なら、終わってから閉じます。結果の無い `Session<引数>` では、`Complete()` と書きます。
- 続けて呼ぶ Session（上の `AppSession`）は、自分では何も出さないようにします。何か出していると、呼んだ画面が閉じて次を呼ぶまでの間に、それが一瞬見えます。
- Screen の中からも、Session を呼べます。ボタンから呼ぶときは、次のように書きます。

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

- ボタンから始めた処理の例外は、Session を呼んだ側には届かず、ログに出ます。Session は、そのまま続きます。ただし、Layer の Screen を入れ替える途中で失敗すると、前の Screen はもう閉じているので、その Layer は空になります（プレハブを読み込めなかったときだけは、前の Screen が残ります）。Session を終わらせるなら、受け止めて `Fail` に渡します。Session は閉じ、呼んだ側の `await` に、その例外が届きます。

### シーンを持つ Session

シーンを持つ Session は、`GetSceneName` でシーンの名前を返します。

```csharp
public sealed class BattleSession : Session<int, bool>
{
    private int _stageId;

    protected override UniTask InitializeAsync(int stageId, CancellationToken cancellationToken)
    {
        _stageId = stageId;
        return UniTask.CompletedTask;
    }

    // Build Profiles のシーンの一覧に登録しておく
    protected override string GetSceneName(int stageId) => $"Battle{stageId}";

    protected override async UniTask StartAsync(CancellationToken cancellationToken)
    {
        await ShowAsync(NextLayer, new BattleHudScreen(), _stageId);
        // Session の Require は、シーンの中から探す
        Complete(await Require<BattleDirector>().PlayAsync(cancellationToken));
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

- 順番の決まった流れは、上の例のように、`StartAsync` に上から順に書けます。最後に `Complete` を呼びます。画面を隠す演出を使うなら、長く待つ前に Screen を1つ出しておきます。何も出さずに待つと、その間は隠れたままです（[画面を隠す演出](#画面を隠す演出)）。
- `GetSceneName` を上書きしない Session には、空のシーンが作られます。`GetSceneName` が呼ばれるのは、`InitializeAsync` の後です。読み込んだデータで、シーンを選べます。
- Session のシーンにカメラを置くなら、最初のシーンのカメラより手前に描かれる設定にします。

### Screen を重ねる画面

ヘッダーを出したまま中身だけを入れ替えるときや、ポップアップを重ねるときは、1つの Session の中で、Screen ごとに重なりの位置（Layer）を決めて出します。

```csharp
public sealed class MenuSession : Session<ValueTuple>
{
    // StartAsync の最初で決める
    private Layer _contentLayer;

    // 画面が切り替わる途中か、確認が出ているときは、ボタンが押されても何もしない
    private bool IsBusy =>
        Context is not { IsOperating: false } || Screens is [.., ConfirmScreen];

    protected override UniTask StartAsync(CancellationToken cancellationToken)
    {
        // 重なりの位置を決める。ヘッダーは、中身の1つ手前
        _contentLayer = NextLayer;
        var headerLayer = _contentLayer.Next;

        // 2つの Layer に、まとめて出す
        return ShowAsync(
            _contentLayer.With(CreateTop()),
            headerLayer.With(new MenuHeaderScreen(), "メニュー")
        );
    }

    private MenuTopScreen CreateTop()
    {
        var top = new MenuTopScreen();
        top.CharacterPressed += ShowCharacter;
        top.QuitPressed += () => QuitAsync().Forget();
        return top;
    }

    // 中身だけを入れ替える。ヘッダーは出たまま
    private void ShowCharacter()
    {
        var character = new CharacterScreen();
        character.BackPressed += () => ShowContent(CreateTop());
        ShowContent(character);
    }

    private void ShowContent(Screen<ValueTuple> screen)
    {
        if (!IsBusy)
        {
            ShowAsync(_contentLayer, screen).Forget();
        }
    }

    // 今の一番手前に確認を出して、答えが出たら閉じる
    private async UniTaskVoid QuitAsync()
    {
        if (IsBusy)
        {
            return;
        }

        var layer = NextLayer;
        var confirm = new ConfirmScreen();
        await ShowAsync(layer, confirm, "やめますか？");
        var isYes = await confirm.WaitForAnswerAsync(LifetimeToken);
        // 別の操作の途中に答えが来たら、終わるのを待ってから閉じる
        await UniTask.WaitUntil(
            () => IsTop && Context is { IsOperating: false },
            cancellationToken: LifetimeToken
        );
        await CloseScreenAsync(layer);
        if (isYes)
        {
            Complete();
        }
    }
}

public sealed class MenuTopScreen : Screen<ValueTuple>
{
    public event Action? CharacterPressed;
    public event Action? QuitPressed;

    protected override string GetPrefabKey(ValueTuple args) => "Screens/MenuTop";

    protected override void OnPrefabInstantiated()
    {
        var view = Require<MenuTopView>();
        view.CharacterButton.onClick.AddListener(() => CharacterPressed?.Invoke());
        view.QuitButton.onClick.AddListener(() => QuitPressed?.Invoke());
    }
}
```

確認のポップアップのように、答えが1つ決まったら閉じる小さな画面は、答えを待つメソッドを、その画面に書いておくと使いやすくなります。続けて使う画面は、上のように、イベントで知らせます。

```csharp
public sealed class ConfirmScreen : Screen<string>
{
    private readonly UniTaskCompletionSource<bool> _answer = new();
    private string _question = "";

    public UniTask<bool> WaitForAnswerAsync(CancellationToken cancellationToken) =>
        _answer.Task.AttachExternalCancellation(cancellationToken);

    protected override string GetPrefabKey(string question) => "Screens/Confirm";

    protected override UniTask InitializeAsync(string question, CancellationToken cancellationToken)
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
```

画面の知らせを `await` で待つときは、上の例のように、トークンを付けます。付けないと、知らせが来ないまま閉じたときに、待っている処理が終わりません。ふつうは Session の `LifetimeToken` を付けます。待っている Screen が、Session より先に閉じることもあるなら、代わりに `screen.LifetimeToken` を付けます。Screen が閉じると、待っている所に `OperationCanceledException` が届きます。

| 書き方 | すること |
| --- | --- |
| `NextLayer` | 出ている中で一番手前の Screen の、次の段。Screen が無ければ、シーンの次の段 |
| `layer.Next` | その1つ手前の段 |
| `ShowAsync(layer, screen, args)` | Layer に Screen を出す。前からあった Screen は、閉じて破棄する |
| `ShowAsync(a.With(...), b.With(...))` | 複数の Layer に、まとめて出す |
| `CloseScreenAsync(layer)` | Layer に出ている Screen を、閉じて破棄する |
| `Screens` | 出ている Screen の一覧。奥から手前の順 |

**`NextLayer` は、読むだけでは進みません。** Screen を出すまで、何度読んでも同じ段です。いくつかの段を先に決めるときは、上の例のように `Next` でたどります。

- `NextLayer` を2回読んで、別々に出すと、どちらも同じ段なので、後の Screen が前の Screen を閉じます。例外にはならないので、前の Screen は、気付かないうちに消えます。その Screen の知らせを待っている処理は、`screen.LifetimeToken` を付けていなければ、止まったままになります。1回の `ShowAsync` にまとめて渡したときは、例外で分かります。
- 中身だけを出した時点の `NextLayer` は、ヘッダー用に決めた段と同じです。先にそこへポップアップを出すと、ヘッダーを出したときに閉じます。中身とヘッダーは、上の例のように、先にまとめて出します。
- Layer は、取った Session の中だけで使います。別の Session に渡しても、間違いだと分からないことがあります。
- 出した Screen を、しばらく後に閉じるときは、`screen.Layer` を使います。閉じた後は null になるので、後から同じ段に出た別の Screen を、間違って閉じません。上の例の確認は、先に閉じると待っている所がキャンセルになるので、取った Layer のままで閉じています。

同じポップアップを二重に出したくないときは、上の例のように `Screens` で確かめます。`Screens is [.., ConfirmScreen]` は、一番手前が `ConfirmScreen` なら true です。

もう出ている Screen を、同じ Layer にもう一度渡すと、そのまま残ります（引数は使いません）。中身の Screen と、出したままの枠を、毎回まとめて渡せます。

共通の背景は、一番奥の段に出すほかに、Session のシーンに Canvas を置くだけでも出せます。シーンの Canvas は、その Session のどの Screen よりも奥に描かれます。

**同じ Session の中で重ねた Screen は、奥の Layer への入力を止めません。** ポップアップのプレハブには、全画面の Image（`raycastTarget` を有効にする。透明でもよい）を敷いて、奥への入力を遮ってください。キーやパッドで操作する UI なら、奥の Screen の CanvasGroup の `interactable` も切ります。

## 残る物と消える物

Session を呼ぶと、呼んだ側は背後に回ります。呼ばれた側が、背後をアンロードすると決めていると（[`BelowMode.Unload`](#背後の-session-の扱い)）、背後のシーンとインスタンスだけが消えます。画面は出たままで、Session と Screen は生きています。

| 残る物 | 消える物 |
| --- | --- |
| Session と Screen の本体（C# のオブジェクト）と、そのフィールド | シーンと、プレハブのインスタンス |
| Session と Screen のメソッドの中で、待っている `await` の続き | その上の MonoBehaviour と、その中で待っている処理 |
| | シーンやプレハブに置いた DI のスコープと、そこから取り出した物 |

最前面に戻るときに、シーンとインスタンスは再生成されます。中身は、最初に作ったときの状態です。ここから、次の決まりが出ます。

- **呼んで待つのは、Session か Screen の本体にする。** プレゼンターなどの MonoBehaviour は、起きたことを Session や Screen に知らせるだけにします。先の `BattleDirector.PlayAsync` のように、MonoBehaviour の処理を待ってよいのは、その間に背後へ回らない画面だけです。
- **引数は、`InitializeAsync` で自分の状態（フィールド）にする。** 1回だけ呼ばれます。データを読み込むのも、ここです。再生成しても、フィールドはそのまま残ります。
- **`OnSceneLoaded` と `OnPrefabInstantiated` には、今の状態を見た目に映すことだけを書く。** 最初と、再生成のたびに呼ばれます。最初だけの処理を分けなくてよいように、引数は渡されません。コンポーネントの受け取り直しと、イベントの登録も、ここで行います。値を変えたときは、そのつど映します。
- **Session と Screen の実体は、`new` するか、アンロードされないスコープから取り出す。**

```csharp
// 引数は、セーブデータの番号
public sealed class FieldSession : Session<int>
{
    private int _winCount;

    protected override string GetSceneName(int slot) => "Field";

    // 引数を、自分の状態にする。読み込みもここに書く。1回だけ呼ばれる
    protected override async UniTask InitializeAsync(int slot, CancellationToken cancellationToken)
    {
        _winCount = await SaveData.LoadWinCountAsync(slot, cancellationToken);
    }

    // 今の状態を、シーンに映す。最初と、再生成のたびに呼ばれる
    protected override void OnSceneLoaded()
    {
        var director = Require<FieldDirector>();
        director.ShowWinCount(_winCount);
        // MonoBehaviour は、敵に当たったことを知らせるだけ
        director.EnemyTouched += stageId => BattleAsync(stageId).Forget();
    }

    private async UniTaskVoid BattleAsync(int stageId)
    {
        if (Context is not { IsOperating: false })
        {
            return;
        }

        // この間に Field のシーンがアンロードされても、ここから再開する
        if (await CallAsync(new BattleSession(), stageId, LifetimeToken))
        {
            _winCount++;
            Require<FieldDirector>().ShowWinCount(_winCount);
        }
        else
        {
            Complete();
        }
    }
}
```

## フックの一覧

必要な物だけを上書きします。`On` で始まるフックは、過去形が「直後。もう使える」、原形が「直前。まだ使える」です。

**Session**

| フック | いつ呼ばれるか | シーンに触れるか |
| --- | --- | --- |
| `InitializeAsync` | 呼ばれたときに1回。引数を受け取る | まだ無い |
| `OnSceneLoaded`（待つ処理は `OnSceneLoadedAsync`） | シーンができた直後。再生成のたびに呼ばれる | 触れる。`Start` はまだ走っていない |
| `EnterAsync` | 最初の `OnSceneLoaded` の後と、最前面に戻ったとき。中の Screen の `EnterAsync` より前。`context.Reason`（`Opened`、`Resumed`）で見分ける。シーンが再生成されたかは `context.IsReloaded` | 触れる |
| `StartAsync` | 最初の `EnterAsync` の後に1回。ここから、画面を出したり、呼んだりできる | 触れる |
| `ExitAsync` | 閉じるときと、背後に回るとき。中の Screen の `ExitAsync` より後。`context.Reason`（`Closed`、`Paused`）で見分ける | 触れる |
| `OnSceneUnload` | シーンをアンロードする直前 | 触れる |
| `DisposeCore` | Session が破棄されるときに1回。`InitializeAsync` で失敗したときも呼ばれる | もう無い |

**Screen**

| フック | いつ呼ばれるか | インスタンスに触れるか |
| --- | --- | --- |
| `InitializeAsync` | 出すときに1回。引数を受け取る | まだ無い |
| `OnPrefabInstantiated`（待つ処理は `OnPrefabInstantiatedAsync`） | インスタンスができた直後。再生成のたびに呼ばれる | 触れる。`Start` はまだ走っていない |
| `EnterAsync` | Layer に出たときと、最前面に戻ったとき。`context.Reason`（`Opened`、`Resumed`）で見分ける。再生成されたかは `context.IsReloaded` | 触れる |
| `ExitAsync` | 閉じるときと、背後に回るとき。`context.Reason`（`Closed`、`Paused`）で見分ける | 触れる |
| `OnPrefabInstanceDestroy` | インスタンスを破棄する直前 | 触れる |
| `DisposeCore` | Screen が破棄されるときに1回 | もう無い |

Session と Screen を合わせた順は、次のとおりです。フックは1つずつ呼ばれ、待てるフックは、終わるのを待ってから次へ進みます。`StartAsync` だけは、待たれません。

| 起きたこと | 届く順 |
| --- | --- |
| 呼ばれる | 呼んだ側が背後に回ってから、`InitializeAsync`、`OnSceneLoaded`、`EnterAsync`（`Opened`）、`StartAsync` |
| Screen をまとめて出す | 奥の Screen から1つずつ、`InitializeAsync` と `OnPrefabInstantiated`。全部そろってから、奥の Screen から順に `EnterAsync`（`Opened`） |
| 背後に回る | 手前の Screen から順に `ExitAsync`（`Paused`）、最後に Session の `ExitAsync`（`Paused`） |
| 背後でアンロードされる | 手前の Screen から順に `OnPrefabInstanceDestroy`、最後に Session の `OnSceneUnload` |
| 再生成される | 最初に Session の `OnSceneLoaded`、奥の Screen から順に `OnPrefabInstantiated` |
| 最前面に戻る | 最初に Session の `EnterAsync`（`Resumed`）、奥の Screen から順に `EnterAsync`（`Resumed`） |
| 閉じる | 手前の Screen から順に `ExitAsync`（`Closed`）、その次に Session の `ExitAsync`（`Closed`）。その後、手前の Screen から1つずつ、`OnPrefabInstanceDestroy` と `DisposeCore`。最後に Session の `OnSceneUnload` と `DisposeCore` |

- `CallAsync`、`ShowAsync`、`CloseScreenAsync` は、`StartAsync` のほかのフックの中からは呼べません。フックの中で出した知らせも、受け取った側の続きは、同じフックの中で走ります。続きで画面を替えるなら、前の操作が終わるのを待ってから始めます（[知っておくこと](#知っておくこと)）。
- 背後に回ったまま閉じるときは、`EnterAsync`（`Resumed`）と `ExitAsync`（`Closed`）は届きません。片付けは `OnSceneUnload`、`OnPrefabInstanceDestroy`、`DisposeCore` に書きます。
- 寿命に合わせて止めたい処理には、`LifetimeToken`（Session や Screen が閉じるまで）、`SceneToken`（今のシーンがあるまで）、`PrefabInstanceToken`（今のインスタンスがあるまで）を渡します。

## 背後の Session の扱い

背後をどうするかは、呼ばれる側が選びます。

| `BelowMode` | 背後の Session | 向いている画面 |
| --- | --- | --- |
| `Deactivate`（既定） | 非アクティブ化する。閉じるとアクティブに戻る | ふつうの画面 |
| `Unload` | シーンとインスタンスをアンロードする。閉じると再生成する | メモリを多く使う画面 |

```csharp
// 呼ばれる Session の中
protected override BelowMode BelowMode => BelowMode.Unload;
```

- どちらでも、背後の UI とコライダーは押せなくなります（背後の退場と、画面を隠す演出が終わったところで、レイキャスターを切り、UI の選択を外します）。キーやパッドを直接読む処理は、`ExitAsync` で自分で止めてください。
- アンロードで消えるのは、シーンとインスタンスです。テクスチャなどのアセットまでメモリから消すには、`Resources.UnloadUnusedAssets()` を呼びます。Addressables から読み込んだプレハブは、アンロードのときに解放されます。
- 背後を見せたまま重ねたい画面は、別の Session にせず、同じ Session の手前の Layer に出します。
- 非アクティブ化すると、コルーチンは止まり、再開しません。Animator は初期状態に戻ります。

## 先読み

重いプレハブは、出す前に読み込んでおけます。

```csharp
var preload = PreloadPrefabs("Screens/MenuTop", "Screens/MenuHeader");
```

`StartAsync` から後で呼びます。読み込んだアセットは、呼んだ Session が閉じるか、戻り値を `Dispose` するまで残ります。その間は、`Resources.UnloadUnusedAssets()` を呼んでも消えません。先読みしていない Screen のプレハブも、出す操作の途中と、出ている間は消えません（背後でアンロードしている間は、消えます）。シーンの先読みはありません。

## 画面を隠す演出

`ITransition` を実装して `SessionOptions` に渡すと、Session を呼ぶときと閉じるときに、画面を隠している間に切り替わります。

```csharp
var options = new SessionOptions { Transition = _fade };
await SessionRoot.RunAsync(new AppSession(), options: options, cancellationToken: destroyCancellationToken);
```

- 画面を隠す `OutAsync` と、見せる `InAsync` の2つを書きます。最初のシーンに置いた、全画面の Canvas の透明度を変えるのが簡単です。
- **画面が見えるのは、呼ばれた Session が最初の Screen を出し終えたときか、`StartAsync` が終わったときの、早い方です。** 何も出さずに、`StartAsync` の中で長く待つ（通信など）と、その間は隠れたままです。待っている間も見せたいなら、先に Screen を出します。`StartAsync` が終わっても、`GetSceneName` で選んだシーンも、プレハブのある Screen も無ければ、見せる物が無いので、隠れたままです。
- 実装の例は、サンプルの `Fade.cs` にあります。
- 演出の Canvas の `sortingOrder` は 32700 以上にします。それより下は、各画面の描画の順に使われます。
- 演出を画面ごとに変えるには、Session の `Transition` を上書きします。`ITransition.None` を返すと、演出なしになります。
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
await ShowAsync(NextLayer, new BattleHudScreen(() => Require<BattleScope>()), _stageId);
```

- 注入は、プレハブのコンポーネントの `Awake` より後です。注入された物は、`Start` 以降で使います。
- 呼ばれた Session のスコープの親に、呼んだ側のシーンのスコープを使わないでください。アンロードされることがあります。

## 知っておくこと

- **`Complete` を呼ぶまで、Session は閉じません。** 呼び忘れると、呼んだ側の `await` が戻りません。例外も警告も出ません。`StartAsync` に上から順に書くときは、途中で `return` する所も含めて、どの道を通っても最後に `Complete` を呼ぶようにします。ただし、`finally` には書きません。例外が出たときも、結果を返して正常に終わったことになります。
- **閉じ始めた後も、`StartAsync` の残りは走ります。** `Complete` を呼んだときも、外からキャンセルされたときも、同じです。渡されたトークンは、キャンセルされています（画面が切り替わる途中なら、切り替えが終わった時点で、続きが走る前に、キャンセルされます）。`CallAsync` にそのトークンを渡しておけば、次の呼び出しはキャンセルで終わります。Screen を出す前や、もう無いかもしれない物に触る前には、`cancellationToken.ThrowIfCancellationRequested()` と書くと、そこで止まります。書かずに出そうとすると、閉じた Session なので `ScreenOperationException` がログに出ます。
- **操作は1つずつ行います。** 画面を呼ぶ、出す、閉じる、の途中に別の操作をすると、`ScreenOperationException` になります。
- **連打の防ぎ方は、プロジェクトのやり方に任せています。** ボタンは、演出の途中にも、続けて2回も押されます。このパッケージは、ぶつかった操作を断るだけで、待たせたり、捨てたりはしません。
  - 途中の押下を捨てるなら、`Context is { IsOperating: false }`（操作の途中ではない）を確かめてから始めます。この README の例は、この形です。
  - 演出の Canvas で入力を遮っておくと、演出の途中は押せません。演出の無い切り替えと、キーやパッドの決定は、それでは防げません。
  - 前の処理が終わるまで次の押下を受け付けない仕組み（R3 など）を使っているなら、それに任せる手もあります。このパッケージと組み合わせた動作は、確かめていません。
  - 捨てられては困る操作（答えの出た確認を閉じるなど）は、前の操作が終わるのを待ってから始めます。同時にいくつ待っていても、1つずつ始まります。`IsTop` も見るのは、背後に回っている間は、操作の途中でなくても断られるからです。

  ```csharp
  // Session の中。サーバーからの知らせなど、いつ来るか分からない物を出す
  private async UniTask ShowNoticeAsync(string message)
  {
      await UniTask.WaitUntil(
          () => IsTop && Context is { IsOperating: false },
          cancellationToken: LifetimeToken
      );
      // 待っている間に、ほかの画面が出ているかもしれないので、NextLayer は、待った後に読む
      await ShowAsync(NextLayer, new NoticeScreen(), message);
  }
  ```

- **背後の Session は操作できません。** タイトルへ戻るときのように、まとめて閉じるには、呼ぶときに渡したトークンをキャンセルします。上から順に閉じます。

  ```csharp
  // AppSession の StartAsync の中。タイトルへ戻るボタンには、toTitle.Cancel を渡しておく
  while (true)
  {
      await CallAsync(new TitleSession(), "はじめる", cancellationToken);
      using var toTitle = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
      try
      {
          await CallAsync(new FieldSession(), default, toTitle.Token);
      }
      catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
      {
          // FieldSession と、その上の Session が全部閉じた。もう一度、タイトルから始める
      }
  }
  ```

- **時間切れで待つのをやめるには、UniTask の `CancelAfterSlim` を使います。** `CancellationTokenSource.CancelAfter` は、別のスレッドでキャンセルするので、待っていた所の続きも、そのスレッドで走ることがあります。
- **始まるまでのフックと、`StartAsync` の例外は、呼んだ側の `await` に届きます。** Session は閉じます。`Complete` を呼んだ後に `StartAsync` が投げた例外は、ログに出ます。開けなかった Session はスタックに残らず、呼んだ側は続けられます。画面を隠す演出を使っていて、呼んだ側がシーンもプレハブも出していなければ、次に何かを出すか、呼んだ側が閉じるまで、画面は隠れたままです。閉じる、背後に回る、最前面に戻る、の途中のフックの例外は、ログに出るだけです。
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
  - 「戻る」のように、答えが無いこともある Session は、結果の型に `?` を付けます。ステージを選ぶ Session なら、`Session<ValueTuple, Stage?>` です（`Stage` は、ステージを表す自分のクラス）。呼んだ側は、null かを確かめてから使うことになります。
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

結果の無い Session は、`GameSession<TArgs, ValueTuple>` を継承して、`Complete(default)` で閉じます。`Complete()` と書きたければ、`Session<TArgs>` を継承した物も用意します。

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
