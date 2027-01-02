# Changelog

このパッケージの変更履歴です。書式は [Keep a Changelog](https://keepachangelog.com/ja/1.1.0/) に、版の付け方は [Semantic Versioning](https://semver.org/lang/ja/) に沿っています。

## [Unreleased]

画面の作りを、Session、Screen、Layer に作り直しました。**0.1.0 とは互換性がありません。** 使い方は README を見てください。

### Changed

- **対応する Unity を、7（7000.0）以降にしました。** Unity 6 では動きません。UniTask は 2.5.11 以上が必要です（2.5.10 は Unity 7 でコンパイルできません）。
- **呼んで待つ画面、グループ、フローを、Session にまとめました。**
  - `Session<TArgs, TResult>` は、引数を渡して呼び、結果を待つ単位です。`StartAsync` で始まり、`Complete(結果)` で閉じます。失敗を伝えるときは、`Fail(例外)` です。結果を返すのは、Session だけです。
  - `Screen<TArgs>` は、Session の Layer に出す画面です。Session が出している間だけあり、起きたことを知らせるだけです。結果は持ちません。知らせ方（C# のイベントなど）は、プロジェクトで選びます。
  - `Layer` は、重なりの位置です。奥から何段目か、だけを表す値で、`NextLayer`（今の一番手前の次の段）と `Next`（1つ手前の段）で決めて、Screen を1つずつ出します。共通の背景やヘッダーは、別の Layer に出します。今出ている Screen は、`Screens` で調べます。
  - Session は、呼ばれてから `Complete` を呼ぶまで、Screen は、Layer に出てから閉じるまで生きます。どちらも使い捨てで、閉じた Screen を、もう一度出すことはできません。
  - Screen を出す、閉じる、の操作は、Session のメソッド（`ShowAsync`、`CloseScreenAsync`）です。Session の中からだけ呼べます。
  - 結果の要らない Session は、`Session<TArgs>` と書けます。`Complete()` で閉じます。
  - Session と Screen のフックを、同じ形にしました（`InitializeAsync`、`EnterAsync`、`ExitAsync`、`DisposeCore`）。入場と退場の理由は、どちらも `EnterContext` と `ExitContext` で受け取ります。
  - `AwaitableGameScreen`、`GameScreen`、`GameScreenGroup`、`GameFlow`、`GameScreenContext` は無くなりました。
- **Session がシーンを持ち、Screen がプレハブを持つ形にしました。**
  - Session は、実行時に必ずシーンを1つ持ちます。`GetSceneName` でシーンの名前を返すと、そのシーンを追加で読み込みます。返さない Session には、基盤が空のシーンを作ります。
  - Screen が持てるのは、プレハブだけです。`GetPrefabKey` で、引数からプレハブのキーを決めて返します。インスタンスは、所属する Session のシーンに置かれます。
  - シーンを動かすコードは、Session に書きます。Session に、シーンの前後のフック（`OnSceneLoaded` など）が届きます。
  - 公開の名前から「View」を無くしました。Screen のフックは `OnPrefabInstantiated`、`OnPrefabInstanceDestroy`、トークンは `PrefabInstanceToken` です。
- **Session を呼べるのは、Session と Screen の中からだけです。** `CallAsync(new BattleSession(), args, cancellationToken)` と書きます。外から呼べるのは、ルートを呼ぶ `SessionRoot.RunAsync` だけです。
- **背後の Session の扱いは、呼ばれる側が選びます。** 非アクティブ化（既定）とアンロードの2つです。どちらも、Session のシーンごとに行います。以前は、画面の種類（シーンはアンロードする、プレハブは残す）で決まっていました。
- **背後の Session は、既定で非アクティブになります。** 以前は、動き続けていました。
- **背後の Session には、UI とレイキャストの入力が届きません。** 基盤が、背後の Session のシーンの中にあるレイキャスターを切り、最前面に戻ったときに元に戻します。以前は、上の画面ごとに、入力を遮る全画面の Graphic を置いていました。
- **複数の Layer にまとめて出すときは、奥の Layer から生成します。**
- **背後の Session への操作は、例外になります。** 以前は、背後のグループを切り替えると、上の画面をまとめて閉じていました。強制的に戻るときは、戻りたい Session の上に呼んだ Session に渡したトークンをキャンセルします。上から順に閉じます。
- **操作の途中に別の操作をすると、例外になります。** ライフサイクルのフックの中から操作した場合も同じです。
- **ライフサイクルの通知は、Session から中の全部の Screen に届きます。** 背後に回るときは手前の Layer から、最前面に戻るときは奥の Layer から届きます。
- **アンロードと再生成の順を決めました。** アンロードは、スタックの上の Session から行います。その中では、手前の Layer の Screen のインスタンスを先に破棄し、最後にシーンをアンロードします。再生成は、スタックの下の Session から行います。その中では、シーンを先に読み込み、奥の Layer の Screen から生成します。
- **寿命を、キャンセル用のトークンで受け取れます（`LifetimeToken`、`PrefabInstanceToken`、`SceneToken`）。** R3 があるときだけ使えた `Lifetime` と `ViewLifetime` は無くなりました。
- **シーンのロード中のキャンセルは、ロードの完了を待ってから返ります。** ロードは途中で止められないため、完了を待ち、ロードされたシーンをアンロードしてから `OperationCanceledException` を投げます。
- **一番下の Session は、`SessionRoot.RunAsync` で呼びます。** 設定は `SessionOptions` で渡します。コンテキスト（`SessionContext`）は、基盤が中で作るようになり、外からは作れなくなりました。次の Session を呼べるのは、最前面の Session と、その Screen だけです。設定は、呼んだ時点で写し取られ、途中では変えられません。
- **`IPrefabProvider` を `IPrefabLoader` に、`AddressablePrefabProvider` を `AddressablePrefabLoader` に改名しました。** 設定は `new SessionOptions { PrefabLoader = new AddressablePrefabLoader() }` と書きます。
- **`IPrefabLoader` の形を変えました。** `LoadAsync` は、読み込んだプレハブを持つ `PrefabHandle` を返します。破棄すると、その読み込みの分が解放されます。`Unload(key)` は無くなりました。Screen と先読みが、読み込むたびに1つずつ持って、破棄します。独自のローダーが守ることは、README にあります。
- **`AddressablePrefabLoader` は、キャッシュと参照カウンタを持たなくなりました。** 読み込み1回につき、Addressables のハンドルを1つ持ちます。使われている数は、Addressables が数えます。
- **描画の順は、Layer の番号で決まります。** Session を呼ぶと、そのシーンが、背後の Session の一番手前の次の段に入り、Screen は、さらにその手前の段に出ます。番号は、スタックの一番奥から数え、Canvas の `sortingOrder` は「Layer の番号 × 100 + その中での順」になります。1つの Session の Layer の数（19）と、重ねる Session の数（32）の上限は無くなり、Layer が全体で327段までになりました。
- **Canvas の順を付け直しても、プレハブやシーンの中での、Canvas どうしの重なり方は変わりません。** 付け直すのは、親に Canvas が無い Canvas と、`overrideSorting` を付けた入れ子の Canvas だけです。同じ値だった Canvas は、付け直した後も同じ値になります。
- **アクティブなシーンを、基盤が決めます。** 一番上の、アセットのシーンを持つ Session のシーンをアクティブにします。そういう Session が無くなると、呼ぶ前にアクティブだったシーンに戻します。基盤が作った空のシーンは、アクティブにしません。
- **隠した画面を見せる時期を変えました。** 最初の Screen を出し終えたときか、`StartAsync` が終わったとき（シーンのアセットを持つ Session なら、Screen を出さなくても）に見せます。`StartAsync` の中で、何も出さずに待っている間は、隠れたままです。

### Added

- 読み込んだ直後のフックの、待つ処理を書ける版（`OnPrefabInstantiatedAsync`、`OnSceneLoadedAsync`）。
- コンポーネントを型で受け取る `Require<T>()`。Screen はインスタンスの中から、Session はシーンの中から受け取ります。見つからなければ、例外になります。
- プレハブのアセットの先読み（`PreloadPrefabs(キーの並び)`）。読んだアセットは、先読みした Session が閉じると手放されます。
- 公開 API の、null になりうるかの注釈。`#nullable enable` と書いたファイルでは、null かを確かめずに使った所に、警告が出ます。書いていないファイルには、影響しません。答えが無いこともある Session は、`Session<ValueTuple, Stage?>` のように、結果に `?` を付けられます。
- サンプル「Basic」。起動、タイトル、メニュー（Layer の入れ替えと確認のポップアップ）の小さな例です。
- サンプル「Social Game」。タブのあるアウトゲーム、ステージ選択、バトル、どこからでもホームへ戻る移動までの、実際のゲームに近い例です。
- PlayMode テストを `Tests` に追加しました。テスト用のシーンも同梱しています。

### Removed

- **ダイアログ一式（`Lilja.ScreenManagement.Dialog`）を消しました。** Session の手前の Layer に Screen として出す形で作れます。
- R3 との連携を消しました。
- `CanvasOrderUtility` を消しました。描画の順は、基盤が Layer の順に付けます。
- `InvisibleGraphic` を消しました。入力を遮る Graphic を、置かなくなったためです。
- `[View]` 属性による注入を消しました。`Require<T>()` で受け取ります。以前は、見つからなくても警告だけで、フィールドが null のままでした。
- `IViewHandle`、`PrefabViewHandle`、`SceneViewHandle`、`IViewLoadContext`を消しました。Screen はプレハブを、Session はシーンを、直接持ちます。
- `GameScreenSceneUtility`（プレハブ用の共通のシーン）を消しました。インスタンスは、Session ごとのシーンに置かれます。

### Fixed

- シーンのロード中にキャンセルすると、ロードされたシーンが誰にも管理されずに残っていたのを直しました。
- 同名のシーンが既にロードされていると、別のシーンを掴んでいたのを直しました。
- `AddressablePrefabProvider`（今の `AddressablePrefabLoader`）で、同じキーを使う画面が複数あるとき、1つが閉じるとアセットが解放されていたのを直しました。
- `AddressablePrefabProvider`（今の `AddressablePrefabLoader`）で、読み込みを待つのをやめたとき（キャンセル）と、読み込めなかったときに、Addressables のハンドルが解放されずに残っていたのを直しました。
- `PrefabViewHandle` で、先読みしてから開くと、プレハブのロードが2回・解放が1回になっていたのを直しました。
