# Layer を、位置だけを表す値にする

## お願いの原文

> 直感的なイメージに近づけるなら、layerはintのvoで、sessionはScreenContainer的なのを持っていて、ScreenContainerはlayerとScreen?を持ってる、ssession自身もlayerを持っている、sessionはScreenContainerのリストを持つ、みたいな感じになるのかな？
> add layerは単に、現在の最前面からインクリメントしたlayerを発行するに過ぎない、これだけでは状態変更は起きないメソッドにして、引数にlayerとScreenを受けてそのScreenを出すメソッドは別にあるとか。
> この場合ならadd layerだけじゃなく、いわゆるtake的なまとめて連続したlayerを発行する手段があると便利だったりするのかなとか

> 名前被り問題を気にしすぎるとScreenが既にunityのセーフエリアとかとるやつからして…みたいな話にはなる？

> ok

（最後の「ok」は、AI の次の問いへの返事: 「Layer を位置だけの値（型名は `Layer`）にして Session が Screen の一覧を持つ形に直し、課題1（使用中のプレハブが消える不具合）も同じ作業で直して、ScreenManagement の PR #2 に送ってよいですか。」。課題1は、別の変更記録で扱う）

## 解釈

了承された形は、次のとおり。

| | 持つ物 |
| --- | --- |
| Layer（値） | 奥から何段目か、だけ |
| Session | 自分の Layer（シーンの段）と、出ている Screen の一覧 |
| Screen | 属する Session と、自分の Layer |

- `ScreenContainer` は作らない。Screen は、出てから閉じるまでだけ生きるので、空の入れ物を残す必要が無い。
- `AddLayer()` を `NextLayer` に替える。今の一番手前の、次の段を読むだけで、何も増えない。続けて取るには、`Next` をたどる。
- 型名は `Layer`。
- 描画の順の決め方、上限、1つの段に出せる Screen は1つ、同じ段に出すと前の物が閉じる、もう出ている Screen を同じ段に渡すと残る、は変えない。

## 判断

- **Layer は、番号1つだけの `readonly record struct`。** 値で比べる形が、宣言だけで付く。公開するのは `Next` と `With` だけで、番号は内部に留める。
- **出ている Screen は、Session が、奥から手前の順の一覧で持つ。** Layer と Screen を組にした型は作らない。Screen が自分の Layer を持つので、組にすると同じことを2か所に書く。
- **「一番手前」は、出ている Screen で決める。** 取っただけの段は数えない。数えると、状態を変えずに読むだけ、ができない。
- **渡された Layer は、シーンより手前かで確かめる。** 背後の Session に出ている段も、値を入れ忘れた Layer（番号 0）も、シーンと同じか奥なので、1つの確かめで断れる。上の Session の段を渡す間違いは、背後の Session が操作できないことで断れる。見分けられない場合は「確かめていないこと」に書いた。
- **もう出ている Screen かは、段だけでなく、属する Session も見る。** 前は Layer が参照だったので、段が同じなら Session も同じだった。今は、ルートを2つ動かすと、同じ番号の段がある。
- **続けて何段かを取る手段（お願いの「take 的な」物）は、`Next` にした。** 何段取っても状態は変わらないので、まとめて取る専用の操作が無くても、`content.Next`、`content.Next.Next` と書ける。サンプルで続けて取るのは、2段だけだった。人間に見せて了承された例も、`NextLayer` と `Next` の形。
- **番号は、`ToString` でも見せない。** 「番号は、利用者に見せない」は、前に合意した決まりなので、型の名前だけを返す。
- **上限は、Screen を出すときと、Session を呼ぶときに確かめる。** 段は読むだけなので、読んだときには断らない。Session を呼ぶ方は、前と同じく、背後に何も届かないうちに確かめる。
- **同じ段に2つを1回で出したときの例外の文に、`Next` でたどることを書いた。** `NextLayer` を続けて2回読む間違いが、ここで一番よく見つかるため。
- **消したテスト**: `Layer_tells_its_current_screen`、`Layer_is_empty_after_session_closes` は、`layer.Current` だけを見ていた。同じことを、Session の一覧で見る `Screens_are_listed_from_back_to_front` と `Screens_are_empty_after_session_closes` に置き換えた。`Null_layer_is_rejected` は、null を渡せなくなったので、値を入れ忘れた Layer を見る `Unset_layer_is_rejected` に置き換えた。`Session_can_add_layers_up_to_the_total_limit` は、段を足す所が無くなったので、Screen を出す所で上限を見る `Screen_can_be_shown_up_to_the_last_layer` に置き換えた。`Layers_are_drawn_in_added_order` は、名前だけを `Layers_are_drawn_from_back_to_front` に変えた。

## 仮決め

- 【見える】背後の Session でも、`NextLayer` は読める。読むだけでは何も変わらないため。Screen を出す操作は、今までどおり例外になる。
- 【見える】Layer どうしの前後を比べる書き方（`<` など）は付けない。今のサンプルでは要らなかった。
- 【見える】サンプル「Basic」と README の例の確認は、もう出ていれば「いいえ」と答える。前は、同じ段に出して入れ替わり、1枚のままだった。次の段に出す形では、キー操作で奥のボタンが押されると、2枚目が重なるため。
- 【見える】`Layer` という名前が重なるときの書き方は、`using ScreenLayer = Lilja.ScreenManagement.Layer;` にした。人間に伝えた `using Layer = ...` は、自分の型がグローバル名前空間か、使う側と同じ名前空間にあると、コンパイルできなかった（CS0576、CS0029）。
- 【見える】サンプル「Social Game」の、ポップアップを二重に出さない防ぎ方は、`Screens` の形で見る。アウトゲームは「一番手前が確認のポップアップか」（`Screens is [.., ConfirmScreen]`）、バトルは「HUD だけが出ているか」（`Screens is not [BattleHudScreen]`）。

## 壊してはいけないこと

- 描画の順。シーンの段は背後の Session の一番手前の次で、`sortingOrder` の式と上限（327段）は同じ。
- 背後の Session の Screen を、上の Session から動かせないこと。逆も同じ。

## 先に確かめること

- [x] 二重にポップアップを出さない防ぎ方（前は `layer.Current != null`）を、`Screens` で自然に書けるか — 結果: 書ける。`Screens[^1] is ConfirmScreen` が、`IReadOnlyList` でもコンパイルできて、動く
- [x] 値で比べる型を `record struct` で書けるか — 結果: 書ける。ただし、自動で作られる `ToString` は、公開のプロパティ（`Next`）を文字にしようとして止まらなくなる形なので、自分で書く

## 別の AI のレビュー

差分、仕様、この記録だけを渡して、1回見てもらった。動作の不具合は無し。直した物:

- README の `using Layer = ...` は、よくある場合にコンパイルできない。別の名前を付ける形にした（小さなプロジェクトで、だめな2つと、直した2つを確かめた）。
- 「別の Session の Layer は断れる」は、出ている段だけの話だった。仕様とこの記録を、断れる範囲に直し、README に注意を足した。
- `NextLayer` を2回読んで別々に出す間違いは、症状（キャンセルで静かに終わる）から原因が分からない。README と、`NextLayer` の説明に、結果と直し方を足した。
- 取っておいた Layer で閉じると、別の Screen を閉じることがある。README に、`screen.Layer` を使うと書いた。
- サンプル「Basic」で、キー操作により確認が2枚重なる。もう出ているかを確かめるようにした。
- 前に合意した文が2つ、仕様から消えていた。戻した。番号を見せる `ToString` も、合意に合わせてやめた。
- `take` を足さなかった理由を書いた。「段」を用語に足した。一覧が書き込めないことの確かめを足した。

直さなかった物: `CloseScreenIfShownAsync` が、Screen から Layer を読んで、もう一度 Screen を探す所。閉じる操作の確かめを1か所に置いておくため。

## 確かめていないこと

- `NextLayer` を続けて2回読み、別々の操作で出す間違いは、プログラムからは見分けられない。後の Screen が、前の Screen を入れ替えとして閉じる。1回の操作でまとめて出したときだけ、例外で分かる。README の「Screen を重ねる画面」に書いた。
- 別の Session の Layer を渡す間違いは、全部は見分けられない。断れるのは、背後の Session に出ている段まで。まだ何も出していない段や、閉じた Session の段や、別のルートの段は、番号が自分のシーンより手前なら、ただの位置として通る。そこに自分の Screen が出ていれば、入れ替えで閉じる。ほかの Session の Screen は動かない。README に「取った Session の中だけで使う」と書いた。
- Layer を長く持ち続けて、間に別の Screen を出すと、思った場所と違う所に重なることがある。値なので、取った後の変化は反映されない。
