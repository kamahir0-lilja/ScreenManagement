## ADDED Requirements

### Requirement: 呼ぶのに失敗しても、何も無い画面は見せない

画面を隠した後に、呼ぶのに失敗したときは、閉じたときと同じ決まりで、画面を見せなければならない（MUST）。最前面に戻った Session に見せる物（シーンのアセットか、プレハブのインスタンス）があれば、再開を届けた後に見せる。無ければ、次に見せる物が出るまで、隠したままにする。さらに背後に見せる物があっても、同じである。最前面に戻った Session が閉じるときは、その下の Session について、同じ決まりで決める。最前面に戻った Session もこれから閉じるなら、再開も届けず、閉じ終わるまで隠したままにする。スタックが空になったら見せる。

#### Scenario: Screen を出していない Session から呼んだ Session の、シーンの読み込みに失敗する

- **WHEN** 画面を隠す演出を設定して、Screen を出していない Session から、シーンのアセットを持つ Session を呼ぶ。シーンの読み込みに失敗するか、読み込みの途中でキャンセルする。呼んだ側は、例外を受け止めて、Screen を出す
- **THEN** 例外が届いたとき、画面は隠れたまま。Screen を出し終えると、画面が見える。画面を見せる演出は、そのときの1回だけ行われる
- **検証**: 自動 Cover_stays_when_scene_load_fails_over_session_showing_nothing

#### Scenario: プレハブを持つ Screen を出している Session から呼んだ Session の、シーンの読み込みに失敗する

- **WHEN** 画面を隠す演出を設定して、プレハブを持つ Screen を出している Session から、シーンのアセットを持つ Session を呼ぶ。シーンの読み込みに失敗するか、読み込みの途中でキャンセルする
- **THEN** 呼んだ側の Screen に再開が届いた後に、画面が見える
- **検証**: 自動 Cover_is_lifted_when_scene_load_fails_over_session_showing_a_screen

#### Scenario: シーンの読み込みに失敗した後、そのまま Session が終わる

- **WHEN** 画面を隠す演出を設定して、Screen を出していない Session から、シーンのアセットを持つ Session を呼び、シーンの読み込みに失敗するか、途中でキャンセルする。呼んだ側は、例外を受け止めずに終わる。その背後には、プレハブを持つ Screen を出している Session がある場合と、何も無い場合（ルート）がある
- **THEN** どちらの場合も、失敗したときは画面は隠れたままで、Session が閉じた後に、1回だけ画面が見える
- **検証**: 自動 Cover_is_lifted_when_session_ends_after_failed_scene_load

#### Scenario: シーンの読み込みの途中に、背後の Session ごとキャンセルする

- **WHEN** 画面を隠す演出を設定して、Screen を出している Session から、シーンのアセットを持つ Session を呼び、シーンの読み込みの途中で、背後の Session に渡したトークンをキャンセルする
- **THEN** 背後の Session が閉じ終わるまで、画面は隠れたまま。全部閉じた後に、画面が見える
- **検証**: 自動 Cover_stays_until_lower_closes_when_both_are_canceled_during_scene_load
