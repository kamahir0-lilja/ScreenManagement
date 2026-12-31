# Spec Delta

## ADDED Requirements

### Requirement: Screen を動かせるのは、Session を書く人だけ

Screen を出す、入れ替える、閉じる操作と、Layer を足す操作は、Session の中からだけ行えなければならない（MUST）。Layer を読めるだけの外の仕組みや、Screen からは、Layer の Screen を動かせない。Session が動かせるのは、自分が足した Layer だけである。

#### Scenario: 公開されている操作を調べる

- **WHEN** Layer の値と Session の、外から呼べるメソッドを調べる
- **THEN** Layer の値には Screen を動かすメソッドが無く、Session の「出す」「出して待つ」「閉じる」「Layer を足す」は、Session の中からだけ呼べる
- **検証**: 自動 Layer_value_exposes_no_operations

#### Scenario: 別の Session の Layer を動かそうとする

- **WHEN** 上に呼ばれた Session が、下の Session の Layer を、閉じる、出す、出して待つ、のそれぞれに渡す
- **THEN** どれも例外になり、下の Session の Screen は載ったままで、渡した Screen は初期化されない
- **検証**: 自動 Layer_of_other_session_is_rejected

#### Scenario: 覆われている Session が、上の Session の Layer を閉じようとする

- **WHEN** 上に Session を呼んだ下の Session が、上の Session の Layer を「閉じる」に渡す
- **THEN** 例外になり、上の Session の Screen は載ったままで、破棄されない
- **検証**: 自動 Covered_session_cannot_close_layer_of_upper_session

### Requirement: Layer は、場所を表す値

Layer は、持ち主の Session と、奥から数えた番号だけを持つ、変わらない値でなければならない（MUST）。同じ Layer を指す値どうしは等しい。値からは、持ち主、番号、今載っている Screen を読める。Screen からも、載っている Layer を同じ値で読める。どの Layer も指していない値は、操作に使えない。持ち主の Session が閉じた後の値は、どの Layer も指さない。

#### Scenario: 同じ Layer を指す値を比べる

- **WHEN** Session が Layer を2つ足し、足したときに受け取った値と、Session の Layer の一覧から読んだ値を比べる
- **THEN** 同じ Layer を指す値は等しく、別の Layer を指す値は等しくない。値から、番号、持ち主、今載っている Screen を読める。Screen からも、載っている Layer を同じ値で読め、出ていない間は無い
- **検証**: 自動 Layer_values_are_equal_when_they_point_to_same_layer

#### Scenario: どの Layer も指していない値を使う

- **WHEN** どの Layer も指していない値から割り当てを作る、または、その値を「閉じる」に渡す
- **THEN** 例外になる。その値は、持ち主も、載っている Screen も持たない
- **検証**: 自動 Default_layer_value_is_rejected

#### Scenario: 持ち主の Session が閉じた後の値を読む

- **WHEN** Session が足した Layer の値を、外で持ち続け、Session が閉じた後に読む
- **THEN** その値は、今ある Layer を指していないと答え、載っている Screen も持たない
- **検証**: 自動 Layer_value_becomes_invalid_when_session_closes
