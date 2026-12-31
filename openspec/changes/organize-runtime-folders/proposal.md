# Runtime のフォルダを分け、読み込む物の名前を Loader にそろえる

## お願いの原文

> sessionフォルダがデカい気がする

> loadingというフォルダ名も変

> ok

（どれも 2027-01-01。「ok」は、AI の次の提案への返事: Loader にそろえ、フォルダを Session / Screen / Loaders / Internal に分け、`SessionProcedures` を処理ごとに分割する。利用者の書き方は `new SessionOptions { PrefabLoader = new AddressablePrefabLoader() }` に変わる）

## 解釈

- 公開の型は `Session/`、`Screen/`、`Loaders/` に、internal の型は全部 `Internal/` に置く。名前空間と動作は変えない。
- 読み込む物の呼び名は、公開の名前、説明、仕様、テストの全部で「Loader」「ローダー」にそろえる。シーンの側（`ISceneLoader`）は、元からこの名前。

## 判断

- **`SessionProcedures` は、partial のファイルに分けずに、処理ごとの static クラスに分けた。** 呼ぶ側の `SceneProcedures.OpenSceneAsync(...)` のように、どの処理に頼っているかが、クラスの名前で見える。

  | クラス | すること |
  | --- | --- |
  | `SessionProcedures` | Session を呼ぶ・閉じる。背後に回る・最前面に戻る通知 |
  | `ScreenProcedures` | Screen を出す・入れ替える・閉じる |
  | `ScreenInstances` | Screen のプレハブの読み込み、生成、破棄 |
  | `SceneProcedures` | Session のシーンの読み込みとアンロード。アクティブなシーン |
  | `BelowSessionProcedures` | 背後の Session の非アクティブ化、アンロード、再生成 |
  | `CanvasOrder` | Canvas の描画の順 |
  | `InputBlocker` | 背後の Session への入力を遮る |
  | `TransitionProcedures` | 画面を隠す・見せる演出 |
  | `ExceptionGuard` | 例外を外へ出さずに続ける |

- **`RequireRunning` と `RequireOperable` は、`SessionCore` のメソッドにした。** 見るのは Session の状態だけのため。
- **仕様は、呼び名だけを `openspec/specs/` で直接直した。** 動作が変わらないので、差分（`specs/`）は作らない（`skip_specs`）。項目名とシナリオ名も、呼び名を含む物は直した。
- **壊して確かめた印は、63 か所で無効になった。** ファイルの場所が変わったため。壊し方をこの変更記録の `breaks.json` に写し、場所と、分けたことで変わった呼び方を合わせて、確かめ直した。63 か所とも、壊すとテストが落ちた。

## 仮決め

なし。

## 壊してはいけないこと

- `.meta` の GUID。移すときは、`.meta` も一緒に移す。

## 先に確かめること

なし。

## 別の AI のレビュー

差分だけを渡して、動作の変化、消せる物、フォルダと名前の分かりやすさを見てもらった。動作の変化は見つからなかった。6 件挙がり、全部直した。

- 使っていない `using` が2つ（`BelowSessionProcedures`、`TransitionProcedures`）。
- 説明が足りない: `IPrefabLoader` と `ISceneLoader`、`InputBlocker`、最前面の Session にも使う `RestoreSessionAsync`。
- CHANGELOG の、0.1.0 の不具合の行が、新しい名前だけだった。
- `Screen` で始まる型が `Session/` にもある理由が、書き方の規約に無かった。

## 確かめていないこと

- **サンプルの再生。** 一時的に `Assets/` へ写し、コンパイルが通ることだけを見た。サンプルは、改名した名前を使っていない。
