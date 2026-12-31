# Lilja Screen Management

[![license](https://img.shields.io/badge/LICENSE-MIT-green.svg)](LICENSE)
![unity-version](https://img.shields.io/badge/unity-7000.0+-blue.svg)

State-driven, declarative screen management system for Unity.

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

**Unity 7（7000.0）以降が必要です。** Unity 6 では使えません。

本パッケージは以下の外部ライブラリと連携します：
- **UniTask** (`com.cysharp.unitask`) [必須]：2.5.11 以上。2.5.10 は、Unity 7 でコンパイルできません
- **Addressables** (`com.unity.addressables`) [任意]：`AddressablePrefabProvider` が使えるようになります

プロジェクトに UniTask が未導入の場合、Unity Editorのメニューバーからワンクリックで自動導入できます：
- `Lilja > Dependencies > ScreenManagement > Install UniTask`

UniTask が入っていない間、本パッケージのアセンブリはコンパイル対象から外れます。


## 📖 基本的な使い方

```csharp
using Lilja.ScreenManagement;
```

### 考え方

画面を「関数のように呼んで、結果を `await` で受け取る」ためのライブラリです。呼ばれる画面は、どこから呼ばれたかを知らずに、自分のことだけを書けます。

- **Session** は、呼んで結果を待つ単位です。引数と結果を持ちます。呼ぶと、下にある Session を覆います。
- **Screen** は、Session の中に出す画面です。本体は純粋な C# のクラスで、ビュー（Prefab や Scene）より長く生きます。
- **Layer** は、Session の中の Screen の置き場です。Session が自由に足します。足した順が、奥から手前の順になります。
- 上に Session を呼んだ側は、破棄されずに結果を待ち続けます。待っている間、ビューだけを降ろしてメモリを空けることもできます。

| 部品 | 役割 |
| --- | --- |
| `SessionContext` | Session を積む場所と、共通の設定（既定の演出、アセットの読み込み方） |
| `Session<TArgs, TResult>` | 呼んで結果を待つ単位。中で Layer を足し、Screen を出し、結果を決める |
| `Screen<TArgs, TResult>` | Layer に出す画面。単独で呼ぶこともできる |
| `SessionLayer` | Session の中の Screen の置き場を指す値。1つの Layer に載る Screen は1つ |
| `IViewHandle` | ビューの実体。`PrefabViewHandle` と `SceneViewHandle` を同梱 |
| `ITransition` | 画面を覆う演出（フェードなど） |

### 1. コンテキストを作る

```csharp
var context = SessionContext.Create(transition: new MyFade());
```

- `transition` は、Session を呼ぶとき・閉じるときに画面を覆う演出です。省くと覆いません。
- プレハブは、既定では `Resources` から読みます。Addressables を使う場合は `prefabProvider: new AddressablePrefabProvider()` を渡します。

### 2. Screen を書いて、呼ぶ

単純な画面は、Screen を1つ書くだけで呼べます。

```csharp
public sealed class NameInputScreen : Screen<string, string>
{
    // ビューの実体。省くと、ビューを持たない Screen になる
    protected override IViewHandle ViewHandle => new PrefabViewHandle("Screens/NameInput");

    // ビューのコンポーネントは、型で受け取る。ビューが作り直されるたびに、入れ直される
    [View]
    private NameInputView _view;

    protected override UniTask InitializeAsync(string defaultName, CancellationToken cancellationToken)
    {
        _name = defaultName;
        return UniTask.CompletedTask;
    }

    protected override void OnViewLoaded()
    {
        _view.SetName(_name);
        _view.OkButton.onClick.AddListener(OnClickOk);
    }

    protected override void OnViewUnload()
    {
        _view.OkButton.onClick.RemoveListener(OnClickOk);
    }

    private void OnClickOk()
    {
        _name = _view.Name;
        Complete(_name); // 結果を返す。呼んだ側の await が再開する
    }

    private string _name;
}
```

```csharp
// 最初の呼び出しは、コンテキストを「呼ぶ側」として渡す
var name = await new NameInputScreen().CallAsync(context, "ななし");
```

Screen や Session の中から別の画面を呼ぶときは、**自分自身を「呼ぶ側」として渡します**。誰が呼んだかを、基盤が知るためです。

```csharp
var result = await new BattleScreen(enemies).CallAsync(this, default, cancellationToken);
```

### 3. Session を書く

複数の Screen を組み合わせるとき、共通の背景やヘッダーを出したいとき、結果を自分で組み立てたいときは、Session を書きます。

```csharp
public sealed class MenuSession : Session<MenuArgs, MenuResult>
{
    protected override async UniTask<MenuResult> RunAsync(MenuArgs args, CancellationToken cancellationToken)
    {
        // Layer を足す。足した順が、奥から手前の順になる
        var background = AddLayer();
        var content = AddLayer();
        var header = AddLayer();

        // まとめて出す。奥の Layer から読み込み、3つが揃ってから入場が届き、覆いが外れる
        var top = new MenuTopScreen();
        await ShowAsync(
            background.With(new MenuBackgroundScreen()),
            content.With(top),
            header.With(new MenuHeaderScreen())
        );

        while (true)
        {
            // Screen の結果を見て、次を決める
            switch (await top.WaitForResultAsync(cancellationToken))
            {
                case MenuTopResult.Character:
                    // 中身の Layer だけを入れ替える。背景とヘッダーは出たまま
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
```

```csharp
var result = await new MenuSession().CallAsync(this, args, cancellationToken);
```

- Session の中身は `RunAsync` に書きます。戻り値が、Session の結果になります。
- **Screen を動かせるのは、Session の中だけです。** `AddLayer` が返すのは、置き場を指すだけの値（`SessionLayer`）です。外へ渡しても、渡された側は中の Screen を動かせません。
- `ShowAsync(layer.With(screen))` は、Layer に Screen を出します。別の Screen が載っていれば、入れ替えます。割り当てを複数渡すと、まとめて出します。
- `ShowAndWaitAsync(layer, screen)` は、出して、結果を待って、閉じて破棄するまでを1つにまとめたものです。
- `CloseAsync(layer)` は、Layer の Screen を閉じます。
- 入れ替えで出ていく Screen は、既定では破棄されます。`layer.With(screen, disposePrevious: false)` で出すと、前の Screen は閉じるだけで残り、後でもう一度出せます。
- 結果の要らない Session と Screen は、`Session<TArgs>`、`Screen<TArgs>` と書けます。引数も要らなければ、`Screen<ValueTuple>` です。
- Screen を出さず、ほかの Session を順に呼ぶだけの Session も書けます。

### 4. 下のビューの扱いを選ぶ

Session を呼ぶと、下にある Session は覆われます。覆われた下のビューをどうするかは、**呼ばれる側**が選びます。

| 選び方 | 下のビュー | 向いている場面 |
| --- | --- | --- |
| `BelowMode.Deactivate`（既定） | 止める（非アクティブにする）。閉じたら元に戻す | ふつうの画面 |
| `BelowMode.Unload` | 降ろす（破棄する）。閉じたら作り直す | メモリを多く使う画面 |
| `BelowMode.KeepActive` | そのまま動かす | 下を見せたまま重ねたいとき |

```csharp
// Session の場合
protected override BelowMode BelowMode => BelowMode.Unload;

// 単独で呼ぶ Screen の場合
protected override BelowMode BelowModeWhenCalledAlone => BelowMode.Unload;
```

降ろされている間も、下の Session と Screen の本体は残り、`await` の続きから再開します。作り直されたビューは、もう一度 `OnViewLoaded` に届きます。

どれを選んでも、上に Session が積まれた時点から、下の Session のビューには入力が届きません。

- 基盤が、下のビューの中にある当たり判定の部品（uGUI の `GraphicRaycaster` など）を切り、戻ったときに元に戻します。
- 下のビューで選択されていた UI は、選択が外れます。キーやパッドの移動で、選択が下のビューの UI へ移ったときも、元に戻します。
- 戻ったときに、選択は戻りません。キーやパッドで操作する UI は、`EnterAsync(Resumed)` で選び直してください。

**「止める」について知っておくこと**

- 止めるのは、上の Session が Screen を出し終えたときです。それまでは、下を見せたままにします。上のビューを読み込んでいる間に、何も無い画面が見えないようにするためです。
- 画面を覆う演出の間に出すときは、上のビューを読み込む前に止めます。演出を使わないときは、上のビューを読み込んでから出し終えるまで、上と下のビューが両方動きます。カメラや AudioListener が、その間だけ2つになります。
- Screen を出さない Session も、その上で呼んだ Screen が下を隠したら（止めた、降ろした）、自分が閉じるまで下を止めたままにします。呼んだ Screen が閉じるたびに、下が見えたり作り直されたりしないようにするためです。下を見せたままにしたいときは、その Session の扱いを `KeepActive` にします。
- Screen を出さない Session が、Screen を順に呼ぶとき、画面を覆う演出を使わないと、1つ目が閉じてから2つ目が出るまで、何も無い画面が見えます。
- 止めている間、下のビューのコルーチンは止まり、再開しません。Animator は初期状態に戻ります。戻ったときに `EnterAsync(Resumed)` で作り直せるように書いてください。
- 止めるのは、ビューを読み込んだ時点のルートの GameObject です。シーンのビューで、後から作ったルートは止まりません。
- Screen のシーンに EventSystem やカメラを置くと、一緒に止まります。共通で使う物は、Screen のビューの外に置いてください。

**「降ろす」について知っておくこと**

- 降ろすのは、呼んだ時点です。画面を覆う演出を使わないと、上のビューを読み込み終えるまで、何も無い画面が見えます。

開発中は `context.AlwaysUnloadBelow = true` にすると、どの Session を呼んだときも下を降ろします。作り直せないビューを、早く見つけられます。

---

## 🔁 ライフサイクル

Screen に届く通知は、次の順です。

```
InitializeAsync            最初に出されるときに1回
  ┌ OnViewLoading          ビューを読み込む直前。返した物は、読み込みの後に破棄される
  │ OnViewLoaded           ビューを読み込んだ直後（待つ処理があれば OnViewLoadedAsync）
  │   EnterAsync(Opened)   Layer に出された
  │   ExitAsync(Paused)    上に Session が呼ばれて、覆われた
  │   EnterAsync(Resumed)  上の Session が閉じて、先頭に戻った
  │   ExitAsync(Closed)    Layer から閉じられる
  └ OnViewUnload           ビューを降ろす直前
DisposeCore                破棄されるときに1回
```

- `OnViewLoaded` と `OnViewUnload` は、必ず対で届きます。ビューが作り直されると、もう一度届きます。
- 配線（ボタンの登録など）は `OnViewLoaded` に、解除は `OnViewUnload` に書きます。
- 残したい状態は、Screen のフィールドに持ちます。ビューは、いつ作り直されてもよいように書きます。
- 寿命は、トークンで受け取れます。`LifetimeToken` は Screen が破棄されると、`ViewToken` は今のビューが降ろされるとキャンセルされます。
- 覆われたまま閉じられる Screen（上から順にまとめて閉じられる場合）には、`ExitAsync(Closed)` は届きません。最後に届いた `ExitAsync(Paused)` の後に、`OnViewUnload` と `DisposeCore` が届きます。

### 順序の保証

- **覆われるとき**：その Session の全部の Screen に、手前の Layer から `ExitAsync(Paused)` が届きます。
- **戻るとき**：全部の Screen に、奥の Layer から `EnterAsync(Resumed)` が届きます。ビューが作り直されていれば、`context.IsViewReloaded` が true になります。
- **まとめて出すとき**：渡した順に関係なく、奥の Layer から読み込みます。全部のビューが揃ってから、奥の Layer から入場が届きます。
- **降ろすとき**：上の Session から、その中では手前の Layer から降ろします。
- **作り直すとき**：下の Session から、その中では奥の Layer から作り直します。全部のビューが揃ってから、再開が届きます。
- **演出**：呼ぶときは、下に退場を届けてから覆い、Screen を出し終えたら覆いを外します。閉じるときは、退場を届けてから覆い、覆っている間に破棄します。

### 知っておくこと

**操作は1つずつ**

- 操作（Session を呼ぶ・閉じる、Screen を出す・閉じる）の途中に別の操作をすると、`ScreenOperationException` になります。待たされることはありません。
- ライフサイクルのフックの中から操作することは、できません。次の画面を呼ぶのは、`RunAsync` の中か、フックが終わった後（ボタンの処理など）にします。
- 複数の Layer に出したいときは、1つずつ `await` するか、`ShowAsync` にまとめて渡します。

**覆われている Session は操作できない**

- 上に Session を呼んでいる間、下の Session に Layer を足す、Screen を出す・閉じる、下の Session から別の Session を呼ぶ、はどれも `ScreenOperationException` になります。
- 下の Session の `RunAsync` が先に終わった場合は、上の Session が閉じるまで待ってから閉じます。
- 強制的に戻りたいとき（タイトルへ戻すなど）は、下の Session を呼ぶときに渡したトークンをキャンセルします。上の Session から順に閉じます。これから閉じる Session は、再開されず、降ろしてあったビューは作り直されず、止めてあったビューも動き出しません。
- 別のスレッドでキャンセルしても、閉じる手続きはメインスレッドで行われます。

**失敗したとき**

- Screen を出す途中（アセットの先読み、初期化、ビューの読み込み、入場）で失敗すると、その操作で初めて出そうとした Screen は全部破棄され、例外が `ShowAsync` の `await` 側に返ります。Session は続けられます。
- `disposePrevious: false` で残してあった Screen は、失敗しても破棄されません。閉じた状態に戻るので、もう一度出せます。
- 入れ替えの場合、アセットの先読みで失敗したときは、載っていた Screen はそのまま残ります。その後で失敗したときは、載っていた Screen はすでに閉じています。
- `RunAsync` が例外で終わると、Session は閉じ、降ろしていた下のビューを作り直してから、例外が `CallAsync` の `await` 側に返ります。
- 閉じる途中のフック（`ExitAsync`、`OnViewUnload`、`DisposeCore`）の例外は、ログに出して、閉じる処理を続けます。

**DI ライブラリと使うとき**

- DI のコンテナは、ビューの側（シーンやプレハブに置いたコンポーネント）で組み立てます。Screen の本体が持つのは、コンテナではなく状態です。
- Session の中で共有したいコンテナは、奥の Layer の Screen のビューに置きます。手前の Screen は、`OnViewLoading` で「次に組み立てるコンテナの親」を指定します。奥から読み込まれ、手前から降ろされるので、親子の順が守られます。
- 降ろす順が守られるのは、`OnViewUnload` が届く順です。プレハブの GameObject の破棄は、フレームの終わりまで遅れます。コンテナの破棄の順を確実にしたいときは、`OnViewUnload` の中で破棄してください。
- 呼ばれた Session のコンテナの親に、呼んだ側のコンテナを使わないでください。呼んだ側のビューは、降ろされることがあります。

```csharp
// VContainer の例。ビューが作り直されるたびに呼ばれるので、そのたびに奥のスコープを取り直す
protected override IDisposable OnViewLoading() => LifetimeScope.EnqueueParent(_background.Scope);
```

---

## ⚠️ 既知の制限

- **一緒に見える入れ子は1段です。** Session と、その Layer に出した Screen までです。それより深い階層は、Session が Session を呼ぶ形（上が覆う）で作ります。
- **途中から再開する仕組みはありません。** 待っている処理の続きは、メモリの上にしかありません。
- **1つの Session に足せる Layer は20まで、1つの Screen のビューに置ける Canvas は40まで、重ねられる Session は32段までです。** 描画の順の数値の幅のためです。
- **描画の順を付けるのは Canvas だけです。** 3D の物やカメラの前後は、利用する側で決めます。
- **入力を遮るのは、ビューの中にある当たり判定の部品（`BaseRaycaster` を継承した物）と、uGUI の選択だけです。** それ以外の入力（キーやパッドを直接読む処理、`OnMouseDown`、UI Toolkit など）は、`ExitAsync(Paused)` で止めてください。
  - ビューの外に置いたカメラの `PhysicsRaycaster` は、切りません。下をそのまま動かすと、下の 3D の物は入力を受けます。
  - 覆われている間に、下のビューが後から作った当たり判定の部品も、切りません。
- **フックの中で、そのフックの中で結果が出る Screen を待たないでください。** 待ち始めたのが操作の外だと、止まります。結果は、操作が終わってから届くためです。
- **自作のビューハンドルの `UnloadAsync` は、何も読み込んでいないときにも呼ばれます。** 先読みや読み込みに失敗したときの片付けのためです。読み込んだ物があるときだけ解放するように書いてください。
- **操作の途中（遷移の途中）の入力は、基盤では遮りません。** 途中にボタンを押して別の操作を始めると、`ScreenOperationException` になります。
- **ダイアログは同梱していません。** Session の手前の Layer に Screen として出す形で作れます。
- `[View]` 属性による注入は、リフレクションを使います。コード生成は行っていません。

---

## 🛠️ 開発・検証方法

このリポジトリは、パッケージを埋め込んだ Unity プロジェクトです。パッケージ本体は `Packages/com.kamahir0.screen-management` にあります。

### テスト

テストは `Packages/com.kamahir0.screen-management/Tests` にあります。パッケージを参照するだけの小さなプロジェクト（`TestProject`）で動かします。

```bash
./scripts/test-unity.sh
```

```bash
./scripts/test-unity.sh PlayMode <テスト名>
```

Unity のエディタは、`TestProject/ProjectSettings/ProjectVersion.txt` と同じ版を使います。別の場所のエディタを使うときは、環境変数 `UNITY_EDITOR` で指定します。

ほかのプロジェクトでテストを動かすときは、`Packages/manifest.json` の `testables` に `com.kamahir0.screen-management` を足します。

### 進め方

このリポジトリは、要件を人間が決め、仕様とコードを AI が決める進め方で開発しています。決まりは `docs/workflow.md`、要件は `REQUIREMENTS.md`、仕様は `openspec/specs/` にあります。

---

## 📄 ライセンス

[MIT License](LICENSE)
