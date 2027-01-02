# Runtime のフォルダを、公開かどうかでなく、役割で分ける

## お願いの原文

> internalフォルダは微妙かも

> ok

（どちらも 2027-01-01。「ok」は、AI の次の案への返事: `Internal/` をやめ、`Session/`、`Screen/`、`Layer/`、`Loaders/`、`Transition/` に分け、あちこちから使う `ExceptionGuard` だけを `Runtime/` の直下に置く）

## 解釈

- 変更記録 organize-runtime-folders で決めた「internal の型は全部 `Internal/`」をやめる。
- コードの中身、型の名前、名前空間、アクセス修飾子は変えない。

## 判断

- **役割で分ける。** `Internal/` には、全体の約7割の行（本体）が入っていた。`Session` と `SessionCore` のように一緒に読む物が離れ、フォルダの名前から役割も分からなかった。公開かどうかは、コードの `internal` で分かる。
- **`Layer/` と `Transition/` を足した。** Screen の置き場と描画の順、画面を隠す・見せる演出は、Session とも Screen とも別に読めるため。
- **`ScreenOperationException` は `Screen/` に移した。** 前は `Session/` にあった。`Session/`、`Screen/`、`Layer/` のどこからも投げるが、名前から探す人が見つけやすい場所にした。
- **壊して確かめた印は、移したファイルの分が無効になった。** 印がファイルの場所も含むため。しまった変更記録は書き換えず、壊し方をこの変更記録の `breaks.json` に写し、場所だけを直して確かめ直した。59 か所とも、壊すとテストが落ちた。

## 仮決め

なし。

## 壊してはいけないこと

- `.meta` の GUID。移すときは、`.meta` も一緒に移す。

## 先に確かめること

なし。

## 別の AI のレビュー

差分だけを渡して、移し忘れ、古い場所を指す記述、フォルダの分かりやすさを見てもらった。移し忘れと、古い場所を指す記述は無かった。4 件挙がり、全部直した。

- `breaks.json` に、作り直す前のコードの壊し方が1つ混ざっていた。同じ箇所の今の壊し方が別にあるので、外した。
- `ScreenOperationException` を `Screen/` に置く理由が、この変更記録に無かった。
- `docs/coding-style.md` の「直下に置くのは」は、アセンブリの定義などと合わない。「直下に置く型は」に直した。
- `SingleScreenSession` が `Screen/` にあることが、`docs/coding-style.md` の表から分からなかった。

## 確かめていないこと

なし。
