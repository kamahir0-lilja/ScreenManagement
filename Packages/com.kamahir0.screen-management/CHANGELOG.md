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
- **Session がシーンを持ち、Screen がプレハブを持つ形にしました。**
  - Session は、実行時に必ずシーンを1つ持ちます。`ISceneSession<TSelf>` を付けて、シーンの名前を static で宣言すると、そのシーンを追加で読み込みます。付けない Session には、基盤が空のシーンを作ります。
  - Screen が持てるのは、プレハブだけです。`IPrefabScreen<TSelf>` を付けて、プレハブのキーを static で宣言します。プレハブから生成した物は、所属する Session のシーンに置かれます。
  - シーンを動かすコードは、Session に書きます。Session に、シーンの前後のフック（`OnSceneLoaded` など）と、覆われた・戻ったの通知（`OnCoveredAsync`、`OnUncoveredAsync`）が届きます。
  - 公開の名前から「View」を無くしました。Screen のフックは `OnPrefabLoading`、`OnPrefabLoaded`、`OnPrefabUnload`、トークンは `PrefabToken` です。
- **誰が呼んだかを、呼ぶときに渡します。** `CallAsync` の最初の引数に、コンテキスト、Session、Screen のどれかを渡します。Session と Screen の中からは `this` を渡します。
- **下の Session の扱いは、呼ばれる側が選びます。** 止める（既定）、降ろす、そのまま、の3つです。止める・降ろすの単位は、Session のシーンです。以前は、画面のビューの種類（シーンは降ろす、プレハブは残す）で決まっていました。
- **覆われた下の Session は、既定で止まります（シーンのルートが非アクティブになります）。** 以前は、動き続けていました。
- **下の Session には、入力が届きません。** 基盤が、下の Session のシーンの中にある当たり判定の部品を切り、戻ったときに元に戻します。以前は、上の画面のビューごとに、入力を遮る板を置いていました。
- **複数の Layer にまとめて出すときは、奥の Layer から生成します。**
- **覆われている Session への操作は、例外になります。** 以前は、下のグループを切り替えると、上の画面をまとめて閉じていました。強制的に戻るときは、下の Session に渡したトークンをキャンセルします。上から順に閉じます。
- **操作の途中に別の操作をすると、例外になります。** ライフサイクルのフックの中から操作した場合も同じです。
- **ライフサイクルの通知は、Session から中の全部の Screen に届きます。** 覆われるときは手前の Layer から、戻るときは奥の Layer から届きます。
- **降ろす順と作り直す順を決めました。** 降ろすのは、上の Session から。その中では、手前の Layer の Screen の物を先に破棄し、最後にシーンを降ろします。作り直すのは、下の Session から。その中では、シーンを先に用意し、奥の Layer の Screen から生成し直します。
- **寿命を、キャンセル用のトークンで受け取れます（`LifetimeToken`、`PrefabToken`、`SceneToken`）。** R3 があるときだけ使えた `Lifetime` と `ViewLifetime` は無くなりました。
- **シーンのロード中のキャンセルは、ロードの完了を待ってから返ります。** ロードは途中で止められないため、完了を待ち、ロードされたシーンをアンロードしてから `OperationCanceledException` を投げます。
- **一番下の Session は、`SessionRoot.RunAsync` で呼びます。** 設定は `SessionOptions` で渡します。コンテキスト（`SessionContext`）は、基盤が中で作るようになり、外からは作れず、呼ぶ側として渡すこともできなくなりました。積まれている Session の上に呼べるのは、先頭の Session と、その Screen だけです。設定は、呼んだ時点で写し取られ、途中では変えられません。
- **`IPrefabProvider` の形を変えました。** `LoadAsync` は、読み込んだプレハブと、それを解放する握りの組（`PrefabLoad`）を返します。`Unload(key)` は無くなりました。読み込み口は、参照を数えなくてよくなりました。基盤が、キーごとの握りの数を1か所で数え、同じキーの同時の読み込みを1回にまとめ、最後の利用者が手放したときに、握りを1回だけ破棄します。
- **`AddressablePrefabProvider` は、キャッシュと参照カウンタを持たなくなりました。** 読み込み1回につき、Addressables のハンドルを1つ持ちます。
- **描画の順は、Layer の通し番号で付けます。** Session のシーンと Layer に、下の Session から順に通し番号を付け、Canvas の `sortingOrder` を「通し番号 × 100 + その中での順」にします。1つの Session の Layer の数（19）と、重ねる Session の数（32）の上限は無くなり、全体で327までになりました。
- **アクティブなシーンを、基盤が決めます。** 一番上の、アセットのシーンを持つ Session のシーンをアクティブにします。そういう Session が無くなると、呼ぶ前にアクティブだったシーンに戻します。基盤が作った空のシーンは、アクティブにしません。
- **覆いを外す時期。** シーンのアセットを持つ Session は、Screen を出さなくても、`RunAsync` が最初の待ちに入ったときに覆いを外します。

### Added

- 読み込みを囲むフック（Screen の `OnPrefabLoading`、Session の `OnSceneLoading`）。DI ライブラリのスコープの親を、読み込みの間だけ指定できます。
- 読み込んだ直後のフックの、待つ処理を書ける版（`OnPrefabLoadedAsync`、`OnSceneLoadedAsync`）。
- 開発用の設定 `SessionContext.AlwaysUnloadBelow`。どの Session を呼んだときも、下を降ろします。
- 部品を型で受け取る `Require<T>()`。Screen はプレハブから生成した物の中から、Session はシーンの中から受け取ります。見つからなければ、例外になります。
- プレハブのアセットの先読み（`Preload<TScreen>()`、`Preload(key)`、`PreloadSession<TSession>()`）。握りは、先読みした Session が閉じると手放されます。
- PlayMode テストを `Tests` に追加しました。テスト用のシーンも同梱しています。

### Removed

- **ダイアログ一式（`Lilja.ScreenManagement.Dialog`）を消しました。** Session の手前の Layer に Screen として出す形で作れます。
- R3 との連携を消しました。
- `CanvasOrderUtility` を消しました。描画の順は、基盤が Layer の順に付けます。
- `InvisibleGraphic` を消しました。入力を遮る板を、置かなくなったためです。
- `[View]` 属性による注入を消しました。`Require<T>()` で受け取ります。以前は、見つからなくても警告だけで、フィールドが null のままでした。
- ビューハンドル（`IViewHandle`、`PrefabViewHandle`、`SceneViewHandle`、`IViewLoadContext`）を消しました。Screen はプレハブを、Session はシーンを、直接持ちます。
- `GameScreenSceneUtility`（プレハブ用の共通のシーン）を消しました。プレハブから生成した物は、Session ごとのシーンに置かれます。

### Fixed

- シーンのロード中にキャンセルすると、ロードされたシーンが誰にも管理されずに残っていたのを直しました。
- 同名のシーンが既にロードされていると、別のシーンを掴んでいたのを直しました。
- `AddressablePrefabProvider` で、同じキーを使う画面が複数あるとき、1つが閉じるとアセットが解放されていたのを直しました。
- `AddressablePrefabProvider` で、読み込みを待つのをやめたとき（キャンセル）と、読み込めなかったときに、Addressables のハンドルが解放されずに残っていたのを直しました。
- `PrefabViewHandle` で、先読みしてから開くと、プレハブのロードが2回・解放が1回になっていたのを直しました。
