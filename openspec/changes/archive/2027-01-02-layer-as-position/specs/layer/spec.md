## REMOVED Requirements

### Requirement: Session は Layer を足し、Screen を割り当てる

**Reason**: Layer は、足して持つ物ではなく、位置だけを表す値になった。

**Migration**: `AddLayer()` の代わりに、`NextLayer` と `Next` で位置を決める。下の「Session は、位置を決めて、Screen を出す」に置き換える。

### Requirement: Layer は、重なりの1段で、Session を知らない

**Reason**: Layer は、出ている Screen を知らない値になり、null も渡せなくなった。

**Migration**: 出ている Screen は、`layer.Current` の代わりに、Session の `Screens` で調べる。下の「Layer は、重なりの位置だけを表す値」と「出ている Screen は、Session の一覧で調べる」に置き換える。

### Requirement: 描画の順は、Layer の番号で決まる

**Reason**: 番号の決め方と上限は同じで、Layer を足す所が無くなった。上限は、足すときの代わりに、Screen を出すときに確かめる。

**Migration**: 下の「描画の順は、Layer の番号で決まり、番号には上限がある」に置き換える。

## ADDED Requirements

### Requirement: Layer は、重なりの位置だけを表す値

Layer は、奥から何段目かだけを表す値でなければならない（MUST）。値で比べ、同じ段なら等しい。次の段を読んでも、状態は何も変わらず、Screen を出すまでは、何度読んでも同じ段になる。Session は、出ている中で一番手前の Screen の次の段を読める。Screen が無ければ、シーンの次の段になる。Layer から、1つ手前の段をたどれる。番号は、利用者に見せない。（合意: layer-as-position）

#### Scenario: 次の段を、続けて読む

- **WHEN** Session が次の段を2回読む。そこに Screen を出して、もう一度読む。さらに、1段空けて Screen を出して読み、閉じて読む
- **THEN** 最初の2回は同じ段。Screen を出すと、一番手前の Screen の次の段になり、閉じると戻る
- **検証**: 自動 Reading_next_layer_changes_nothing

#### Scenario: 動いていない Session が、次の段を読む

- **WHEN** Session が、呼ばれる前、シーンを読み込んだ直後のフック、中身の中、閉じた後に、次の段を読む
- **THEN** 中身の中では読める。ほかは、ほかの操作と同じ例外になる
- **検証**: 自動 Next_layer_can_be_read_only_while_session_runs

#### Scenario: 次の段に、続けてポップアップを出す

- **WHEN** 中身を出した後に、次の段へポップアップを出し、それが出ている間に、もう1枚を次の段へ出す
- **THEN** 2枚とも出ていて、後から出した方が手前に描かれる。手前から順に答えると、それぞれの結果が届いて閉じる
- **検証**: 自動 Popups_shown_on_next_layer_stack_up

### Requirement: Session は、位置を決めて、Screen を出す

Session は、Layer を指定して Screen を出せなければならない（MUST）。1つの Layer に出せる Screen は1つ。出した順に関係なく、手前の Layer の Screen が手前に描かれる。上に呼んだ Session は、背後の Session の全部の Screen より手前になる。（要件: C6、合意: session-screen-layer）

#### Scenario: 2つの Layer に Screen を出し、その上に Session を呼ぶ

- **WHEN** 2つの Layer に、手前の Layer から先に Screen を出し、その上に Session を呼ぶ
- **THEN** 出した順に関係なく、手前の Layer の Screen が手前に描かれる。1つのプレハブの中の順は保たれる。上に呼んだ Session は、背後の全部の Screen より手前に描かれる
- **検証**: 自動 Layers_are_drawn_from_back_to_front

#### Scenario: 1回の操作で、同じ Layer に2つの Screen を出す

- **WHEN** 次の段を2回読み、それぞれに別の Screen を割り当てて、まとめて出す
- **THEN** 例外になり、直し方（`Next` でたどる）が文で分かる。どちらの Screen にも何も届かない。段を直せば、同じ Screen を出せる
- **検証**: 自動 Two_screens_on_the_same_layer_in_one_operation_are_rejected

#### Scenario: 値を入れていない Layer を渡す

- **WHEN** 値を入れ忘れた Layer を、出す、出して待つ、閉じる、のそれぞれに渡す
- **THEN** どれも例外になり、次の段の読み方が文で分かる
- **検証**: 自動 Unset_layer_is_rejected

### Requirement: 出ている Screen は、Session の一覧で調べる

Session は、出ている Screen の一覧を、奥から手前の順で見せなければならない（MUST）。段を取っただけでは、増えない。Session が閉じると、空になる。（合意: layer-as-position）

#### Scenario: 手前の Layer から先に出し、途中の Screen を閉じる

- **WHEN** 段を3つ取り、手前、奥、間の順に Screen を出し、間の Screen を閉じる
- **THEN** 段を取っただけの間は、一覧は空。出すと、奥から手前の順に並び、外から書き換えられない。閉じた Screen は一覧から外れる。Screen から読める Layer は、出ている間だけある
- **検証**: 自動 Screens_are_listed_from_back_to_front

#### Scenario: 閉じた Session の一覧を読む

- **WHEN** Screen を出した Session を外で持ち続け、閉じた後に、一覧を読む
- **THEN** 空になっている
- **検証**: 自動 Screens_are_empty_after_session_closes

### Requirement: 出ている Screen は、別のルートへ移せない

もう出ている Screen を、別の Session に渡したら、例外にしなければならない（MUST）。ルートを2つ動かすと、別の Session に同じ番号の段ができるので、段だけでなく、属する Session も見る。

#### Scenario: もう1つのルートの、同じ段に出す

- **WHEN** ルートを2つ動かし、片方に出ている Screen を、もう片方の、同じ番号の段に出す
- **THEN** 例外になる。Screen は、元の Session に出たまま
- **検証**: 自動 Shown_screen_cannot_be_shown_in_another_root

### Requirement: 描画の順は、Layer の番号で決まり、番号には上限がある

シーンが載る段は、Session を呼んだときに、背後の Session の一番手前の段の次に決めなければならない（MUST）。シーンを宣言しない Session も、1段使う。スタックが空なら、番号は 0。Canvas の順は「Layer の番号 × 100 + その中での順」にし、再生成したときも同じ順を付ける。番号は 326 まで（Canvas の順の数値の上限のため）。Screen を出すときと、Session を呼ぶときに確かめる。Session ごとの段の数と、重ねる Session の数には、これとは別の上限を設けない。Layer の順に重なるのは、Render Mode と、描くカメラと、Sorting Layer が同じ Canvas どうしで、基盤は、これらを変えない。（要件: C6、合意: unify-session-layer）

#### Scenario: 2つの Layer を使う Session の上に、Session を呼ぶ

- **WHEN** Session が、2つの Layer に Canvas を持つ Screen を出し、その上に Screen を1つ持つ Session を呼ぶ。上を閉じた後に、もう1つ手前の Layer に Screen を出す
- **THEN** 背後の2つの Screen の Canvas の順は 100 からと 200 から。上の Session の Screen は 400 から（シーンの段が 3、Screen の段が 4）。上を閉じた後に出した Screen は 300 から
- **検証**: 自動 Canvas_order_follows_layer_number_across_sessions

#### Scenario: 上に呼んだ Session の、シーンと Screen が、再生成される

- **WHEN** Session の上に、Canvas を置いたシーンを宣言した Session を呼び、Screen を1つ出す。その上に、背後をアンロードする Session を呼び、それが閉じる
- **THEN** シーンの Canvas の順は 100 から、Screen の Canvas の順は 200 からで、再生成した後も変わらない
- **検証**: 自動 Canvas_order_follows_layer_number_before_and_after_reload

#### Scenario: 番号の上限の段に、Screen を出す

- **WHEN** 1つの Session で、326 段目に Screen を出す。その後、次の段に、もう1つ出そうとする
- **THEN** 326 段目の Canvas の順は 32600 から。次の段に出すのは例外になり、渡した Screen は初期化されない
- **検証**: 自動 Screen_can_be_shown_up_to_the_last_layer

#### Scenario: 番号を使い切った状態で、Session を呼ぶ

- **WHEN** 326 段目に Screen を出した Session の上に、Session を呼ぶ
- **THEN** 呼び出しは例外になり、呼んだ Session はスタックに入らない。背後の Session には、何も届かない
- **検証**: 自動 Session_cannot_be_called_when_no_layer_number_is_left

## MODIFIED Requirements

### Requirement: Screen を動かせるのは、Session を書く人だけ

Screen を出す、入れ替える、閉じる操作は、Session の中からだけ行えなければならない（MUST）。Layer を読めるだけの外の仕組みや、Screen からは、Screen を動かせない。Session が指定できるのは、自分のシーンより手前の Layer だけである。背後の Session に出ている Screen の Layer は、シーンより手前ではないので、断る。まだ何も出していない段や、閉じた Session の段は、ただの位置なので、見分けない。そのときも、ほかの Session の Screen は動かない。

#### Scenario: 別の Session の Layer を動かそうとする

- **WHEN** 上に呼ばれた Session が、背後の Session の Screen が出ている Layer を、閉じる、出す、出して待つ、のそれぞれに渡す
- **THEN** どれも例外になり、背後の Session の Screen は出たままで、渡した Screen は初期化されない
- **検証**: 自動 Layer_of_other_session_is_rejected

#### Scenario: 覆われている Session が、上の Session の Layer を閉じようとする

- **WHEN** 上に Session を呼んだ背後の Session が、上の Session の Layer を「閉じる」に渡す
- **THEN** 例外になり、上の Session の Screen は出たままで、破棄されない
- **検証**: 自動 Covered_session_cannot_close_layer_of_upper_session

#### Scenario: 公開されている操作を調べる

- **WHEN** 公開の型の、待つメソッドを調べる
- **THEN** ルートの入口と、差し替える物（演出、ローダー）と、Screen の結果を待つメソッドのほかは、外から呼べない
- **検証**: 自動 Screens_can_be_operated_only_from_inside
