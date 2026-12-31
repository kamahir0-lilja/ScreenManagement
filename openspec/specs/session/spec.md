# session Specification

## Purpose

呼んで結果を待つ単位である Session の動作を定める。呼ぶ、待つ、下にある Session のビューの扱い、覆われている間の決まり、キャンセル、失敗したときの扱い、画面を覆う演出を含む。

## Requirements

### Requirement: Session を呼んで結果を待てる

呼ぶ側は、引数を渡して Session を呼び、その場で結果を待てなければならない（MUST）。Session は使い捨てで、同じ実体を2回呼ぶことはできない。（要件: C1、合意: session-screen-layer）

#### Scenario: Session を呼ぶ

- **WHEN** 引数を渡して Session を呼ぶ
- **THEN** Session の中身が引数を受け取り、戻した値が呼ぶ側に届く。閉じた Session は、積まれたままにならない
- **検証**: 自動 Call_returns_result_of_session

#### Scenario: 同じ Session をもう一度呼ぶ

- **WHEN** 一度呼んだ Session を、もう一度呼ぶ
- **THEN** 例外になる
- **検証**: 自動 Session_cannot_be_called_twice

### Requirement: Screen だけで呼べる

Screen は、Session を書かなくても、単独で呼んで結果を待てなければならない（MUST）。（要件: C1）

#### Scenario: Screen を単独で呼ぶ

- **WHEN** Screen を単独で呼び、Screen が結果を返す
- **THEN** 結果が呼ぶ側に届き、Screen は破棄される
- **検証**: 自動 Screen_called_alone_returns_its_result

### Requirement: Screen からも Session を呼べる

Layer に出ている Screen は、自分を呼ぶ側として Session を呼び、結果を待てなければならない（MUST）。（要件: C1、合意: session-screen-layer）

#### Scenario: Screen が Session を呼ぶ

- **WHEN** Layer に出ている Screen が、下を降ろす Session を呼び、その Session が結果を返す
- **THEN** 結果は呼んだ Screen の側で受け取れる。待っている間に降ろされていたビューは、戻ったときに作り直されている
- **検証**: 自動 Screen_can_call_session_and_continue_after_it

### Requirement: 覆われる Session の全 Screen に、一時停止と再開が届く

Session を呼ぶと、下にある Session は覆われる。覆われるとき、その Session の Layer に出ている全部の Screen に、手前の Layer から順に一時停止が届かなければならない（MUST）。上の Session が閉じて先頭に戻るとき、全部の Screen に、奥の Layer から順に再開が届かなければならない（MUST）。（合意: session-screen-layer）

#### Scenario: 3つの Layer に Screen を出した Session の上に、Session を呼ぶ

- **WHEN** 3つの Layer に Screen を出した Session の上に Session を呼び、それが閉じる
- **THEN** 呼んだときは手前の Layer から3つ全部に一時停止が届き、閉じたときは奥の Layer から3つ全部に再開が届く
- **検証**: 自動 Covered_session_pauses_and_resumes_all_screens

### Requirement: 呼ばれる Session は、下のビューを降ろせる

呼ばれる Session は、下にある Session のビューを降ろす（破棄する）ことを選べなければならない（MUST）。降ろしたビューは、その Session が閉じたときに作り直される。降ろされている間も、下の Session と Screen の本体は残り、待っていた処理は続きから再開する。（要件: C2、C3、合意: session-screen-layer）

#### Scenario: 下を降ろす Session を呼んで、結果を待つ

- **WHEN** Screen を出した Session が、下を降ろす Session を呼んで結果を待つ
- **THEN** 待っている間、下のビューは破棄され、受け取っていたビューの参照は外れる。上が閉じると、ビューは作り直され、作り直したことが再開のときに分かる。待っていた処理は、待つ前の変数を持ったまま、結果を受け取って続く
- **検証**: 自動 Unload_below_unloads_and_restores_lower_views

### Requirement: 選ばなければ、下のビューは止まる

呼ばれる Session が下のビューの扱いを選ばなければ、下のビューは止まり（非アクティブになり）、閉じたときに元に戻らなければならない（MUST）。止めずにそのまま動かすことも選べる。開発用に、どの Session を呼んだときも下を降ろす設定を持つ。

止める時期は、次のとおり。

- 止めるのは、呼ばれた Session が見せる物を出し終えたときで、それまでは下を見せたままにする。画面を覆っている間に、ビューを持つ Screen を出すときは、ビューを読み込む前に止める。
- 呼ばれた Session が Screen を出さなくても、その上に呼ばれた、下を隠す（止める、降ろす）Session が見せる物を出したら、止める。下をそのまま動かす Session が出しても、止めない。
- 一度止めたら、その Session が閉じるまで、止めたままにする。
- 先に止めたのに、見せる物が出なかったら（失敗した、読み込んでも何も作らないビューだった）、元に戻す。

#### Scenario: 下の扱いを選ばない

- **WHEN** 下の扱いを選んでいない Session を呼ぶ
- **THEN** 下のビューは止まるが、破棄はされない。閉じると、同じビューが動き出す
- **検証**: 自動 Below_is_deactivated_by_default

#### Scenario: 呼ばれた Session が、Screen を出す前に待つ

- **WHEN** 下の扱いを選んでいない Session を呼び、その Session が Screen を出す前に待つ
- **THEN** 一時停止は、呼んだ時点で下に届く。下のビューは、上が Screen を出し終えるまで見えたままで、出し終えたときに止まる
- **検証**: 自動 Lower_view_stays_until_upper_session_shows_a_screen

#### Scenario: 画面を覆っている間に、最初の Screen を出す

- **WHEN** 画面を覆う演出があるときに、下の扱いを選んでいない Screen を単独で呼ぶ
- **THEN** 下のビューは、上のビューを読み込む前に止まる
- **検証**: 自動 Lower_is_stopped_before_upper_view_loads_when_covered

#### Scenario: 覆っている間に、最初の Screen を出すのに失敗する

- **WHEN** 下の扱いを選んでいない Session が、画面を覆う演出を渡して最初の Screen を出し、ビューの読み込みに失敗して、何も出さずに待つ
- **THEN** 下のビューは、止めたままにならず、動き出す
- **検証**: 自動 Failed_first_show_under_cover_does_not_leave_lower_stopped

#### Scenario: 覆っている間に、ビューを持たない Screen を最初に出す

- **WHEN** 画面を覆う演出があるときに、下の扱いを選んでいない Session が、ビューを持たない Screen を最初に出して、待つ
- **THEN** 下のビューは、入場のフックの間も、出し終えた後も、止まらない
- **検証**: 自動 Lower_stays_active_when_first_screen_under_cover_has_no_view

#### Scenario: 覆っている間に、読み込んでも何も作らないビューの Screen を最初に出す

- **WHEN** 画面を覆う演出があるときに、下の扱いを選んでいない Session が、読み込んでもルートを作らないビューの Screen を最初に出して、待つ
- **THEN** 出し終えた後、下のビューは動いている
- **検証**: 自動 Lower_is_restored_when_first_screen_under_cover_has_no_roots

#### Scenario: Screen を出さない Session が、下を隠す Screen を順に呼ぶ

- **WHEN** ビューを出している Session の上に、Screen を出さない Session を呼び、その Session が、下を止める Screen と、下を降ろす Screen を、間を空けて順に単独で呼ぶ
- **THEN** 1つ目が閉じてから2つ目が出るまでの間、一番下のビューは止まったままで、作り直されない。全部閉じたときに、1回だけ元に戻る
- **検証**: 自動 Lower_stays_hidden_between_screens_called_by_session_without_views

#### Scenario: Screen を出さない Session が、下をそのまま動かす Screen を呼ぶ

- **WHEN** ビューを出している Session の上に、Screen を出さない Session を呼び、その Session が、下をそのまま動かす Screen を単独で呼ぶ
- **THEN** 一番下のビューは、止まらない
- **検証**: 自動 Lower_stays_active_under_keep_active_screen_called_by_session_without_views

#### Scenario: 元から止めてあった物があるビューを、止めて戻す

- **WHEN** 利用者が最初から止めてある物を含むビューが、上に Session を呼ばれて止まり、戻る
- **THEN** 基盤が止めた物だけが動き出す。元から止めてあった物は、止まったまま
- **検証**: 自動 Deactivation_keeps_initially_inactive_objects_inactive

#### Scenario: そのまま動かす、を選ぶ

- **WHEN** 下をそのまま動かす、と選んだ Session を呼ぶ
- **THEN** 下のビューは止まらない。一時停止は届く
- **検証**: 自動 Keep_active_leaves_lower_views_active

#### Scenario: 開発用の設定を入れる

- **WHEN** どの Session でも下を降ろす設定を入れて、下の扱いを選んでいない Session を呼ぶ
- **THEN** 下のビューは降ろされ、閉じると作り直される
- **検証**: 自動 Always_unload_below_switch_unloads_for_any_session

### Requirement: 下の Session には、入力が届かない

Session が積まれた時点（呼ぶ操作の中で、下への一時停止と、覆う演出が済んだ後）から、下の Session のビューへの入力は届かなくならなければならない（MUST）。下のビューをそのまま動かす場合も、呼ばれた Session がまだ Screen を出していない場合も同じ。

- 基盤は、先頭でない Session のビューの中にある、当たり判定の部品（uGUI の `GraphicRaycaster`、ビューの中のカメラに付けた `PhysicsRaycaster` など）を切る。先頭に戻ったときに、基盤が切った物だけを戻す。
- 画面を遮る板は置かない。先頭の Session の入力（カメラに描く UI、3D の物への入力、Layer どうし）は、遮らない。
- ビューの外にある物と、覆われている間に下のビューが後から作った当たり判定の部品は、切らない。

#### Scenario: 下をそのまま動かす Session の、奥の Layer を押す

- **WHEN** 下をそのまま動かす Session を呼び、奥の Layer に当たり判定のあるビュー、手前の Layer に当たり判定の無いビューを出して、画面の中央を押す
- **THEN** 入力は、手前の Layer を抜けて、奥の Layer に届く。下の Session のビューには、当たらない
- **検証**: 自動 Input_reaches_all_layers_of_top_session_but_not_lower_session

#### Scenario: 上の Session のビューが、カメラに描く UI

- **WHEN** 画面に直接描く UI のビューを出している Session の上に、カメラに描く UI のビューの Screen を呼んで、画面の中央を押す
- **THEN** 入力は、上の Session のビューに届く
- **検証**: 自動 Input_reaches_camera_space_view_of_upper_session

#### Scenario: 当たり判定の部品が複数あるビューを、覆って戻す

- **WHEN** UI の当たり判定、3D の物への当たり判定、利用者が切ってある当たり判定を持つビューの Session の上に、Session を呼んで、閉じる
- **THEN** 覆われている間は、有効だった2つが切られる。戻ったときに、その2つだけが有効に戻る。利用者が切ってあった物は、切れたまま
- **検証**: 自動 Covering_disables_enabled_raycasters_and_restores_only_those

### Requirement: 覆われた Session の物には、選択が残らない

覆われた Session のビューの物が選択されていてはならない（MUST）。キーやパッドの決定は、当たり判定を通らずに、選択中の物へ届くため。

- Session が積まれたときに、覆われた Session のビューの物が選択されていたら、選択を外す。
- Session が2つ以上積まれている間は、選択を毎フレーム見る。覆われた Session のビューの物に選択が移ったら、直前に選択されていた、覆われていない物へ戻す。無ければ、外す。uGUI のキーやパッドでの移動は、当たり判定に関係なく、近くの選べる物へ選択を移すため。
- 戻ったときに、覆われる前の選択を戻すことはしない。

#### Scenario: 呼ばれた Session が、Screen を出す前に待つ間に、下を押す

- **WHEN** UI を選択中のビューを出している Session の上に、Session を呼び、その Session が Screen を出す前に待つ
- **THEN** 下のビューは見えているが、入力は当たらず、選択は外れる。上が閉じると、また当たる
- **検証**: 自動 Lower_session_gets_no_input_from_the_moment_upper_is_called

#### Scenario: 下をそのまま動かす Session で、キーやパッドの移動を送る

- **WHEN** ボタンのあるビューの Session の上に、下をそのまま動かす Screen を呼び、その Screen のボタンを選択して、下向きの移動を送る。続けて、決定を送る
- **THEN** uGUI が下の Session のボタンへ移した選択は、元のボタンへ戻る。決定は、下の Session のボタンに届かない
- **検証**: 自動 Selection_does_not_stay_on_lower_session_kept_active

### Requirement: 降ろす順と、作り直す順が決まっている

下のビューを降ろすときは、上の Session から、その中では手前の Layer の Screen から順に降ろさなければならない（MUST）。作り直すときは、下の Session から、その中では奥の Layer の Screen から順に作り直し、全部のビューが揃ってから再開を届けなければならない（MUST）。（要件: C5）

#### Scenario: 2つの Layer に Screen を出した Session の上に、下を降ろす Session を呼ぶ

- **WHEN** 2つの Layer に Screen を出した Session の上に、下を降ろす Session を呼び、それが閉じる
- **THEN** 降ろすのは手前の Layer から、作り直すのは奥の Layer から行われる。再開は、2つとも作り直した後に届く
- **検証**: 自動 Unload_and_restore_follow_layer_order

#### Scenario: ビューが残っている2つの Session の上に、下を降ろす Session を呼ぶ

- **WHEN** 下をそのまま動かす Session を重ねて2つの Session のビューが残っている状態で、その上に下を降ろす Session を呼び、それが閉じる
- **THEN** 降ろすのは上の Session から、作り直すのは下の Session から行われる
- **検証**: 自動 Sessions_are_unloaded_from_top_and_restored_from_bottom

### Requirement: 覆われている Session は操作できない

上に Session が呼ばれている間、覆われている Session への操作（Layer を足す、Screen を出す、Screen を閉じる、Session を呼ぶ）は、例外にならなければならない（MUST）。覆われている Session の中身が先に終わった場合は、上の Session が閉じるまで、閉じるのを待たなければならない（MUST）。

#### Scenario: 覆われている Session を操作する

- **WHEN** 上に Session が呼ばれている間に、下の Session で Layer を足す、Screen を出す、Screen を閉じる、Session を呼ぶ
- **THEN** どれも例外になり、下の Session に出ている Screen は変わらない
- **検証**: 自動 Covered_session_rejects_operations

#### Scenario: 覆われている Session の中身が先に終わる

- **WHEN** 上に Session を呼んだまま、下の Session の中身が終わる
- **THEN** 上の Session が開いている間は、下の Session は閉じない。上が閉じた後に、下が閉じて結果が届く
- **検証**: 自動 Covered_session_finishes_after_upper_closes

### Requirement: キャンセルすると、上から順に閉じる

Session を呼ぶときに渡したトークンをキャンセルすると、その Session の上に呼ばれている Session が上から順に閉じ、最後にその Session が閉じなければならない（MUST）。待っていた側には、キャンセルが届く。これから閉じる Session は、上が閉じても再開させず、降ろしてあったビューは作り直さず、止めてあったビューも動かさない。これは、キャンセルの通知が届く順によらない。別のスレッドでキャンセルされても、閉じる手続きはメインスレッドで行う。

#### Scenario: 上に Session を呼んでいる Session をキャンセルする

- **WHEN** Screen を出して上に Session を呼んでいる Session の、トークンをキャンセルする
- **THEN** 上の Session が先に閉じ、次に下の Session が閉じる。待っていた側には、キャンセルが届く
- **検証**: 自動 Canceling_lower_session_closes_upper_sessions_first

#### Scenario: 下の中身が待ちに入った後で上を呼び、下をキャンセルする

- **WHEN** Screen を出して待っている Session の上に、後から、下を降ろす Session を呼び、下の Session のトークンをキャンセルする
- **THEN** 上が先に閉じ、次に下が閉じる。下の Screen に再開は届かず、下のビューは作り直されない
- **検証**: 自動 Cancel_does_not_resume_lower_session_when_upper_was_called_later

#### Scenario: 上と下に、同じトークンを渡してキャンセルする

- **WHEN** 下の Session と、その上に呼んだ下を降ろす Session に、同じトークンを渡して、キャンセルする
- **THEN** 上が先に閉じ、次に下が閉じる。下の Screen に再開は届かず、下のビューは作り直されない
- **検証**: 自動 Cancel_with_shared_token_does_not_resume_lower_session

#### Scenario: 3つ重ねた Session の、一番下をキャンセルする

- **WHEN** Session を3つ重ね、上の2つにはトークンを渡さず、一番下のトークンをキャンセルする
- **THEN** 上から順に閉じる。真ん中と一番下の Screen に再開は届かず、ビューは作り直されない
- **検証**: 自動 Cancel_does_not_resume_middle_session_of_three

#### Scenario: 別のスレッドでキャンセルする

- **WHEN** メインスレッドではないスレッドで、Session のトークンをキャンセルする
- **THEN** Session は閉じ、Screen の破棄はメインスレッドで行われる
- **検証**: 自動 Cancel_from_another_thread_closes_on_main_thread

#### Scenario: 中身がトークンを見ていない Session をキャンセルする

- **WHEN** 渡されたトークンを見ずに待ち続けている Session の、トークンをキャンセルする
- **THEN** Session は閉じ、Screen は破棄され、待っていた側にキャンセルが届く
- **検証**: 自動 Cancel_closes_session_even_if_its_code_ignores_the_token

#### Scenario: 下のビューが降ろされたまま、まとめて閉じる

- **WHEN** 上に下を降ろす Session を呼んでいる Session の、トークンをキャンセルする
- **THEN** 下のビューは、作り直されずに閉じる。降ろす直前の通知は重ねて届かず、読み込んだ直後の通知と同じ回数になる
- **検証**: 自動 Screen_closed_while_unloaded_gets_view_unload_only_once

#### Scenario: 下のビューが降ろされたまま閉じるときの、ビューハンドルの解放

- **WHEN** 上に下を降ろす Session を呼んでいる Session の、トークンをキャンセルする
- **THEN** 下のビューハンドルの解放は、降ろしたときの1回だけ呼ばれる。閉じるときに、重ねて呼ばれない
- **検証**: 自動 View_handle_is_released_once_when_closed_while_unloaded

#### Scenario: 下のビューが止められたまま、まとめて閉じる

- **WHEN** 上に、下を止める Session を呼んでいる Session の、トークンをキャンセルする
- **THEN** 下のビューは、止まったまま破棄される。閉じる前に、もう一度動き出さない
- **検証**: 自動 Canceled_lower_session_is_not_shown_again_before_closing

#### Scenario: キャンセル済みのトークンで呼ぶ

- **WHEN** すでにキャンセルされているトークンを渡して呼ぶ
- **THEN** 何も始めずに、キャンセルが届く
- **検証**: 自動 Canceled_token_before_call_throws_without_opening

### Requirement: 操作の途中に来た操作は拒む

操作（Session を呼ぶ・閉じる、Screen を出す・閉じる）の途中に、別の操作が来たら、待たせずに例外にしなければならない（MUST）。ライフサイクルのフックの中から操作した場合も同じで、互いに待ち合って止まってはならない。

#### Scenario: Screen を出している途中に、別の操作をする

- **WHEN** Screen の入場が終わる前に、別の Screen を出す、または Session を呼ぶ
- **THEN** 後から来た操作は例外になり、何も始めない。先の操作は最後まで進む
- **検証**: 自動 Operation_during_operation_is_rejected

#### Scenario: フックの中から操作する

- **WHEN** Screen の入場のフックの中から、別の Screen を出す
- **THEN** 止まらずに例外になる。出そうとしていた Screen は片付く
- **検証**: 自動 Operation_from_hook_is_rejected_instead_of_hanging

### Requirement: Session の中身が失敗したら、閉じて、下を元に戻す

Session の中身が例外で終わったら、その Session を閉じ、降ろしていた下のビューを作り直し、呼んだ側を再開させてから、原因を呼んだ側に返さなければならない（MUST）。

#### Scenario: Screen を出した後に、中身が例外を投げる

- **WHEN** 下を降ろす Session が、Screen を出した後に例外を投げる
- **THEN** その Session の Screen は破棄され、下のビューは作り直され、呼んだ側は再開する。例外は、呼んだ側で受け取れる
- **検証**: 自動 Exception_in_run_closes_session_and_restores_below

#### Scenario: 下を降ろす Screen が、自分のビューを読み込めない

- **WHEN** 下を降ろす Screen を単独で呼び、そのビューを読み込めない
- **THEN** 原因がそのまま届く。開けなかった Session は積まれたままにならず、いったん降ろした下のビューは作り直され、呼んだ側は再開する
- **検証**: 自動 Load_failure_of_screen_called_alone_restores_lower_views

### Requirement: 閉じる途中の例外は、記録して続ける

閉じる途中のフック（退場、破棄）や、下のビューの作り直しが例外を投げても、ログに記録して、閉じる処理を最後まで続けなければならない（MUST）。確定した結果は、そのまま呼んだ側に返る。

#### Scenario: 退場のフックが例外を投げる

- **WHEN** 結果を返した Screen の、退場のフックが例外を投げる
- **THEN** 例外はログに出る。破棄、下のビューの作り直し、呼んだ側の再開まで進み、結果はそのまま返る
- **検証**: 自動 Exception_in_exit_on_close_is_logged_and_close_continues

#### Scenario: 破棄のフックが例外を投げる

- **WHEN** 結果を返した Screen の、破棄のフックが例外を投げる
- **THEN** 例外はログに出る。Session は閉じ、結果はそのまま返る
- **検証**: 自動 Exception_in_dispose_is_logged_and_does_not_stop_closing

#### Scenario: 寿命の通知に登録した処理が例外を投げる

- **WHEN** 2つの Layer に Screen を出した Session が閉じるときに、手前の Screen の寿命の通知に登録した処理が例外を投げる
- **THEN** 例外はログに出る。奥の Screen の破棄まで進み、Session は積まれたままにならない
- **検証**: 自動 Exception_in_lifetime_callback_does_not_leave_session_stacked

#### Scenario: 下のビューを作り直せない

- **WHEN** 降ろしていた下のビューが、作り直すときに読み込めない
- **THEN** 例外はログに出る。上の結果はそのまま返り、下の Session は積まれたままで、最後まで動ける
- **検証**: 自動 Failed_restore_is_logged_and_session_continues

### Requirement: 画面を覆う演出は、呼ぶときに始まり、Screen を出し終えたときに外れる

覆う演出が設定されていれば、Session を呼ぶときに画面を覆い、その Session が Screen を出し終えたときに覆いを外さなければならない（MUST）。複数の Layer にまとめて出したときは、全部の入場が終わってから外す。閉じるときは、Screen に退場を届けてから覆い、覆っている間にビューを破棄する。Screen を出していない Session が先頭の間は、覆ったままにする。

#### Scenario: 3つの Layer に、まとめて Screen を出す

- **WHEN** 覆う演出を設定して Session を呼び、3つの Layer にまとめて Screen を出し、その後に閉じる
- **THEN** 覆ってから読み込み、3つのビューが揃ってから入場が届き、最後に覆いが外れる。閉じるときは、退場が届いてから覆い、覆っている間に破棄し、最後に覆いが外れる
- **検証**: 自動 Cover_is_lifted_after_show_batch

#### Scenario: Screen を出さない Session が、Screen を順に呼ぶ

- **WHEN** Screen を出さない Session が、Screen を2つ、順に単独で呼ぶ
- **THEN** 1つ目が閉じてから2つ目が出るまで、覆いは外れない。全部閉じると、覆いは外れる
- **検証**: 自動 Cover_stays_while_top_session_shows_nothing

### Requirement: 結果の要らない Session と Screen を、短く書ける

結果の要らない Session と Screen を、結果の型を書かずに定義できなければならない（MUST）。中身は、結果の型が「何も無い」の Session と Screen の、短い書き方である。結果の要らない Session は、中身が終わると閉じる。結果の要らない Screen は、終わりを知らせるだけで、待っている側が再開する。

#### Scenario: 結果の要らない Session を呼ぶ

- **WHEN** 結果の要らない Session を、引数を渡して呼ぶ
- **THEN** 引数が届き、中身が終わるまで待ってから、Session が閉じる
- **検証**: 自動 Session_without_result_can_be_called

#### Scenario: 結果の要らない Screen が、終わりを知らせる

- **WHEN** 結果の要らない Screen を単独で呼び、Screen が終わりを知らせる
- **THEN** 待っている側が再開し、Session が閉じる
- **検証**: 自動 Screen_without_result_can_be_completed
