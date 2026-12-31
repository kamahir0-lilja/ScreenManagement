# Screen を出す操作を Session に集め、Layer を「場所を表す値」にする

## お願いの原文

> 7に絞って良い
> あとは、基板システム自体の固め

（2026-12-31。これまでの話し合いで AI が勧めた形を踏まえた発言。関係する、それまでの発言は次のとおり）

> Screenを呼び出すのが現状layerのメソッドなのかな。これはこのままでいいのだろうか
> 先読みやScreen呼び出しをsessionのメソッドにする説とかはあり得るのかな
> layerをイミュータブルなstructにする説とかはあり得るのかな

（2026-12-31。AI は「今のままだと穴が1つある。操作を Session のメソッドに移し、Layer を場所を表すだけの値にする形を、セットで勧める」「お返事がなければ、次の変更に含めます」と答えた）

> そういえば、旧gameScreenGroupに属するgameScreenってresultを持たせる方針だったっけ？現行案Screenもrusultを持つ方針で行くべき？

（2026-12-31。AI は「このまま持たせるべき」「短い書き方（`Screen<TArgs>` と `Screen`）は、次の変更で足すつもり。不要ならお知らせください」と答えた）

## 解釈

- 「基板システム自体の固め」は、話し合いで AI が勧めて、ユーザーが退けなかった形を、実装として確定させることだと読んだ（推測）。大きいので、変更記録を分ける。この変更は、そのうち「誰が Screen を動かせるか」の整理を扱う。
- この変更で扱うこと：
  1. Screen を出す、閉じる、出して待つ、の操作を、Session のメソッドにする。Session を書く人だけが呼べる。
  2. Layer を、持ち主の Session と番号だけを持つ、不変の値にする。
  3. 結果や引数の要らない Screen と Session の、短い書き方を足す。
- この変更で扱わないこと：Session がシーンを持ち、Screen がプレハブを持つ形への作り直し、ビューの部品の受け取り方、先読み。次の変更記録で扱う。

## 判断

- **採った案：Screen を動かす操作は、Session の protected のメソッドにする。**
  - 出す（入れ替える）：`ShowAsync(割り当て...)`。今もある口で、1つでも複数でも同じ書き方になる。
  - 出して、結果を待って、閉じて破棄する：`ShowAndWaitAsync(layer, screen, args, cancellationToken)`。
  - 閉じる：`CloseAsync(layer, dispose)`。
  - 理由：今は、Layer の操作のメソッドが public で、Layer は Session からも Screen からも public で読める。Layer を読める人なら誰でも、中の Screen を入れ替えられた。一方で、Layer を足す口とまとめて出す口は protected だった。「中身を動かせるのは、Session を書く人だけ」に揃える。
- **採った案：Layer を、持ち主の Session と番号だけを持つ、不変の値（`SessionLayer`、`readonly struct`）にする。**
  - 読めるのは、持ち主、番号、今載っている Screen。割り当てを作る `With` も持つ（値を作るだけで、何も動かさない）。
  - 載っている Screen という状態は、Session の中の置き場（internal のクラス）が持つ。
  - 理由：外へ渡しても安全になる。Layer の読み取りを、ほかの仕組み（ダイアログなど）へ公開しやすくなる。
- **名前は `SessionLayer` にする。** Layer は Session の持ち物なので、持ち主で呼ぶ。`Layer` だけだと、Unity の layer（GameObject の層、描画の層）と紛れる。
- **Screen が自分から兄弟の Screen に入れ替える口は、基盤に置かない。** 今は、Layer の操作が public なので届いていただけで、「Screen が兄弟に入れ替える」という使い方そのものを定めた仕様は無かった。Screen は結果を返し、Session が次を決める形を基本にする。要るなら、Session を書く人が、自分のメソッドとして公開できる。
  - 仕様には、Screen のフックの中で走る処理が、別の Screen を出す場面が2つある（「操作の途中に来た操作は拒む」と、「フックの中から見張り始めた処理が、後で次の Screen を出す」）。確かめているのは、操作の途中かどうかの扱いで、今も有効。テストでは、Session が公開した口（テスト用の Session の包み）を通して呼んでいる。実際の利用でも、Session が口を渡したときだけ、この書き方になる。
- **短い書き方は、引数だけの形（`Screen<TArgs>`、`Session<TArgs>`）を足す。**
  - `Screen<TArgs>` は、結果を持たない Screen。`Complete()` で終わりを知らせる。
  - `Session<TArgs>` は、結果を持たない Session。`RunAsync` は値を返さない。
  - 型の引数が1つのとき、それを引数と読むのは、以前の `GameScreen<TArgs>` に合わせた。
- **採らなかった案：引数も結果も無い `Screen`（型の引数なし）を足す。** `UnityEngine.Screen` と名前がぶつかる。両方の名前空間を使うファイルで、`Screen.width` も `: Screen` も、あいまいでコンパイルできなくなる。`Session` だけ足すと Screen と不揃いになるので、どちらも足さない。引数も結果も無いときは、`Screen<ValueTuple>` と書く。
- **採らなかった案：「何も無い」を表す型（`Unit` や `None`）を足す。** `Unit` は、R3 の同名の型とぶつかる。利用者は、C# 12 の別名（`using Unit = System.ValueTuple;`）で、自分のプロジェクトに合う名前を付けられる。
- **採らなかった案：操作を Layer に残し、読み取り用の値と、操作用のオブジェクトの2つに分ける。** 書き味（`content.ShowAsync(screen)`）は残せるが、1つの概念に型が2つになる。
- **Session を呼ぶ口は、型の引数によらない基底（`SessionBase<TArgs, TResult>`）に置く。** `Session<TArgs>` の `RunAsync` は値を返さないので、`Session<TArgs, TResult>` を継承する形では書けない（戻り値だけが違うメソッドは、上書きできない）。

## 仮決め

- 【見える】Layer の型の名前は `SessionLayer`。変えるなら、型の名前を置き換える。
- 【見える】出して待つ口の名前は `ShowAndWaitAsync`。Session 自身を呼ぶ `CallAsync` と紛れないようにした。
- 【見える】Screen から、自分のいる Layer の Screen を入れ替える口は無い。Screen の `Layer` は、読むだけ。
- 【見える】引数も結果も無い Screen と Session は、`Screen<ValueTuple>`、`Session<ValueTuple>` と書く。
- 【見える】どの Layer も指していない値（`default(SessionLayer)`）を操作に渡すと、例外になる。
- 【見える】Screen の `Layer` は、出ていない間は null（`SessionLayer?`）。

## 壊してはいけないこと

- Screen を動かす操作を、public にしない。public にすると、Layer を読める誰もが、中の Screen を入れ替えられる。

## 先に確かめること

なし（API の形の整理で、外れても作り直しは小さい）

## 作業の記録

- テストは、Layer を主語にした書き方（`layer.ShowAsync(screen)` など）のまま動くよう、テスト用の拡張メソッドを足した（`SessionLayerTestExtensions`）。操作そのものは、テスト用の Session（`ScriptSession`）が、自分の protected のメソッドを呼んで行う。テストの本体を書き換えずに済み、壊して確かめた印の大半が、そのまま有効に残る。
- テストの本体が変わったのは、`ScreenLayer x = null;` を `SessionLayer x = default;` に置き換えた箇所だけ。その本体を名指ししていた壊し方は、確かめ直した。
- しまった変更記録 `session-screen-layer` の壊し方を2件直した（動作を変えない整理）。
  - `Kept_screen_survives_view_load_failure_in_batch`：壊す対象の行の `screen.Layer` を、名前の変更に合わせて `screen.Slot` にした。
  - `Failed_first_show_under_cover_does_not_leave_lower_stopped`：壊す対象の文字列が、ファイルの中に2か所あった（後の直しで、同じ文字列がもう1か所増えていた）。前後の字下げを含めて、1か所に決まるようにした。
- 「閉じる」に、使えない Layer を渡したときの例外は、「出して待つ」と同じく、待ったときに届く形にした（呼んだ時点では投げない）。足したテストが、呼んだ時点で投げられて落ちたので、揃えた。割り当てを作る `With` と、Layer を足す `AddLayer` は、待つ操作ではないので、呼んだ時点で投げる。
- 自分の Layer かどうかの検査（`RequireOwnLayer`）は、「閉じる」を守る、ただ1つの検査。後の検査は、Layer の持ち主が先頭かどうかを見るので、覆われている下の Session が、上に呼んだ Session の Layer を渡すと、通ってしまう。最初は「消しても、例外の文面が変わるだけ」と書いて、`経緯:` の印を付けなかった。レビューで誤りと分かり、印とテスト（`Covered_session_cannot_close_layer_of_upper_session`）を足した。

## 別の AI のレビュー

読むだけのサブエージェントに、コミット `0184cef` の中身、要件、仕様、変更記録を渡した。見込みは伝えていない。重い指摘は無かった。

| 指摘 | 対応 |
| --- | --- |
| 【中】自分の Layer かどうかの検査は、「消しても文面が変わるだけ」ではない。「閉じる」は、この検査だけが守っている。覆われている下の Session が、上の Session の Layer を渡すと、検査を外したときに、上の Session の Screen を閉じられる。テストは、上から下の向きしか試していない | コードの説明を直し、`経緯:` の印を付けた。下から上の向きのテスト `Covered_session_cannot_close_layer_of_upper_session` を足し、壊して落ちるのを確かめた |
| 【軽】Layer の値が等しいかのテストが、持ち主を見ない比べ方でも通る | 別の Session の、同じ番号の Layer と比べる確認を足した。出す前と、閉じるだけで残した後に、Screen の Layer が無いことも確かめる |
| 【軽】「Layer の値に操作が無い」のテストが、名前の一覧と `SessionBase` しか見ていない | 名前ではなく、「待つ操作を返す public のメソッド」を数える形にした。読むための型（Layer の値、`ISession`、`IScreen`、割り当て）には1つも無いこと、Session の型（基底と派生の4つ）で public なのは「呼ぶ口」だけであることを見る |
| 【軽】「仕様にもテストにも無かった」は言い過ぎ。Screen のフックから Layer を動かすシナリオが2つある | 「判断」の文を直した。確かめているのは操作の途中の扱いで、実際の利用では、Session が口を渡したときだけ書ける、と書いた |
| 【軽】使えない Layer の例外が届く時点が、操作で違う（`With` と `AddLayer` は、呼んだ時点） | 「作業の記録」の文を、事実に合わせた |
| 【軽】Layer の値からは、持ち主の Session が閉じたことが分からない | `IsValid` を、持ち主が閉じたら false になるようにした。テスト `Layer_value_becomes_invalid_when_session_closes` を足し、壊して落ちるのを確かめた |
| 【軽】結果を返さない Session の仕様が、要件 C1（引数と結果がある）を根拠に挙げていて、文面が逆に見える | 仕様の文を、「結果の型が『何も無い』の、短い書き方」と分かるように直した。短い書き方は、ユーザーが明示的に了承した物ではないので、報告で改めて伝える |
| 【軽】壊して確かめた49件のうち43件は、テストの本体が変わらなかったので、動かし直していない | 次の変更（`session-scene`）で、テストの本体が全部変わるので、全件を確かめ直す |
| 【軽】`protected` は、同じクラスの別の実体にも届く。同じ型の Session どうしなら、相手の Layer を動かせる | 言語の性質で、基盤では塞げない。「確かめていないこと」に書いた |

指摘を受けて直したコード（検査の説明、`IsValid`）は、次の変更（`session-scene`）のレビューの範囲に入れて、もう一度見てもらう。

## 確かめていないこと

- **同じクラスの別の実体からの操作。** C# の `protected` は、同じ型（かその派生）の別の実体にも届く。同じ Session のクラスの実体どうしなら、相手の Layer に Screen を出せる。外れても、起きるのは「同じクラスを書いた人が、自分の別の実体を動かせる」ことで、基盤では塞げない。
- **`Screen<TArgs>` を、割り当てや「出して待つ」に渡す組み合わせ。** 型の推論は通る見込みだが、この組み合わせを通るテストは無い（単独で呼ぶ場合だけ、テストがある）。
- **結果を返さない Session の、失敗とキャンセルの届き方。** 中身が例外を投げたとき、キャンセルされたときに、呼んだ側へ同じ例外が届くことは、結果を返す Session のテストで確かめているが、短い書き方では確かめていない。
- **短い書き方（`Session<TArgs>`、`Screen<TArgs>`）と、Layer の型の名前（`SessionLayer`）への了承。** 相談のときに「お返事がなければ進める」と伝えた物で、明示の了承はもらっていない。

## Capabilities

### New Capabilities

なし

### Modified Capabilities

- `layer`: Screen を動かす操作の持ち主と、Layer の形。
- `session`: 短い書き方。
