## ADDED Requirements

### Requirement: 描画の順は、Layer の番号で決まる

Session は、呼ばれたときに、シーンが載る Layer を1つ取らなければならない（MUST）。シーンを宣言しない Session も、1つ取る。新しい Layer の番号は、シーンの Layer も、後から足す Layer も、スタックの一番手前の Layer の番号に1を足した物にする。スタックが空なら 0 にする。Canvas の順は「Layer の番号 × 100 + その中での順」にする。シーンやプレハブを再生成したときも、同じ順を付ける。Layer の順に重なるのは、Render Mode と、描くカメラと、Sorting Layer が同じ Canvas どうしで、基盤は、これらを変えない。番号は 326 まで（Canvas の順の数値の上限のため）。Session ごとの Layer の数と、重ねる Session の数には、これとは別の上限を設けない。番号は、利用者に見せない。（要件: C6、合意: unify-session-layer）

#### Scenario: 2つの Layer を足した Session の上に、Session を呼ぶ

- **WHEN** Session が Layer を2つ足して、それぞれに Canvas を持つ Screen を出し、その上に Screen を1つ持つ Session を呼ぶ。上を閉じた後に、Layer をもう1つ足して Screen を出す
- **THEN** 背後の2つの Layer の Canvas の順は 100 からと 200 から。上の Session の Screen は 400 から（シーンの Layer が 3、足した Layer が 4）。上を閉じた後に足した Layer は 300 から
- **検証**: 自動 Canvas_order_follows_layer_number_across_sessions

#### Scenario: 上に呼んだ Session の、シーンと Screen が、再生成される

- **WHEN** Session の上に、Canvas を置いたシーンを宣言した Session を呼び、Layer を1つ足して Screen を出す。その上に、背後をアンロードする Session を呼び、それが閉じる
- **THEN** シーンの Canvas の順は 100 から、Screen の Canvas の順は 200 からで、再生成した後も変わらない
- **検証**: 自動 Canvas_order_follows_layer_number_before_and_after_reload

#### Scenario: 番号の上限まで、Layer を足す

- **WHEN** 1つの Session に、Layer を326枚足し、最後の Layer に Screen を出す。その後、もう1枚足そうとする
- **THEN** 326枚目の Layer の Canvas の順は 32600 から。327枚目は、例外になる
- **検証**: 自動 Session_can_add_layers_up_to_the_total_limit

#### Scenario: 番号を使い切った状態で、Session を呼ぶ

- **WHEN** Layer を326枚足した Session の上に、Session を呼ぶ
- **THEN** 呼び出しは例外になり、呼んだ Session はスタックに入らない。背後の Session には、何も届かない
- **検証**: 自動 Session_cannot_be_called_when_no_layer_number_is_left

### Requirement: Layer は、重なりの1段

Layer は、重なりの1段でなければならない（MUST）。載せられるのは、Session のシーンか、Screen 1つだけで、Screen を出していない Layer は空になる。利用者に見せるのは、Session が足した Layer だけにする。シーンの Layer には Screen を出せないので、Session の Layer の一覧に入れない。利用者は、Layer から、持ち主の Session、今出ている Screen、まだ使えるかを読める。Screen からも、出ている Layer を読める。持ち主の Session が閉じた Layer は、使えない。（合意: unify-session-layer）

#### Scenario: 足した Layer を読む

- **WHEN** Session が Layer を2つ足し、奥の Layer に Screen を出し、閉じる
- **THEN** 足す前の Layer の一覧は空で、足した後は、足した Layer が奥から順に並ぶ。Layer からは、持ち主の Session と、今出ている Screen を読める。Screen からは、出ている Layer を読め、出ていない間は無い
- **検証**: 自動 Layer_tells_its_session_and_current_screen

#### Scenario: 持ち主の Session が閉じた後に、Layer を読む

- **WHEN** Session が足した Layer を、外で持ち続け、Session が閉じた後に読む
- **THEN** その Layer は、使えないと答え、出ている Screen も無い
- **検証**: 自動 Layer_becomes_invalid_when_session_closes

#### Scenario: Layer の代わりに、null を渡す

- **WHEN** Layer に出ていない Screen の Layer（null）を、出す、出して待つ、閉じる、のそれぞれに渡す
- **THEN** どれも、Layer が null だと分かる例外になる
- **検証**: 自動 Null_layer_is_rejected

## REMOVED Requirements

### Requirement: 描画の順は、Layer の通し番号で付ける

**Reason**: Session のシーンにも Layer を持たせたので、Layer の番号だけで説明できるようになった。付く順は変わらない。

**Migration**: 同じ中身の項目を、「描画の順は、Layer の番号で決まる」として足してある。`SessionLayer.Index` は無くなった。Session の中での順は、`Layers` の並びで分かる。

### Requirement: Layer は、場所を表す値

**Reason**: 外から Screen を動かせないことは、操作を Session の中からだけ呼べるようにしたことで守られている。値にして実体と分ける必要が無くなったので、1つの型にまとめた。

**Migration**: `default(SessionLayer)` と `SessionLayer?` は、null になる。同じ Layer かどうかは、今までどおり `==` で比べられる。
