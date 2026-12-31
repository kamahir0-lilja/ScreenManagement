# 型を減らし、名前を付け直し、ファイルを型ごとに分ける

## お願いの原文

> なんか、prefab hold、prefab assets、型が色々あるな

> プレハブプロバイダー、プレハブロード、プレハブホールド、プレハブアセッツ、いろいろ多くてレビューが大変だな。
> プロバイダー以外の3つはどれも名前から意味が伝わってこない。

> iプレハブキーソース、iプレハブスクリーン、iシーンネームソース、この辺って必要なのか。

> ファイル名のDeclarationsって妥当？

> preloadListって型は必要？

> 直して

（どれも 2026-12-31。最後は、AI が次の4つを挙げて「実装して、PR #2 の枝 v2 に追加で送ってよいですか」と聞いたことへの返事。プレハブまわりの型を4つにまとめて付け直す。`IPrefabScreen` など4つのインターフェースを無くして、キーと名前をプロパティで宣言する。`PreloadList` と `IPreloadableSession` を無くして、先読みを `Preload(キーの並び)` だけにする。ファイルを「公開の型1つにつき1ファイル」にそろえる）

## 解釈

- プレハブまわりの型を減らし、名前から役割が分かるようにする。
- 宣言のためだけのインターフェース（`IPrefabScreen`、`IPrefabKeySource`、`ISceneSession`、`ISceneNameSource`、`IPreloadableSession`）と `PreloadList` を無くす。
- ファイルの名前を、中の型の名前にそろえる。
- 動作は変えない。

## 判断

- **プレハブまわりの型は、4つ。** 言葉を「キャッシュ」と「参照」にそろえた。Addressables の参照カウントと同じ言葉で、説明なしで見当が付く。「握り」「Hold」という独自の言葉は、コード、コメント、README、仕様から無くした。

  | 新しい名前 | 元 | 役割 |
  | --- | --- | --- |
  | `IPrefabProvider` | そのまま | 読み込み口 |
  | `LoadedPrefab` | `PrefabLoad` | 読み込み済みのプレハブと、それを解放する物の組 |
  | `PrefabCache` | `PrefabAssets` | キーごとのキャッシュ。参照の数を数え、0になったら解放する |
  | `PrefabReference` | `PrefabHold`、`PrefabPreload` | キャッシュへの参照1つ分。破棄で、参照が1つ減る |

- **先読み用の型（`PrefabPreload`）を無くした。** 先読みは、「参照を取って、Session が持っておく」こと。そのために、キャッシュに、読み込みの終わりを待たずに参照を返す口（`Acquire`）を足し、待つ口（`AcquireAsync`）は、それに「待つ」を重ねた形にした。先読みの束（`PreloadGroup`）は、Session の中の private なクラスにした。
- **プレハブのキーとシーンの名前は、プロパティを上書きして返す（`PrefabKey`、`SceneName`）。** 今までは、型に static で宣言する口（`IPrefabScreen<TSelf>`、`ISceneSession<TSelf>`）と、実行時に決める口（`ResolvePrefabKey()`、`ResolveSceneName()`）の2つがあった。1つにまとめた。
  - 型に宣言する口は、「実体を作らずに、型からキーを読む」ためだけにあった。使い道は、型を指す先読み（`Preload<TScreen>()`）だけ。そのために、公開のインターフェース4つと、基底クラスが static の宣言を読むための橋渡しを払っていた。
  - 先読みは、キーで指す（`Preload(MenuTopScreen.Key)`）。キーを定数にしておけば、同じ文字列を指せる。
- **`IPreloadableSession` と `PreloadList` を無くした。** 「Session が要る物一式」は、利用者が static にキーを並べておき、`Preload(MenuSession.PreloadKeys)` と渡す。基盤が持つのは、`Preload(params string[])` の1つだけ。どこに並べるかは、基盤の概念ではなく、利用者の書き方にした（README に例を載せた）。
- **static abstract を使う所は、無くなった。** 要件 C8（C# 14 を活かした作りにする）は、「使える所で使う」と読んだ。使うために型を増やす理由には、しない。
- **ファイルは、公開の型1つにつき1つ。名前は、型の名前。** 型引数の数だけが違う型（`Session<TArgs, TResult>` と `Session<TArgs>` など）は、同じファイルに置く。内部の型も、それぞれのファイルに分けた。型の中に入れ子にした物（`PrefabCache.Entry` など）は、そのまま。
- **採らなかった案：属性でキーを宣言する（`[Prefab("key")]`）。** 型から読めるが、実行時に決める口が別に要る。

## 仮決め

- 【見える】名前：`LoadedPrefab`、`PrefabKey`（Screen）、`SceneName`（Session）。
- 【見える】無くした公開の型：`IPrefabScreen<TSelf>`、`IPrefabKeySource`、`ISceneSession<TSelf>`、`ISceneNameSource`、`IPreloadableSession<TSelf>`、`PreloadList`。
- 【見える】無くした公開のメンバー：`Preload<TScreen>()`、`PreloadSession<TSession>()`、`ResolvePrefabKey()`、`ResolveSceneName()`。
- 【見える】`Preload` は、キーを何個でも受け取る（`params string[]`）。
- 【見える】要件 C8 を、「使える所で使う」と読んだ。

## 壊してはいけないこと

- 動作の全部。今あるテストは、書き方（キーの宣言、先読みの呼び方）と文面だけを変え、確かめている事は変えない。
- 守りの印を付けた所は、ファイルを移しても、壊すと落ちること。

## 先に確かめること

なし（名前と置き場所の整理）

## 作業の記録

- ファイルを分けたので、守りの印（`経緯:`）の付いたコードの、ファイルの場所が変わった。場所が変わった19件の壊し方を、この変更記録に集めて、確かめ直した（後から3件を足して、22件）。しまった変更記録の壊し方も、ファイルの場所と、変えた名前に合わせて、書き直した（動作を変えない整理）。
- 名前を変えたテストが2本ある。`Preload_by_type_loads_asset_without_instantiating` は `Preload_loads_asset_without_instantiating`、`Preload_session_loads_what_the_session_declares` は `Preload_of_several_keys_loads_each_once`。
- 仕様は、言葉を変えた4つの項目を、古い名前で消して、新しい名前で足した。中身は、型から先読みする2つのシナリオを、キーで先読みするシナリオに入れ替えたほかは、同じ。
- 壊し方を確かめ直したら、1件、壊してもテストが通った。`PrefabCache.Release` の「読み込みの途中なら、片付けない」という守り（`!entry.IsLoaded`）で、名指ししていたテストは `Prefab_released_while_loading_is_unloaded_after_load`。この守りは、読み込み口に解放を直接頼んでいた頃（`session-scene`）の物で、「まだ読み込んでいないキーの解放を、読み込み口が受け取る」のを防いでいた。読み込み口が、解放する物を返す形になってから（`prefab-provider-lease`）は、読み込みの途中には解放する物がまだ無いので、守りを外しても、そのテストは通る。前の確認の印は、テストの中身が変わっていなかったので、残っていた。この変更で入った食い違いではない。
  - 守りが今も防いでいる事は、別にあった。外すと、続いている読み込みをキャッシュが忘れ、その間に同じキーを参照した側が、もう一度読み込みを始める。この動作を確かめるテスト（`Prefab_reacquired_while_loading_joins_the_same_load`）と、仕様のシナリオを足し、コメントと守りの印を、今の理由に書き直した。壊すと、このテストが落ちる。コードの動作は、変えていない。
  - しまった変更記録 `session-scene` の壊し方からは、この1件を外した（今のコードでは、落ちないと分かったため）。
- テストのコメントと、失敗したときの文面に残っていた「握り」を、「参照」などに直した。中身が変わったテストは、確認の印が無効になるので、その分の壊し方（しまった変更記録の3件を含む）を、この変更記録に写して、確かめ直した。
- 先読みの中の、同じキーの重複をよける処理は、足してから外した。キャッシュが、同じキーの読み込みを1回にまとめるので、要らなかった。

## 別の AI のレビュー

## 確かめていないこと

