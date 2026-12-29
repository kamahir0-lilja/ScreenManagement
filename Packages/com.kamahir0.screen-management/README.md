# Lilja Screen Management

[![license](https://img.shields.io/badge/LICENSE-MIT-green.svg)](LICENSE)
![unity-version](https://img.shields.io/badge/unity-6000.0+-blue.svg)

State-driven, declarative screen and dialog management system for Unity.

---

## 📦 インストール方法

### Package Manager (Git URL)

Unity Editorの **Package Manager > [+] > Add package from git URL...** に以下を入力します：

```text
https://github.com/kamahir0-lilja/ScreenManagement.git?path=/Packages/com.kamahir0.screen-management
```

特定のバージョンを指定する場合は、末尾に `#<タグ名またはコミット>` を付加してください。

### manifest.json による導入

プロジェクトの `Packages/manifest.json` の `dependencies` に直接追加することも可能です：

```json
{
  "dependencies": {
    "com.kamahir0.screen-management": "https://github.com/kamahir0-lilja/ScreenManagement.git?path=/Packages/com.kamahir0.screen-management"
  }
}
```

---

## 外部依存関係とセットアップ

本パッケージは以下の外部ライブラリと連携します：
- **UniTask** (`com.cysharp.unitask`) [必須]
- **R3** (`com.cysharp.r3`) [任意]：画面の寿命に紐づく `Lifetime` / `ViewLifetime` が使えるようになります
- **Addressables** (`com.unity.addressables`) [任意]：`AddressablePrefabProvider` が使えるようになります

プロジェクトに外部依存が未導入の場合、Unity Editorのメニューバーからワンクリックで自動導入できます：
- `Lilja > Dependencies > ScreenManagement > Install UniTask`
- `Lilja > Dependencies > ScreenManagement > Install R3`

UniTask が入っていない間、本パッケージのアセンブリはコンパイル対象から外れます。


## 📖 基本的な使い方

```csharp
using Lilja.ScreenManagement;
```

### 考え方

画面を「関数のように呼んで、結果を `await` で受け取る」ためのライブラリです。

- 画面は純粋な C# のクラスです。ビュー（Prefab や Scene）より先に作られ、ビューより長く生きます。
- 開いた画面は、1本のスタックに積まれます。上に別の画面を呼んだ画面は、破棄されずに結果を待ち続けます。

| 部品 | 役割 |
| --- | --- |
| `GameScreenContext` | 画面のスタック1本と、共通の設定（既定のトランジション、アセットの読み込み方） |
| `AwaitableGameScreen<TArgs, TResult>` | 呼んで結果を待つ画面 |
| `GameScreenGroup` と `GameScreen<TArgs>` | グループの中で画面を排他的に切り替える（履歴つき） |
| `GameFlow<TArgs, TResult>` | ビューを持たない進行役。複数の画面呼び出しをひとまとめにする |
| `IViewHandle` | ビューの実体。`PrefabViewHandle` と `SceneViewHandle` を同梱 |
| `ITransition` | 画面の入れ替わりを覆う演出（フェードなど） |
| `Lilja.ScreenManagement.Dialog` | ダイアログ一式 |

### 1. コンテキストを作る

```csharp
var context = GameScreenContext.CreateRoot(transition: new MyFade());
```

| 引数 | 省略したとき |
| --- | --- |
| `transition` | 既定のトランジションが無い状態になります。グループを使う場合は必ず渡してください。演出が要らなければ `ITransition.None` を渡します |
| `prefabProvider` | `Resources` から読み込みます。Addressables を使う場合は `new AddressablePrefabProvider()` を渡します |
| `sceneLoader` | `SceneManager` で加算ロードします。シーンは Build Settings に登録しておきます |

### 2. 呼んで結果を待つ画面

```csharp
public sealed class NameInputScreen : AwaitableGameScreen<string, string>
{
    // Resources/Screens/NameInput.prefab を使う
    protected override IViewHandle ViewHandle => PrefabViewHandle.Default;

    protected override UniTask InitializeAsync(string defaultName, CancellationToken cancellationToken)
    {
        _defaultName = defaultName; // この時点では、ビューはまだありません
        return UniTask.CompletedTask;
    }

    protected override void OnViewLoaded()
    {
        _view.SetName(_defaultName);
        _view.OkButton.onClick.AddListener(OnClickOk);
    }

    protected override void OnViewUnload()
    {
        _view.OkButton.onClick.RemoveListener(OnClickOk);
    }

    private void OnClickOk()
    {
        Complete(_view.Name); // 結果を返して閉じる
    }

    [View]
    private NameInputView _view; // プレハブに付けた MonoBehaviour

    private string _defaultName;
}
```

```csharp
// 呼ぶ側
var name = await new NameInputScreen().CallAsync(context, "ななし");
```

- 画面のインスタンスは使い捨てです。同じインスタンスを2回呼ぶと例外になります。
- 閉じるときは、画面の中から `Complete(result)`、`Fail(exception)`、`Cancel()` のいずれかを呼びます。

### 3. グループの中で画面を切り替える

```csharp
public sealed class MainGroup : GameScreenGroup
{
    protected override void Configure(IGameScreenGroupBuilder builder)
    {
        builder.Register<TitleScreen, ValueTuple>();
        builder.Register<HomeScreen, ValueTuple>();
    }
}

public sealed class TitleScreen : GameScreen<ValueTuple>
{
    // シーン "Title" を使う
    protected override IViewHandle ViewHandle => SceneViewHandle.Default;

    private void OnClickStart()
    {
        Group.SwitchAsync<HomeScreen, ValueTuple>(default).Forget();
    }
}
```

```csharp
// 開始する側。グループが終了するまで待ちます
await new MainGroup().CallAsync<TitleScreen, ValueTuple>(context, default);
```

- 画面の中からは `Group.SwitchAsync`（切り替え）、`Group.SwitchBackAsync`（1つ戻る）、`Group.Complete`（グループを終了）を呼べます。
- `Register<TScreen, TArgs>()` は、引数なしのコンストラクタで画面を作ります。コンストラクタに引数が要る場合は、生成用の関数を渡す `Register` を使います。
- `CallAsync` はハンドルを返します。ハンドルを `await` するとグループの終了まで待ち、`WaitForInitialScreenEnterAsync()` を使うと最初の画面の表示完了まで待ちます。
- グループも使い捨てです。

### 4. フローで画面呼び出しをまとめる

```csharp
var flow = GameFlow.Create<ValueTuple, string>(async (flowContext, _, cancellationToken) =>
{
    var name = await new NameInputScreen().CallAsync(flowContext, "ななし", cancellationToken);
    var ok = await ConfirmDialog.CallAsync(
        flowContext, "確認", $"{name} でよいですか？", cancellationToken: cancellationToken);
    return ok ? name : null;
});

var result = await flow.CallAsync(context, default);
```

クラスとして書く場合は、`GameFlow<TArgs, TResult>` を継承して `RunAsync` を実装します。

### 5. ダイアログ

```csharp
using Lilja.ScreenManagement.Dialog;

var yes = await ConfirmDialog.CallAsync(context, "確認", "保存しますか？");

await SingleButtonDialog.CallAsync(context, "完了", "保存しました。");

var difficulty = await DefaultDialog.Create<int>("難易度")
    .AddText("選んでください。")
    .AddButton("やさしい", 0)
    .AddButton("ふつう", 1)
    .CallAsync(context);
```

プレハブを用意しなくても、既定の見た目で動きます。

---

## 🔁 ライフサイクル

画面 A が画面 B を呼び、B が結果を返して閉じるまでの順番です。

| 順番 | 呼ばれるもの | 補足 |
| --- | --- | --- |
| 1 | A の `ExitAsync`（`ExitType.OnPause`） | A は破棄されません |
| 2 | B の `InitializeAsync(args)` | **ビューはまだありません** |
| 3 | B のビューのロードと `[View]` の注入 | |
| 4 | B の `OnViewLoaded` | ここから `[View]` を使えます |
| 5 | B の `EnterAsync`（`EnterType.OnOpen`） | |
| 6 | （B が `Complete` を呼ぶ） | |
| 7 | B の `ExitAsync`（`ExitType.OnClose`） | |
| 8 | B の `OnViewUnload` | この後、`[View]` は null になります |
| 9 | B の `DisposeCore` | |
| 10 | A の `EnterAsync`（`EnterType.OnResume`） | |
| 11 | `CallAsync` の `await` が結果を返す | |

グループの切り替えでは、旧画面の 7〜9 の後に、新画面の 2〜5 が走ります。

### 知っておくこと

**ビューについて**

- `OnViewLoaded` と `OnViewUnload` は必ず対で呼ばれます。ただし、1つの画面で複数回呼ばれることがあります。下のビューを捨てる画面（`SceneViewHandle` の既定）が上に開くと、下の画面のビューはアンロードされ、上の画面が閉じたときに作り直されるためです。
- そのため、ビューへのイベント購読は `OnViewLoaded` で行い、`OnViewUnload` で外してください。
- 別の画面を `await` で呼んだ後は、呼ぶ前に取り出しておいたビューの参照を使い回さないでください。作り直されている可能性があります。`[View]` のフィールドは入れ直されます。
- `[View]` は、ビュー配下から**型だけ**で探し、最初に見つかった1つを入れます。同じ型のコンポーネントが複数ある場合、どれが入るかはヒエラルキーの並び順で決まります。画面ごとに専用の View コンポーネントを1つ置き、それを `[View]` で受ける形を推奨します。見つからないときは警告ログが出ます。
- `PrefabViewHandle.Default` のキーは `Screens/{クラス名から末尾の Screen を除いた名前}`、`SceneViewHandle.Default` のシーン名は `{クラス名から末尾の Screen を除いた名前}` です。
- `SceneViewHandle` は、既定で下の画面のビューをアンロードします。残したい場合は `new SceneViewHandle(sceneName, unloadsAncestors: false)` とします。

**片付けについて**

- ビューに関する片付けは `OnViewUnload` に、画面が持つ資源の片付けは `DisposeCore` に書いてください。どちらも、画面が閉じられるときに必ず呼ばれます。
- **`ExitAsync(OnClose)` に片付けを書かないでください。** 画面がまとめて閉じられるとき、`ExitAsync(OnClose)` が呼ばれるのは一番上の画面だけです。途中の画面は `ExitAsync(OnPause)` の状態のまま破棄されます。`ExitAsync` は退場の演出を書く場所です。
- 閉じる途中で `ExitAsync`、`OnViewUnload`、`DisposeCore` が例外を投げた場合、例外をログに出して、閉じる処理を最後まで続けます（下のビューの復元と、呼び出し元の再開まで行います）。グループの切り替えで旧画面の `ExitAsync` が例外を投げた場合だけは扱いが違います（下の「グループについて」を参照）。

**まとめて閉じられる場合について**

- 下の画面が完了したり、外側のグループが切り替わったりすると、その上に載っている画面はまとめて閉じられます。
- まとめて閉じられた画面やグループを待っていた `await` は、`OperationCanceledException` で終わります。

**グループについて**

- グループの `await` は、グループの画面を閉じて呼び出し元を再開した後に返ります。
- `SwitchAsync` は、そのグループの現在の画面を差し替えます。現在の画面の上に別の画面（ダイアログや内側のグループ）が載っている場合は、それらもまとめて閉じます。
- 旧画面を閉じ始めた後に切り替えが失敗した場合、グループは失敗として終了し、例外が `SwitchAsync` と `CallAsync` の両方の `await` 側に返ります。旧画面の `ExitAsync` が例外を投げた場合と、切り替え先の画面を開けなかった場合が該当します（キャンセルの場合は、キャンセルとして終了します）。終了したグループの `SwitchAsync` は例外になります。
- 登録されていないキーへの `SwitchAsync` は例外になり、現在の画面と履歴は変わりません。
- `SwitchBackAsync` は、戻る履歴が無いときはグループを正常終了します。戻り先の画面は、前回の引数で作り直されます。

**トランジションについて**

- `ITransition` は、`OutAsync` で画面を覆い、`InAsync` で覆いを外します。退場する側が覆い、入場する側が外します。
- 画面は `EnterAsync` / `ExitAsync` の中で `context.Transition.PlayAsync(...)` を呼んで、再生のタイミングを自分で決められます。呼ばなければ、`EnterAsync` / `ExitAsync` の後に自動で再生されます。
- 使われるトランジションは次の順で決まります。`null` は「コンテキストの既定を使う」、`ITransition.None` は「演出なし」の意味です。

| 場面 | 使われるもの |
| --- | --- |
| `AwaitableGameScreen` を呼ぶ・閉じる | 画面の `OverrideTransition`。**既定は `ITransition.None`** です。コンテキストの既定を使いたい場合は `null` を返すようにします |
| グループを開始する・終了する | グループの `OverrideTransition(transition)`。未指定ならコンテキストの既定 |
| グループの中で切り替える | `OverrideTransition<TFrom, TTo>(transition)` で登録した組。未登録ならコンテキストの既定 |
| フローを呼ぶ・終わる | コンテキストの既定 |

---

## ⚠️ 既知の制限

- **画面を開く・閉じる操作は直列化されていません。** 多重実行を防いでいるのは `SwitchAsync` 同士だけです。ボタンの二度押しで `CallAsync` が2回走らないよう、利用側でボタンを無効にするなどの対処をしてください。遷移の演出中もボタンは押せます。
- **切り替えの途中で走るライフサイクル（`InitializeAsync` / `EnterAsync` / `ExitAsync`）の中で、同じコンテキストの `SwitchAsync` を `await` しないでください。** 終わらなくなります。`.Forget()` で投げれば、進行中の切り替えの後に実行されます。
- **フローを呼ぶと、コンテキストの既定のトランジションで画面が覆われます。** フローの中で開く画面が `OverrideTransition` を既定（`ITransition.None`）のままにしていると、覆いはフローが終わるまで外れません。フローの中で開く画面は、`OverrideTransition` が `null` を返すようにしてください。
- **フローがまとめて閉じられても、フローの処理（`RunAsync`）は自動では止まりません。** フローの中で待っていた画面呼び出しは `OperationCanceledException` で終わりますが、それ以外（時間待ちなど）を待っている処理は続きます。
- **`PreloadViewAsync` で先読みだけして開かなかった画面のアセットは、解放する手段がありません。**
- 画面やビューの寿命に紐づく `CancellationToken` はありません。`EnterAsync` などに渡されるトークンは、呼び出し時に渡されたものです。R3 を導入している場合は `Lifetime` / `ViewLifetime` に破棄処理を登録できます。

---

## 🛠️ 開発・検証方法

本リポジトリ自体が独立したUnityプロジェクトになっています。Unity Hubから本リポジトリのルートフォルダを開くことで、開発および動作確認が可能です。

- 配布対象パッケージ本体: `Packages/com.kamahir0.screen-management/` (Embedded Package)
- 開発・動作検証用コード: `Assets/Development/`

### テスト

PlayMode テストを `Packages/com.kamahir0.screen-management/Tests/Runtime/` に置いています。**Window > General > Test Runner** の PlayMode から実行します。

- テストのアセンブリは、UniTask が入っているときだけコンパイルされます。本リポジトリのプロジェクトで実行する場合は、上記のメニューから UniTask を導入してください。
- 本パッケージを Git URL やパスで参照している別のプロジェクトで実行する場合は、そのプロジェクトの `Packages/manifest.json` に `"testables": ["com.kamahir0.screen-management"]` を追加します。本リポジトリのように埋め込みパッケージとして開いている場合は不要です。
- Scene 画面のテストは、同梱のテスト用シーン（`Tests/Runtime/Scenes/`）を、実行の間だけ Build Settings に登録します。

---

## 📄 ライセンス

[MIT License](LICENSE)
