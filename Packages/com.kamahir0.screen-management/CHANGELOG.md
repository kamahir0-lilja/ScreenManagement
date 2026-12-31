# Changelog

このパッケージの変更履歴です。書式は [Keep a Changelog](https://keepachangelog.com/ja/1.1.0/) に、版の付け方は [Semantic Versioning](https://semver.org/lang/ja/) に沿っています。

## [Unreleased]

画面の作りを、Session、Screen、Layer に作り直しました。**0.1.0 とは互換性がありません。** 使い方は README を見てください。

### Changed

- **対応する Unity を、7（7000.0）以降にしました。** Unity 6 では動きません。UniTask は 2.5.11 以上が必要です（2.5.10 は Unity 7 でコンパイルできません）。
- **呼んで待つ画面、グループ、フローを、Session にまとめました。**
  - `Session<TArgs, TResult>` は、呼んで結果を待つ単位です。中身を `RunAsync` に書き、その戻り値が結果になります。
  - `Screen<TArgs, TResult>` は、Session の Layer に出す画面です。単独で呼ぶこともできます。
  - `SessionLayer` は、Session の中の Screen の置き場を指す値です。Session が自由に足します。共通の背景やヘッダーは、別の Layer に出します。
  - Screen を出す、閉じる、出して待つ、の操作は、Session のメソッド（`ShowAsync`、`CloseAsync`、`ShowAndWaitAsync`）です。Session の中からだけ呼べます。
  - 結果の要らない Session と Screen は、`Session<TArgs>`、`Screen<TArgs>` と書けます。
  - `AwaitableGameScreen`、`GameScreen`、`GameScreenGroup`、`GameFlow`、`GameScreenContext` は無くなりました。
- **誰が呼んだかを、呼ぶときに渡します。** `CallAsync` の最初の引数に、コンテキスト、Session、Screen のどれかを渡します。Session と Screen の中からは `this` を渡します。
- **下のビューの扱いは、呼ばれる側が選びます。** 止める（既定）、降ろす、そのまま、の3つです。以前は、ビューの種類（シーンは降ろす、プレハブは残す）で決まっていました。ビューハンドルの `unloadsAncestors` は無くなりました。
- **覆われた下のビューは、既定で止まります（非アクティブになります）。** 以前は、動き続けていました。
- **下の Session のビューには、入力が届きません。** 基盤が、下のビューの中にある当たり判定の部品を切り、戻ったときに元に戻します。以前は、上の画面のビューごとに、入力を遮る板を置いていました。
- **複数の Layer にまとめて出すときは、奥の Layer から読み込みます。**
- **覆われている Session への操作は、例外になります。** 以前は、下のグループを切り替えると、上の画面をまとめて閉じていました。強制的に戻るときは、下の Session に渡したトークンをキャンセルします。上から順に閉じます。
- **操作の途中に別の操作をすると、例外になります。** ライフサイクルのフックの中から操作した場合も同じです。
- **ライフサイクルの通知は、Session から中の全部の Screen に届きます。** 覆われるときは手前の Layer から、戻るときは奥の Layer から届きます。
- **ビューを降ろす順と作り直す順を決めました。** 降ろすのは上の Session の手前の Layer から、作り直すのは下の Session の奥の Layer からです。
- **寿命を、キャンセル用のトークンで受け取れます。** R3 があるときだけ使えた `Lifetime` と `ViewLifetime` は無くなりました。
- **シーンのロード中のキャンセルは、ロードの完了を待ってから返ります。** ロードは途中で止められないため、完了を待ち、ロードされたシーンをアンロードしてから `OperationCanceledException` を投げます。
- **`IPrefabProvider.Unload` は、ロードに成功したキーにだけ呼ばれます。** 同梱のビューハンドルは、1回のロードにつき1回だけ `Unload` を呼びます。

### Added

- ビューの読み込みを囲むフック（`OnViewLoading`）。DI ライブラリのスコープの親を、読み込みの間だけ指定できます。
- ビューを読み込んだ直後のフックの、待つ処理を書ける版（`OnViewLoadedAsync`）。
- 開発用の設定 `SessionContext.AlwaysUnloadBelow`。どの Session を呼んだときも、下のビューを降ろします。
- PlayMode テストを `Tests` に追加しました。テスト用のシーンも同梱しています。

### Removed

- **ダイアログ一式（`Lilja.ScreenManagement.Dialog`）を消しました。** Session の手前の Layer に Screen として出す形で作れます。
- R3 との連携を消しました。
- `CanvasOrderUtility` を消しました。描画の順は、基盤が Layer の順に付けます。
- `InvisibleGraphic` を消しました。入力を遮る板を、置かなくなったためです。

### Fixed

- シーンのロード中にキャンセルすると、ロードされたシーンが誰にも管理されずに残っていたのを直しました。
- 同名のシーンが既にロードされていると、別のシーンを掴んでいたのを直しました。
- `AddressablePrefabProvider` で、同じキーを使う画面が複数あるとき、1つが閉じるとアセットが解放されていたのを直しました。
- `PrefabViewHandle` で、先読みしてから開くと、プレハブのロードが2回・解放が1回になっていたのを直しました。
