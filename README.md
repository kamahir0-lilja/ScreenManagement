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

- **Session** は、呼んで結果を待つ単位です。引数と結果を持ちます。**シーンを1つ持ち**、呼ぶと、下にある Session を覆います。
- **Screen** は、Session の中に出す画面です。本体は純粋な C# のクラスで、**プレハブを1つ持てます**。プレハブから生成した物は、所属する Session のシーンに置かれます。
- **Layer** は、Session の中の Screen の置き場です。Session が自由に足します。足した順が、奥から手前の順になります。
- 上に Session を呼んだ側は、破棄されずに結果を待ち続けます。待っている間、シーンごと降ろしてメモリを空けることもできます。

| 部品 | 役割 |
| --- | --- |
| `SessionRoot` | 一番下の Session（ルート）を呼ぶ入口。アプリの起動の所から呼ぶ |
| `SessionOptions` | ルートを呼ぶときに渡す設定（既定の演出、アセットの読み込み方） |
| `Session<TArgs, TResult>` | 呼んで結果を待つ単位。中で Layer を足し、Screen を出し、結果を決める |
| `Screen<TArgs, TResult>` | Layer に出す画面。単独で呼ぶこともできる |
| `SessionLayer` | Session の中の Screen の置き場を指す値。1つの Layer に載る Screen は1つ |
| `ITransition` | 画面を覆う演出（フェードなど） |

### 1. ルートを呼ぶ

アプリの起動の所から、一番下の Session（ルート）を呼びます。

```csharp
var options = new SessionOptions { Transition = new MyFade() };

while (!token.IsCancellationRequested)
{
    // アプリ全体を表す Session。例外は、ここまで届く
    await SessionRoot.RunAsync(new AppSession(), default, options, token);
    // 終わったら、もう一度呼ぶ（再起動）。呼ぶたびに、まっさらな状態から始まる
}
```

- **ルートより上の Session は、Session か Screen の中から呼びます**（`CallAsync(new BattleSession(), ...)`）。呼べるのは、最前面の Session と、その Screen だけです。外から呼ぶ口は、ありません。
- ルートは、タイトル、探索、ゲームオーバーなどの Session を、1つずつ呼んで出し分ける役にすると、書きやすくなります。次にどこへ行くかは、呼んだ Session の結果で決めます。
- 設定（`SessionOptions`）は、呼んだ時点で写し取られます。動いている間は、変えられません。引数を省いて設定だけ渡すときは、`options:` と名前を付けてください。
- Session と Screen の `Context` から、積まれている Session の一覧（`Sessions`）と、操作の途中かどうか（`IsOperating`）を読めます。
- 同時に走らせるルートは、1つにしてください。2つ走らせると、描画の順とアクティブなシーンが重なります。
- `Transition` は、Session を呼ぶとき・閉じるときに画面を覆う演出です。省くと覆いません。
- プレハブは、既定では `Resources` から読みます。Addressables を使う場合は `PrefabProvider = new AddressablePrefabProvider()` を渡します。
- 自前の読み込み口は、`IPrefabProvider` を実装します。`LoadAsync` で、読み込んだプレハブと、それを解放する物（`IDisposable`）を、`LoadedPrefab` にして返します。参照を数える必要はありません。基盤が、キーごとに1回だけ読み込み、最後の利用者が手放したときに、それを1回だけ破棄します。
- シーンは、既定では名前で追加の読み込みをします（Build Settings に登録したシーン）。読み込み方を変える場合は `SceneLoader` を渡します。

### 2. Screen を書いて、呼ぶ

単純な画面は、Screen を1つ書くだけで呼べます。

```csharp
public sealed class NameInputScreen : Screen<string, string>
{
    // プレハブのキー。定数にしておくと、先読みするときに、同じ文字列を指せる
    public const string Key = "Screens/NameInput";

    protected override string GetPrefabKey(string defaultName) => Key;

    protected override UniTask InitializeAsync(string defaultName, CancellationToken cancellationToken)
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
```

```csharp
// 呼べるのは、Session と Screen の中からだけ
var name = await CallAsync(new NameInputScreen(), "ななし", cancellationToken);

// Screen 1つだけのアプリなら、ルートとして呼ぶこともできる
var name2 = await SessionRoot.RunAsync(new NameInputScreen(), "ななし");
```

- `GetPrefabKey` を上書きしない Screen は、プレハブを持ちません（ロジックだけの Screen）。
- `GetPrefabKey` は、最初に出すときに、1回だけ呼ばれます。引数を受け取るので、引数でプレハブを選べます。
- 単独で呼んだ Screen には、基盤が Session を1つ用意します。

- **呼んで待てるのは、Session と Screen の本体と、それと同じ寿命の物だけです。** シーンやプレハブに置いた MonoBehaviour は、待っている間にアンロードされることがあります。MonoBehaviour は、起きたことを Screen や Session に知らせるだけにします。

### 3. Session を書く

複数の Screen を組み合わせるとき、シーンを使うとき、共通の背景やヘッダーを出したいとき、結果を自分で組み立てたいときは、Session を書きます。

```csharp
public sealed class MenuSession : Session<MenuArgs, MenuResult>
{
    // シーンのアセットの名前。共通の背景は、このシーンに置いておけばよい
    protected override string GetSceneName(MenuArgs args) => "Menu";

    protected override async UniTask<MenuResult> RunAsync(MenuArgs args, CancellationToken cancellationToken)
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
                    await ShowAndWaitAsync(content, new MenuCharacterScreen(), default, cancellationToken);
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
```

```csharp
var result = await CallAsync(new MenuSession(), args, cancellationToken);
```

- Session の中身は `RunAsync` に書きます。戻り値が、Session の結果になります。
- **Session は、実行時に必ずシーンを1つ持ちます。** `GetSceneName` でシーンの名前を返す Session は、そのシーンを追加で読み込みます。名前は引数から決められ、聞かれるのは最初の1回だけです。返さない Session には、基盤が空のシーンを作ります（アセットを読まないので、すぐできます）。Screen のプレハブから生成した物は、このシーンに置かれます。
- **シーンを動かすコードは、Session に書きます。** シーンの中の部品は `Require<T>()` で受け取ります。シーンができた直後は `OnSceneLoaded`、降ろされる直前は `OnSceneUnload` に届きます。
- **Screen を動かせるのは、Session の中だけです。** `AddLayer` が返すのは、置き場を指すだけの値（`SessionLayer`）です。外へ渡しても、渡された側は中の Screen を動かせません。
- `ShowAsync(layer, screen, args)` は、Layer に Screen を出します。別の Screen が出ていれば、入れ替えます。複数の Layer にまとめて出すときは、`ShowAsync(a.With(...), b.With(...))` と書きます。
- `ShowAndWaitAsync(layer, screen)` は、出して、結果を待って、閉じて破棄するまでを1つにまとめたものです。
- `CloseScreenAsync(layer)` は、Layer の Screen を閉じます。Layer は残ります。
- **同じ Session の中で重ねた Screen は、奥の Layer への入力を止めません。** ポップアップのプレハブには、奥への入力を遮る、全画面の透明な Image（`raycastTarget` を有効にする）を置いてください。
- 入れ替えで出ていく Screen は、既定では破棄されます。`layer.With(screen, disposePrevious: false)` で出すと、前の Screen は閉じるだけで残り、後でもう一度出せます。
- 結果の要らない Session と Screen は、`Session<TArgs>`、`Screen<TArgs>` と書けます。引数も要らなければ、`Screen<ValueTuple>` です。
- Screen を出さず、ほかの Session を順に呼ぶだけの Session も書けます。

シーンを使う Session の例です。

```csharp
public sealed class BattleSession : Session<BattleArgs, BattleResult>
{
    // 引数でシーンを選べる
    protected override string GetSceneName(BattleArgs args) => $"Battle{args.StageId}";

    // メモリを空けるため、背後の Session をアンロードする。閉じると、背後は再生成される
    protected override BelowMode BelowMode => BelowMode.Unload;

    protected override async UniTask<BattleResult> RunAsync(BattleArgs args, CancellationToken cancellationToken)
    {
        // シーンの中のコンポーネントを、型で受け取る
        var battle = Require<BattleDirector>();
        await ShowAsync(AddLayer(), new BattleHudScreen());
        return await battle.PlayAsync(args, cancellationToken);
    }
}
```

### 4. 下の Session の扱いを選ぶ

Session を呼ぶと、下にある Session は覆われます。覆われた下の Session（そのシーンと、中の Screen のプレハブから生成した物）をどうするかは、**呼ばれる側**が選びます。

| 選び方 | 下の Session | 向いている場面 |
| --- | --- | --- |
| `BelowMode.Deactivate`（既定） | 止める（シーンのルートを非アクティブにする）。閉じたら元に戻す | ふつうの画面 |
| `BelowMode.Unload` | 降ろす（シーンごと破棄する）。閉じたら作り直す | メモリを多く使う画面 |

```csharp
// Session の場合
protected override BelowMode BelowMode => BelowMode.Unload;

// 単独で呼ぶ Screen の場合
protected override BelowMode BelowModeWhenCalledAlone => BelowMode.Unload;
```

降ろされている間も、下の Session と Screen の本体は残り、`await` の続きから再開します。作り直されると、Session にはもう一度 `OnSceneLoaded` が、Screen にはもう一度 `OnPrefabInstantiated` が届きます。

どちらを選んでも、上に Session が積まれた時点から、下の Session には入力が届きません。

- 基盤が、下の Session のシーンの中にある当たり判定の部品（uGUI の `GraphicRaycaster`、カメラの `PhysicsRaycaster` など）を切り、戻ったときに元に戻します。
- 下の Session のシーンで選択されていた UI は、選択が外れます。キーやパッドの移動で、選択が下の UI へ移ったときも、元に戻します。
- 戻ったときに、選択は戻りません。キーやパッドで操作する UI は、`EnterAsync(Resumed)` で選び直してください。

**「止める」について知っておくこと**

- 止めるのは、上の Session が見せる物を出したときです。見せる物は、アセットから読み込んだシーンと、Screen のプレハブから生成した物です。それまでは、下を見せたままにします。上を読み込んでいる間に、何も無い画面が見えないようにするためです。
- 画面を覆う演出の間は、上を読み込む前に止めます。演出を使わないときは、上を読み込んでから出し終えるまで、上と下が両方動きます。カメラや AudioListener が、その間だけ2つになります。
- Screen を出さない Session も、その上で呼んだ Screen が下を隠したら（止めた、降ろした）、自分が閉じるまで下を止めたままにします。呼んだ Screen が閉じるたびに、下が見えたり作り直されたりしないようにするためです。下を見せたまま重ねたい画面は、同じ Session の手前の Layer に、Screen として出してください。
- Screen を出さない Session が、Screen を順に呼ぶとき、画面を覆う演出を使わないと、1つ目が閉じてから2つ目が出るまで、何も無い画面が見えます。
- 止めている間、シーンの中のコルーチンは止まり、再開しません。Animator は初期状態に戻ります。戻ったときに作り直せるように書いてください。
- 止めるのは、止める時点でアクティブだった、シーンのルートの GameObject です。元から非アクティブだった物には、触りません。
- シーンに EventSystem やカメラを置くと、一緒に止まります。Session をまたいで使う物は、Session のシーンの外に置いてください。

**「降ろす」について知っておくこと**

- 降ろすのは、呼んだ時点です。画面を覆う演出を使わないと、上を読み込み終えるまで、何も無い画面が見えます。
- 基盤が作った空のシーンも、降ろされます。そのシーンに自分で置いた物は、一緒に破棄されます。

**再生成できない作りを探す書き方**

自分のプロジェクトの Session のベースクラスで `BelowMode` を切り替えると、どの呼び出しでも、背後の Session をアンロードできます。再生成したときに壊れる画面を、早く見つけられます。普段は無効にしておき、確かめるときだけ有効にしてください。

```csharp
// 自分のプロジェクトの Session は、これを継承する
public abstract class GameSession<TArgs, TResult> : Session<TArgs, TResult>
{
    protected sealed override BelowMode BelowMode =>
        DebugSwitches.AlwaysUnloadBelow ? BelowMode.Unload : BelowModeInGame;

    protected virtual BelowMode BelowModeInGame => BelowMode.Deactivate;
}
```

### 5. 先に読んでおく

Screen のプレハブのアセットを、出す前に読んでおけます。

```csharp
// 探索の Session の中。メニューを開く前に、メニューが使うプレハブを読んでおく
PreloadPrefabs(MenuSession.PreloadKeys);

// Screen を1つだけ読んでおく
var preload = PreloadPrefabs(MenuCharacterScreen.Key);
```

```csharp
// 呼ばれる側が、自分が使うプレハブのキーを並べておく。呼ぶ側は、中身を知らなくてよい
public sealed class MenuSession : Session<MenuArgs, MenuResult>
{
    public static readonly string[] PreloadKeys =
    {
        MenuTopScreen.Key,
        MenuHeaderScreen.Key,
        MenuCharacterScreen.Key,
    };
}
```

- `PreloadPrefabs` には、キーを何個でも渡せます。同じキーが重なっていても、読むのは1回です。
- 何を先に読むかを、どこに並べておくかは、利用する側の書き方です。上のように、呼ばれる Session に static で並べておくと、呼ぶ側が中身を知らずに済みます。
- 先読みは、アセットを読み込んで持っておくだけで、生成はしません。出す手順は、先読みをしてもしなくても同じです。違うのは、速さだけです。
- 読んだアセットは、先読みした Session が閉じると、手放されます。途中で手放したいときは、返された物を破棄（`Dispose`）します。
- 先読みに失敗しても、例外にはなりません（ログに出ます）。出すときに、もう一度読み込みます。
- 下を降ろす Session を上に呼んでも、先読みしたアセットは手放されません。空けたいときは、呼ぶ前に破棄してください。
- 先に読めるのは、プレハブだけです。シーンは、先に読めません。
- 先読みを呼べるのは、`RunAsync` が走っている間です。呼ばれた直後の `OnSceneLoaded` の中では、まだ呼べません。`RunAsync` が終わった後も、呼べません。

---

## 🔁 ライフサイクル

Screen に届く通知は、次の順です。

```
InitializeAsync              最初に出されるときに1回
  ┌ OnPrefabInstantiated     インスタンスを生成した直後（待つ処理があれば OnPrefabInstantiatedAsync）
  │   EnterAsync(Opened)     Layer に出た
  │   ExitAsync(Paused)      別の Session が呼ばれて、背後に回った
  │   EnterAsync(Resumed)    呼ばれた Session が閉じて、最前面に戻った
  │   ExitAsync(Closed)      Layer から閉じる
  └ OnPrefabInstanceDestroy  インスタンスを破棄する直前
DisposeCore                  破棄されるときに1回
```

Session に届く通知は、次の順です。

```
┌ OnSceneLoaded            シーンを用意した直後（待つ処理があれば OnSceneLoadedAsync）
│   RunAsync               中身。戻り値が結果になる
│   OnPausedAsync          別の Session が呼ばれて、背後に回った
│   OnResumedAsync         呼ばれた Session が閉じて、最前面に戻った
└ OnSceneUnload            シーンをアンロードする直前
```

- `OnPrefabInstantiated` と `OnPrefabInstanceDestroy`、`OnSceneLoaded` と `OnSceneUnload` は、必ず対で届きます。作り直されると、もう一度届きます。
- 配線（ボタンの登録など）は `OnPrefabInstantiated` に、解除は `OnPrefabInstanceDestroy` に書きます。
- フックの名前は、過去形（`OnSceneLoaded`、`OnPrefabInstantiated`）が「直後。もう使える」、原形（`OnSceneUnload`、`OnPrefabInstanceDestroy`）が「直前。まだ使える」です。
- `OnPrefabInstantiated` の時点で済んでいるのは、アクティブなコンポーネントの `Awake` と `OnEnable` までです。`Start` は、まだ走っていません。`OnSceneLoaded` も、既定の読み込み方では同じです。自作の `ISceneLoader` では、読み込みが終わってから返すまでが遅れると、`Start` が先に走ります。
- 残したい状態は、Session や Screen のフィールドに持ちます。シーンとプレハブの側は、いつ作り直されてもよいように書きます。
- **`Require<T>()` で受け取った部品は、作り直されると別の物になります。** 降ろされた後に、前の部品を使わないでください。`OnSceneLoaded` や `OnPrefabInstantiated` で受け取り直します。
- 寿命は、トークンで受け取れます。`LifetimeToken` は破棄されると、Screen の `PrefabInstanceToken` は生成した物が破棄されると、Session の `SceneToken` はシーンが降ろされると、キャンセルされます。
- 覆われたまま閉じられる Screen（上から順にまとめて閉じられる場合）には、`ExitAsync(Closed)` は届きません。最後に届いた `ExitAsync(Paused)` の後に、`OnPrefabInstanceDestroy` と `DisposeCore` が届きます。同じ場合、Session にも `OnResumedAsync` は届きません。

### 順序の保証

- **覆われるとき**：その Session の全部の Screen に、手前の Layer から `ExitAsync(Paused)` が届き、その後に Session の `OnPausedAsync` が届きます。
- **戻るとき**：Session の `OnResumedAsync` が届き、その後に全部の Screen に、奥の Layer から `EnterAsync(Resumed)` が届きます。作り直されていれば、それが分かります（`isSceneReloaded`、`context.IsReloaded`）。
- **まとめて出すとき**：渡した順に関係なく、奥の Layer から生成します。全部が揃ってから、奥の Layer から入場が届きます。
- **降ろすとき**：上の Session から。その中では、手前の Layer の Screen の物から破棄し、最後にシーンを降ろします。
- **作り直すとき**：下の Session から。その中では、シーンを先に用意し、奥の Layer の Screen から生成し直します。全部が揃ってから、再開が届きます。
- **演出**：呼ぶときは、下に退場を届けてから覆い、Screen を出し終えたら覆いを外します。閉じるときは、退場を届けてから覆い、覆っている間に破棄します。
  - シーンのアセットを持つ Session は、Screen を出さなくても、`RunAsync` が最初の待ちに入ったときに覆いを外します。`RunAsync` の最初で Screen を出しているなら、出し終えたときに外します。出せなかったときは、`RunAsync` が失敗を受け止めて続けていれば、次のフレームに外します。シーンと一緒に見せたい Screen は、`RunAsync` の最初に出してください。
  - `RunAsync` が1度も待たずに終わったときは、覆いを外さず、そのまま閉じます。
  - 覆いを外している途中に、次の覆う演出が要るときは、外し終わるのを待ってから覆います。
  - 見せる物（アセットのシーン、プレハブを持つ Screen）を出していない Session が先頭の間は、覆ったままです。

### 知っておくこと

**操作は1つずつ**

- 操作（Session を呼ぶ・閉じる、Screen を出す・閉じる）の途中に別の操作をすると、`ScreenOperationException` になります。待たされることはありません。
- ライフサイクルのフックの中から操作することは、できません。次の画面を呼ぶのは、`RunAsync` の中か、フックが終わった後（ボタンの処理など）にします。
- 複数の Layer に出したいときは、1つずつ `await` するか、`ShowAsync` にまとめて渡します。

**覆われている Session は操作できない**

- 上に Session を呼んでいる間、下の Session に Layer を足す、Screen を出す・閉じる、下の Session から別の Session を呼ぶ、はどれも `ScreenOperationException` になります。
- 下の Session の `RunAsync` が先に終わった場合は、上の Session が閉じるまで待ってから閉じます。
- 強制的に戻りたいとき（タイトルへ戻すなど）は、下の Session を呼ぶときに渡したトークンをキャンセルします。上の Session から順に閉じます。これから閉じる Session は、再開されず、降ろしてあった物は作り直されず、止めてあった物も動き出しません。
- 別のスレッドでキャンセルしても、閉じる手続きはメインスレッドで行われます。

**失敗したとき**

- Session を呼ぶ途中（シーンの読み込み、`OnSceneLoaded`）で失敗すると、Session は積まれず、例外が `CallAsync` の `await` 側に返ります。下の Session には、再開が届きます。
- Screen を出す途中（アセットの読み込み、初期化、生成、入場）で失敗すると、その操作で初めて出そうとした Screen は全部破棄され、例外が `ShowAsync` の `await` 側に返ります。Session は続けられます。
- `disposePrevious: false` で残してあった Screen は、失敗しても破棄されません。閉じた状態に戻るので、もう一度出せます。
- 入れ替えの場合、アセットの読み込みで失敗したときは、載っていた Screen はそのまま残ります。その後で失敗したときは、載っていた Screen はすでに閉じています。
- `RunAsync` が例外で終わると、Session は閉じ、降ろしていた下を作り直してから、例外が `CallAsync` の `await` 側に返ります。
- 戻るときに、降ろしてあったシーンを作り直せなかった場合は、ログに出して、シーンが無いまま再開します。Screen には、物が無いまま `EnterAsync(Resumed)` が届きます（`HasPrefabInstance` が false）。
  - 次に基盤がその Session を整えるとき（Screen を出すとき、上に Session を呼んだとき、上から戻るとき）に、もう一度シーンを用意します。Screen を出すときに用意できなければ、`ShowAsync` が例外になります。
  - 用意できたことは、`OnSceneLoaded` と `OnPrefabInstantiated` で、その場で届きます。`isSceneReloaded` と `context.IsReloaded` は、次に戻ったときの通知で true になります。
- 閉じる途中のフック（`ExitAsync`、`OnPrefabInstanceDestroy`、`OnSceneUnload`、`DisposeCore`）の例外は、ログに出して、閉じる処理を続けます。

**DI ライブラリと使うとき**

- DI のコンテナは、Unity の側（シーンやプレハブに置いたコンポーネント）で組み立てます。Session や Screen の本体が持つのは、コンテナではなく状態です。
- Session の中で共有したいコンテナは、Session のシーンに置きます。Screen のプレハブに置いたコンテナは、自動の組み立てを切っておき、`OnPrefabInstantiated` の中で、親を指定して組み立てます。シーンが先に用意され、Screen のインスタンスが先に破棄されるので、親子の順が守られます。
- 手動で組み立てると、注入は、ほかのコンポーネントの `Awake` の後になります。注入された物は、`Start` 以降で使ってください。
- Screen どうしで親子にしたいときは、奥の Layer の Screen のプレハブに親を置きます。奥から生成され、手前から破棄されます。
- 破棄の順が守られるのは、`OnPrefabInstanceDestroy` が届く順です。プレハブから生成した GameObject の破棄は、フレームの終わりまで遅れます。コンテナの破棄の順を確実にしたいときは、`OnPrefabInstanceDestroy` の中で破棄してください。
- 呼ばれた Session のコンテナの親に、呼んだ側のコンテナを使わないでください。呼んだ側のシーンは、降ろされることがあります。

```csharp
// VContainer の例。プレハブに置いた LifetimeScope は、Inspector で autoRun を切っておく。
// 再生成のたびに呼ばれるので、そのたびに、Session のシーンのスコープを取り直す
protected override void OnPrefabInstantiated()
{
    var scope = Require<BattleHudScope>();
    scope.parentReference.Object = _getSessionScope();
    scope.Build();
}
```

---

## ⚠️ 既知の制限

- **Session をまたいで出し続ける物は、基盤では保証しません。** 下の Session の物は、上の Session が見せる物を出すと、非アクティブになるか、アンロードされます。共通のヘッダーや背景を共有したい画面どうしは、同じ Session の Screen にしてください。それでも Session をまたいで出したい物（デバッグ表示、通信中の表示など）は、基盤の外に置きます（`DontDestroyOnLoad` の Canvas。`sortingOrder` を 32700 以上にすると、基盤が付ける順より手前になります）。寿命と入力の整理は、利用する側で行います。

- **Unity 7（7000.0）以降が必要です。** C# 14 でコンパイルします。C# 9 のままのビルド先では、コンパイルできません。
- **Screen が持てるのは、プレハブだけです。** シーンを持てるのは Session です。シーンを使う画面は、Session として書きます。1つの Session の中で、シーンを入れ替えることはできません。
- **一緒に見える入れ子は1段です。** Session と、その Layer に出した Screen までです。それより深い階層は、Session が Session を呼ぶ形（上が覆う）で作ります。
- **途中から再開する仕組みはありません。** 待っている処理の続きは、メモリの上にしかありません。
- **描画の順は、Layer の通し番号で決まります。** Session のシーンと、足した Layer に、下の Session から順に通し番号が付きます。Session のシーンが、その Session の最初の番号で、一番奥です。上に呼んだ Session は、下の続きの番号から始まります。Canvas の `sortingOrder` は「通し番号 × 100 + その中での順」になります。`SessionLayer.Index` は、Session の中の番号のままです。
- **積まれている Session のシーンと Layer は、合わせて327まで、1つのシーンと1つの Screen のプレハブに置ける Canvas は、それぞれ100までです。** `sortingOrder` の数値の上限のためです。Session ごとの Layer の数と、重ねる Session の数には、これとは別の上限はありません。Screen を単独で呼ぶと、番号を2つ使います（シーンと、Screen を載せる Layer）。
- **アクティブなシーンは、一番上の、アセットのシーンを持つ Session のシーンになります。** 照明の設定は、アクティブなシーンに従います。アセットのシーンを持つ Session が、そのコンテキストから無くなると、呼ぶ前にアクティブだったシーンに戻します。Session が開いている間に、アクティブなシーンを自分で変えても、基盤が上書きします。ルートを2つ同時に走らせ、どちらにもアセットのシーンを持つ Session があるときに、どれがアクティブになるかは、決めていません。
- **描画の順を付けるのは Canvas だけです。** 3D の物やカメラの前後は、利用する側で決めます。順を付けるのは、読み込んだ時点にあった Canvas だけです。
- **入力を遮るのは、Session のシーンの中にある当たり判定の部品（`BaseRaycaster` を継承した物）と、uGUI の選択だけです。** それ以外の入力（キーやパッドを直接読む処理、`OnMouseDown`、UI Toolkit など）は、`ExitAsync(Paused)` や `OnPausedAsync` で止めてください。
  - Session のシーンの外に置いた物（シーンをまたいで残す物など）の当たり判定は、切りません。
  - 覆われている間に、後から作られた当たり判定の部品も、切りません。
- **フックの中で、そのフックの中で結果が出る Screen を待たないでください。** 待ち始めたのが操作の外だと、止まります。結果は、操作が終わってから届くためです。
- **操作の途中（遷移の途中）の入力は、基盤では遮りません。** 途中にボタンを押して別の操作を始めると、`ScreenOperationException` になります。
- **ダイアログは同梱していません。** Session の手前の Layer に Screen として出す形で作れます。

---

## 🛠️ 開発・検証方法

このリポジトリは、パッケージを埋め込んだ Unity プロジェクトです。パッケージ本体は `Packages/com.kamahir0.screen-management` にあります。

### テスト

テストは `Packages/com.kamahir0.screen-management/Tests` にあります。このリポジトリの直下が、そのまま Unity プロジェクトになっていて、そこで動かします。

```bash
./scripts/test-unity.sh
```

```bash
./scripts/test-unity.sh PlayMode <テスト名>
```

Unity のエディタは、`ProjectSettings/ProjectVersion.txt` と同じ版を使います。別の場所のエディタを使うときは、環境変数 `UNITY_EDITOR` で指定します。

ほかのプロジェクトでテストを動かすときは、`Packages/manifest.json` の `testables` に `com.kamahir0.screen-management` を足します。

### 書式と解析

コードの書式は [CSharpier](https://csharpier.com/) でそろえます。IDE が出す種類の指摘（static にできるメンバー、短く書ける名前、使っていない using など）は、解析の検査で調べます。どちらも `npm run verify` に入っていて、崩れた書式や指摘が残っていると、コミットできません。

CSharpier は、リポジトリ単位の dotnet tool です。最初に1回、入れます。

```bash
./scripts/dotnet.sh tool restore
```

`scripts/dotnet.sh` は、Unity に付いている dotnet を動かします。PC に入れた `dotnet` をそのまま使わないのは、Unity 7 がプロジェクトの直下に作る `global.json` が、Unity に付いている版の SDK を名指しするためです。その版が PC に無いと、そのフォルダでは `dotnet` のコマンドが動きません。

```bash
# 整形する（キャッシュを使うと、直し残しがあっても整形済みとみなされることがある）
./scripts/dotnet.sh csharpier format --no-cache Packages/com.kamahir0.screen-management

# 書式が崩れていないかを調べる（直さない）
./scripts/dotnet.sh csharpier check Packages/com.kamahir0.screen-management

# 解析の指摘が残っていないかを調べる
./scripts/analyze.sh
```

`scripts/analyze.sh` は、Unity 7 がアセンブリ定義から作るソリューション（直下の `.slnx`）を、Unity の外から調べます。using を足せば短く書ける名前（`System.Threading.Interlocked` など）も、「名前を簡素化できます」（IDE0001、IDE0002）として出ます。ソリューションのファイルが無いか古いときは、先に Unity を1回動かして作ります。Unity と同時には動かせません。調べるのは、このプロジェクトでコンパイルされるコードだけです（`#if` で外れている部分は調べません）。

何を指摘にするかは、直下の `.editorconfig` に書いてあります。Rider や Visual Studio も同じファイルを読みます。ただし、using を足せば短く書ける名前は、using がまだ無い間は、エディタの上には出ません。指摘を外すときは、理由を添えて、`.editorconfig` か、その場所の `#pragma warning disable` に書きます。

### 進め方

このリポジトリは、要件を人間が決め、仕様とコードを AI が決める進め方で開発しています。決まりは `docs/workflow.md`、要件は `REQUIREMENTS.md`、仕様は `openspec/specs/` にあります。

---

## 📄 ライセンス

[MIT License](LICENSE)
