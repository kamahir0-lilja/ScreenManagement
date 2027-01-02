## ADDED Requirements

### Requirement: Screen は、結果を持たない

Screen は、Session が出している間だけあり、自分では終わらず、結果を返す口を持ってはならない（MUST NOT）。閉じるのは、Session が閉じるか入れ替えたときと、Session が終わったときだけ。Screen に起きたことを Session に知らせる方法は、基盤は定めない。（合意: result-only-from-session）

#### Scenario: 公開の型を調べる

- **WHEN** 公開の型を並べる
- **THEN** 継承して書く Screen の型は、引数の型だけを持つ1つ
- **検証**: 自動 Public_types_are_only_the_listed_ones

## MODIFIED Requirements

### Requirement: Screen のライフサイクルは、決まった順で届く

Screen には、初期化、プレハブを読み込んだ直後、入場、退場、インスタンスをアンロードする直前、破棄が、この順で届かなければならない（MUST）。プレハブを持たない Screen には、インスタンスについての通知は届かない。

#### Scenario: Screen を出して、閉じる

- **WHEN** プレハブを持つ Screen を出した Session が、終わって閉じる
- **THEN** 初期化、読み込んだ直後、入場、退場、アンロードする直前、破棄が、この順で1回ずつ届く
- **検証**: 自動 Screen_lifecycle_runs_in_order

#### Scenario: ビューを持たない Screen を出す

- **WHEN** プレハブを持たない Screen を出した Session が、終わって閉じる
- **THEN** 初期化、入場、退場、破棄だけが届く
- **検証**: 自動 Screen_without_view_can_be_shown

### Requirement: 寿命を、キャンセルで受け取れる

Screen は、自分が破棄されたことと、今のインスタンスがアンロードされたことを、それぞれキャンセルとして受け取れなければならない（MUST）。インスタンスが再生成されると、新しいインスタンスの分が渡される。

#### Scenario: ビューが降ろされ、作り直され、最後に破棄される

- **WHEN** Screen が上に背後をアンロードする Session を呼んで戻り、その後に Session が閉じる
- **THEN** インスタンスがアンロードされた時点で、そのインスタンスの分だけがキャンセルされる。再生成したインスタンスには新しい分が付く。破棄されると、Screen の分がキャンセルされる
- **検証**: 自動 View_token_is_canceled_when_view_is_unloaded

#### Scenario: 一度も出なかった Screen

- **WHEN** 2つの Screen をまとめて出し、片方のアセットの読み込みに失敗する
- **THEN** どちらの Screen も破棄され、Screen の分がキャンセルされる。知らせを待っている側は、破棄されたと分かる
- **検証**: 自動 Preload_failure_disposes_screens_and_releases_preloaded_assets

### Requirement: Screen を動かせるのは、Session を書く人だけ

Screen を出す、入れ替える、閉じる操作は、Session の中からだけ行えなければならない（MUST）。Layer を読めるだけの外の仕組みや、Screen からは、Screen を動かせない。Session が指定できるのは、自分のシーンより手前の Layer だけである。背後の Session に出ている Screen の Layer は、シーンより手前ではないので、断る。まだ何も出していない段や、閉じた Session の段は、ただの位置なので、見分けない。そのときも、ほかの Session の Screen は動かない。

#### Scenario: 別の Session の Layer を動かそうとする

- **WHEN** 上に呼ばれた Session が、背後の Session の Screen が出ている Layer を、閉じる、出す、のそれぞれに渡す
- **THEN** どれも例外になり、背後の Session の Screen は出たままで、渡した Screen は初期化されない
- **検証**: 自動 Layer_of_other_session_is_rejected

#### Scenario: 覆われている Session が、上の Session の Layer を閉じようとする

- **WHEN** 上に Session を呼んだ背後の Session が、上の Session の Layer を「閉じる」に渡す
- **THEN** 例外になり、上の Session の Screen は出たままで、破棄されない
- **検証**: 自動 Covered_session_cannot_close_layer_of_upper_session

#### Scenario: 公開されている操作を調べる

- **WHEN** 公開の型の、待つメソッドを調べる
- **THEN** ルートの入口と、差し替える物（演出、ローダー）のほかは、外から呼べない
- **検証**: 自動 Screens_can_be_operated_only_from_inside

### Requirement: Screen が持てるのは、プレハブ1つ

Screen が持てる Unity の側の物は、プレハブ1つでなければならない（MUST）。プレハブのキーは、Screen が、引数から決めて返す（`GetPrefabKey`）。返さない Screen は、プレハブを持たない。キーを決めるのは、出すときの1回だけ。基盤は、プレハブから、所属する Session のシーンに、直接生成する。生成してから移すことはしない。（要件: C3）

#### Scenario: プレハブを持つ Screen を出す

- **WHEN** プレハブを持つ Screen を、Session の Layer に出す
- **THEN** インスタンスは、所属する Session のシーンにいる。インスタンスのコンポーネントが最初に動く時点で、もうそのシーンにいる
- **検証**: 自動 Prefab_is_instantiated_into_session_scene

#### Scenario: プレハブのキーを返す Screen を、出して閉じる

- **WHEN** プレハブのキーを返す Screen を出した Session が、終わって閉じる
- **THEN** 返したキーのプレハブから生成される。アセットの読み込みと解放は、1回ずつ行われる
- **検証**: 自動 Prefab_asset_is_loaded_and_released_once_per_screen

#### Scenario: Screen を入れ替える

- **WHEN** プレハブを持つ Screen が載っている Layer に、別の Screen を出す
- **THEN** 出ていった Screen の、プレハブのインスタンスは、破棄される。Session のシーンに残るのは、今出ている Screen のインスタンスだけ
- **検証**: 自動 Closed_screen_instance_is_destroyed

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
- **THEN** 2枚とも出ていて、後から出した方が手前に描かれる。手前から順に閉じると、奥の物は出たまま残る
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

- **WHEN** 値を入れ忘れた Layer を、出す、閉じる、のそれぞれに渡す
- **THEN** どれも例外になり、次の段の読み方が文で分かる
- **検証**: 自動 Unset_layer_is_rejected

## REMOVED Requirements

### Requirement: Screen の結果は、出した側が受け取る

**Reason**: 結果を返すのは、Session だけにする（合意: result-only-from-session）。Screen は、起きたことを Session に知らせるだけになる。

**Migration**: Screen に C# のイベントなどを置き、Session が受け取って、`RunAsync` で待つ。答えを待つ画面は、待つメソッドを、自分の Screen に書く。
