## MODIFIED Requirements

### Requirement: Layer は、重なりの位置だけを表す値

Layer は、奥から何段目かだけを表す値でなければならない（MUST）。値で比べ、同じ段なら等しい。次の段を読んでも、状態は何も変わらず、Screen を出すまでは、何度読んでも同じ段になる。Session は、出ている中で一番手前の Screen の次の段を読める。Screen が無ければ、シーンの次の段になる。Layer から、1つ手前の段をたどれる。番号は、利用者に見せない。（合意: layer-as-position）

#### Scenario: 次の段を、続けて読む

- **WHEN** Session が次の段を2回読む。そこに Screen を出して、もう一度読む。さらに、1段空けて Screen を出して読み、閉じて読む
- **THEN** 最初の2回は同じ段。Screen を出すと、一番手前の Screen の次の段になり、閉じると戻る
- **検証**: 自動 Reading_next_layer_changes_nothing

#### Scenario: 動いていない Session が、次の段を読む

- **WHEN** Session が、呼ばれる前、シーンを読み込んだ直後のフック、`StartAsync` の中、閉じた後に、次の段を読む
- **THEN** `StartAsync` の中では読める。ほかは、ほかの操作と同じ例外になる
- **検証**: 自動 Next_layer_can_be_read_only_while_session_runs

#### Scenario: 次の段に、続けてポップアップを出す

- **WHEN** 中身を出した後に、次の段へポップアップを出し、それが出ている間に、もう1枚を次の段へ出す
- **THEN** 2枚とも出ていて、後から出した方が手前に描かれる。手前から順に閉じると、奥の物は出たまま残る
- **検証**: 自動 Popups_shown_on_next_layer_stack_up
