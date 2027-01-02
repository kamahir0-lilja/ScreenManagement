# session Specification

## Purpose

呼んで結果を待つ単位である Session の動作を定める。呼ぶ、待つ、背後の Session の扱い、背後にいる間の決まり、キャンセル、失敗したときの扱い、画面を隠す演出を含む。

## Requirements

### Requirement: Session を呼んで結果を待てる

呼ぶ側は、引数を渡して Session を呼び、その場で結果を待てなければならない（MUST）。Session は使い捨てで、同じ実体を2回呼ぶことはできない。（要件: C1、合意: session-screen-layer）

#### Scenario: Session を呼ぶ

- **WHEN** 引数を渡して Session を呼ぶ
- **THEN** 引数は、Session の初期化に届く。`Complete` に渡した値が、呼ぶ側に届く。閉じた Session は、スタックに残らない
- **検証**: 自動 Call_returns_result_of_session

#### Scenario: 同じ Session をもう一度呼ぶ

- **WHEN** 一度呼んだ Session を、もう一度呼ぶ
- **THEN** 例外になる
- **検証**: 自動 Session_cannot_be_called_twice

### Requirement: Screen からも Session を呼べる

Layer に出ている Screen は、自分の中から Session を呼び、結果を待てなければならない（MUST）。（要件: C1、合意: session-screen-layer）

#### Scenario: Screen が Session を呼ぶ

- **WHEN** Layer に出ている Screen が、背後をアンロードする Session を呼び、その Session が結果を返す
- **THEN** 結果は呼んだ Screen の側で受け取れる。待っている間にアンロードされていたインスタンスは、戻ったときに再生成されている
- **検証**: 自動 Screen_can_call_session_and_continue_after_it

### Requirement: 覆われる Session の全 Screen に、一時停止と再開が届く

Session を呼ぶと、それまで最前面だった Session は背後に回る。背後に回るとき、その Session の Layer に出ている全部の Screen に、手前の Layer から順に一時停止が届かなければならない（MUST）。上の Session が閉じて最前面に戻るとき、全部の Screen に、奥の Layer から順に再開が届かなければならない（MUST）。（合意: session-screen-layer）

#### Scenario: 3つの Layer に Screen を出した Session の上に、Session を呼ぶ

- **WHEN** 3つの Layer に Screen を出した Session の上に Session を呼び、それが閉じる
- **THEN** 呼んだときは手前の Layer から3つ全部に一時停止が届き、閉じたときは奥の Layer から3つ全部に再開が届く
- **検証**: 自動 Covered_session_pauses_and_resumes_all_screens

### Requirement: 呼ばれる Session は、下のビューを降ろせる

呼ばれる Session は、背後の Session をアンロードする（シーンとインスタンスを破棄する）ことを選べなければならない（MUST）。アンロードしたインスタンスは、その Session が閉じたときに再生成される。アンロードされている間も、背後の Session と Screen の本体は残り、待っていた処理は続きから再開する。（要件: C2、C3、合意: session-screen-layer）

#### Scenario: 下を降ろす Session を呼んで、結果を待つ

- **WHEN** Screen を出した Session が、背後をアンロードする Session を呼んで結果を待つ
- **THEN** 待っている間、背後のインスタンスは破棄され、受け取っていたインスタンスの参照は外れる。上が閉じると、インスタンスは再生成され、再生成したことが再開のときに分かる。待っていた処理は、待つ前の変数を持ったまま、結果を受け取って続く
- **検証**: 自動 Unload_below_unloads_and_restores_lower_views

### Requirement: 覆われている Session は操作できない

上に Session が呼ばれている間、背後の Session への操作（Screen を出す、Screen を閉じる、Session を呼ぶ）は、例外にならなければならない（MUST）。次の段を読むだけなら、何も変わらないので、できる。背後の Session の結果が先に決まった場合は、上の Session が閉じるまで、閉じるのを待たなければならない（MUST）。

#### Scenario: 覆われている Session を操作する

- **WHEN** 上に Session が呼ばれている間に、背後の Session で、次の段を読む、Screen を出す、Screen を閉じる、Session を呼ぶ
- **THEN** 次の段は読める。ほかは、どれも例外になり、背後の Session に出ている Screen は変わらない
- **検証**: 自動 Covered_session_rejects_operations

#### Scenario: 覆われている Session の結果が、先に決まる

- **WHEN** 上に Session を呼んだまま、背後の Session が `Complete` を呼ぶ
- **THEN** 上の Session が開いている間は、背後の Session は閉じない。上が閉じた後に、背後だった Session が閉じて結果が届く
- **検証**: 自動 Covered_session_finishes_after_upper_closes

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

### Requirement: Session が失敗したら、閉じて、下を元に戻す

Session の始まり（`StartAsync`）が例外で終わるか、Session が失敗を伝えたら（`Fail`）、その Session を閉じ、アンロードしていた背後のインスタンスを再生成し、呼んだ側を再開させてから、原因を呼んだ側に返さなければならない（MUST）。

#### Scenario: Screen を出した後に、StartAsync が例外を投げる

- **WHEN** 背後をアンロードする Session が、Screen を出した後に例外を投げる
- **THEN** その Session の Screen は破棄され、背後のインスタンスは再生成され、呼んだ側は再開する。例外は、呼んだ側で受け取れる
- **検証**: 自動 Exception_in_start_closes_session_and_restores_below

#### Scenario: 背後をアンロードする Session が、最初の Screen を読み込めない

- **WHEN** 背後をアンロードする Session を呼び、その Session が最初に出す Screen の、プレハブを読み込めない
- **THEN** 原因がそのまま届く。呼んだ Session はスタックに残らず、いったんアンロードした背後のインスタンスは再生成され、呼んだ側は再開する
- **検証**: 自動 Load_failure_of_first_screen_ends_session_and_restores_lower_views

#### Scenario: Screen を出した後に、失敗を伝える

- **WHEN** Screen を出している Session が、`Fail` に例外を渡し、続けて `Complete` を呼ぶ
- **THEN** Screen に退場が届き、破棄される。渡した例外が、そのまま呼んだ側に届く
- **検証**: 自動 Fail_closes_session_and_reaches_the_caller

### Requirement: 閉じる途中の例外は、記録して続ける

閉じる途中のフック（退場、破棄）や、背後のインスタンスの再生成が例外を投げても、ログに記録して、閉じる処理を最後まで続けなければならない（MUST）。確定した結果は、そのまま呼んだ側に返る。

#### Scenario: 退場のフックが例外を投げる

- **WHEN** 結果を返した Session の、Screen の退場のフックが例外を投げる
- **THEN** 例外はログに出る。破棄、背後のインスタンスの再生成、呼んだ側の再開まで進み、結果はそのまま返る
- **検証**: 自動 Exception_in_exit_on_close_is_logged_and_close_continues

#### Scenario: 破棄のフックが例外を投げる

- **WHEN** 結果を返した Session の、Screen の破棄のフックが例外を投げる
- **THEN** 例外はログに出る。Session は閉じ、結果はそのまま返る
- **検証**: 自動 Exception_in_dispose_is_logged_and_does_not_stop_closing

#### Scenario: Session 自身の破棄のフックが例外を投げる

- **WHEN** 結果を返した Session の、Session 自身の破棄のフックが例外を投げる
- **THEN** 例外はログに出る。Session は閉じ、結果はそのまま返る
- **検証**: 自動 Exception_in_session_dispose_is_logged_and_result_is_returned

#### Scenario: 寿命の通知に登録した処理が例外を投げる

- **WHEN** 2つの Layer に Screen を出した Session が閉じるときに、手前の Screen の寿命の通知に登録した処理が例外を投げる
- **THEN** 例外はログに出る。奥の Screen の破棄まで進み、Session はスタックに残らない
- **検証**: 自動 Exception_in_lifetime_callback_does_not_leave_session_stacked

#### Scenario: 下のビューを作り直せない

- **WHEN** アンロードしていた背後のインスタンスが、再生成するときに読み込めない
- **THEN** 例外はログに出る。上の結果はそのまま返り、背後の Session はスタックに残り、最後まで動ける
- **検証**: 自動 Failed_restore_is_logged_and_session_continues

### Requirement: 画面を隠す演出は、呼ぶときに始まり、最初の画面が出たときに外れる

画面を隠す演出が設定されていれば、Session を呼ぶときに画面を隠し、その Session が Screen を出し終えたときに画面を見せなければならない（MUST）。複数の Layer にまとめて出したときは、全部の入場が終わってから見せる。閉じるときは、Screen に退場を届けてから画面を隠し、画面を隠している間にインスタンスを破棄する。見せる物を出していない Session が最前面の間は、画面を隠したままにする。アセットのシーンを持つ Session は、Screen を出さなくても見せる物があるので、始まり（`StartAsync`）が終わったときにも画面を見せる。始まりが続いていて、まだ何も出していない間は、隠したままにする。別の Session を呼んで戻ったときも、最初の Screen を出すのに失敗したときも、同じ。見せる前に閉じることが決まったら、隠したまま閉じる。画面を見せる演出の途中に次に画面を隠す演出が要るときは、見せ終わるのを待つ。

#### Scenario: 3つの Layer に、まとめて Screen を出す

- **WHEN** 画面を隠す演出を設定して Session を呼び、3つの Layer にまとめて Screen を出し、その後に閉じる
- **THEN** 画面を隠してから読み込み、3つのインスタンスが揃ってから入場が届き、最後に画面が見える。閉じるときは、退場が届いてから画面を隠し、画面を隠している間に破棄し、最後に画面が見える
- **検証**: 自動 Cover_is_lifted_after_show_batch

#### Scenario: Screen を出さない Session が、Session を順に呼ぶ

- **WHEN** Screen を出さない Session が、Screen を1つ出す Session を2つ、順に呼ぶ
- **THEN** 1つ目が閉じてから2つ目が出るまで、画面は隠れたまま。全部閉じると、画面が見える
- **検証**: 自動 Cover_stays_while_top_session_shows_nothing

#### Scenario: シーンのアセットを持つ Session が、Screen を出さない

- **WHEN** 画面を隠す演出を設定して、シーンのアセットを持ち、Screen を出さない Session を呼ぶ
- **THEN** 始まりが終わったときに、画面が見える
- **検証**: 自動 Cover_is_lifted_when_session_with_scene_shows_no_screen

#### Scenario: シーンのアセットを持つ Session が、始まりの最初で Screen を出す

- **WHEN** 画面を隠す演出を設定して、シーンのアセットを持つ Session を呼び、その Session が始まりの最初で、読み込みに時間のかかる Screen を出す
- **THEN** Screen を出している途中は、画面は隠れたまま。入場が届いた後に、1回だけ画面が見える
- **検証**: 自動 Cover_stays_until_first_show_ends_when_session_with_scene_shows_a_screen

#### Scenario: シーンのアセットを持つ Session が、始まりの最初で出す Screen に失敗する

- **WHEN** 画面を隠す演出を設定して、シーンのアセットを持つ Session を呼び、始まりの最初で出す Screen のアセットの読み込みが、待った後に失敗する。始まりは、失敗を受け止めて、しばらく続いてから終わる
- **THEN** 出している途中も、失敗した後も、始まりが続いている間は、画面は隠れたまま。始まりが終わると、画面が見える
- **検証**: 自動 Cover_is_lifted_when_first_show_of_session_with_scene_fails

#### Scenario: シーンのアセットを持つ Session が、始まりの最初で出す Screen に失敗して、そのまま終わる

- **WHEN** 画面を隠す演出を設定して、シーンのアセットを持つ Session を呼び、始まりの最初で出す Screen のアセットの読み込みが、待った後に失敗する。始まりは、失敗を受け止めずに終わる
- **THEN** 画面を隠す演出も、見せる演出も、1回ずつだけ行われる
- **検証**: 自動 Cover_is_not_lifted_when_first_show_fails_and_session_ends

#### Scenario: シーンのアセットを持つ Session が、1度も待たずに結果を返す

- **WHEN** 画面を隠す演出を設定して、シーンのアセットを持ち、始まりが1度も待たずに `Complete` を呼ぶ Session を呼ぶ
- **THEN** 画面を隠す演出も、見せる演出も、1回ずつだけ行われる
- **検証**: 自動 Cover_is_not_lifted_when_session_with_scene_ends_without_waiting

#### Scenario: 覆いを外している途中に、覆う演出つきで Screen を出す

- **WHEN** 画面を見せるのに時間のかかる演出を設定して、シーンのアセットを持つ Session を呼び、画面を見せる演出の途中に、同じ演出つきで Screen を出す
- **THEN** 見せ終わるまで、次に画面を隠す演出は始まらない。見せ終わってから画面を隠し、Screen が出る
- **検証**: 自動 Cover_waits_until_uncover_finishes

#### Scenario: 最初の画面を出す前に、別の Session を呼んで戻る

- **WHEN** 画面を隠す演出を設定して、シーンのアセットを持つ Session を呼び、その Session が始まりの中で、何も出さずに別の Session を呼ぶ。それが閉じて戻った後、しばらくしてから Screen を出す
- **THEN** 戻ってから Screen を出すまでは、画面は隠れたまま。Screen を出すと見える。一度見えた後に、別の Session を呼んで戻ったときは、戻ると見える
- **検証**: 自動 Cover_stays_when_session_calls_another_before_its_first_show

#### Scenario: Screen を出している途中に、始まりが終わり、その後に出すのに失敗する

- **WHEN** 画面を隠す演出を設定して、シーンのアセットを持つ Session を呼び、始まりが、Screen を出すのを待たずに終わる。その後、Screen のアセットの読み込みが失敗する
- **THEN** 出している途中は、画面は隠れたまま。失敗したときに、シーンが見える
- **検証**: 自動 Cover_is_lifted_when_show_left_running_by_start_fails

#### Scenario: 最初の Screen を出している途中に、結果を返す

- **WHEN** 画面を隠す演出を設定して Session を呼び、最初の Screen の入場の途中に、結果を返す
- **THEN** 出し終えても画面は隠れたままで、Session が閉じた後に、1回だけ見える
- **検証**: 自動 Cover_is_not_lifted_when_session_completes_while_showing

### Requirement: 基盤が作った空のシーンは、アクティブにしない

アクティブなシーンは、スタックにある Session を上から見て、最初に見つかった、アセットから読み込んだシーンでなければならない（MUST）。基盤が作った空のシーンは、アクティブにしない。アクティブにすると、照明の設定が、そのシーンの設定（既定値）に変わる。アセットのシーンを持つ Session が無くなったら、基盤がアクティブなシーンを変える前にアクティブだったシーンに戻す。

#### Scenario: シーンのアセットを持つ Session の上に、シーンを宣言しない Session を呼ぶ

- **WHEN** シーンのアセットを持つ Session の上に、シーンを宣言せず、Screen を1つ出す Session を呼ぶ
- **THEN** Screen のインスタンスは、呼んだ Session の空のシーンにいる。アクティブなシーンは、背後の Session のシーンのまま
- **検証**: 自動 Created_scene_is_not_made_active

#### Scenario: シーンのアセットを持つ Session が、全部閉じる

- **WHEN** 一覧の先頭ではないシーンをアクティブにした状態で、シーンのアセットを持つ Session を呼び、閉じる
- **THEN** 開いている間は、Session のシーンがアクティブ。閉じると、呼ぶ前にアクティブだったシーンに戻る
- **検証**: 自動 Active_scene_returns_to_original_when_scene_sessions_close

### Requirement: Session 自身にも、入場と退場が届く

Session 自身にも、Screen と同じ形の、入場と退場のフックが届かなければならない（MUST）。入場は、呼ばれてシーンができたときと、上の Session が閉じて最前面に戻るときに、中の Screen の入場より前に届く。戻るときは、背後にいる間にシーンが再生成されたかどうかを伝える。退場は、上に Session が呼ばれて背後に回るときと、閉じるときに、中の Screen の退場の後に届く。背後に回ったまま閉じるときは、退場は重ねて届かない。

#### Scenario: Screen を出している Session の上に、Session を呼んで、閉じる

- **WHEN** Screen を出している Session の上に、Session を呼び、それが閉じる
- **THEN** Session の退場は、Screen の退場の後に、1回届く。Session の入場は、Screen の入場の前に、1回届く
- **検証**: 自動 Session_is_notified_when_covered_and_uncovered

#### Scenario: 背後に回ったまま、閉じる

- **WHEN** 上に Session を呼んでいる Session の、トークンをキャンセルする
- **THEN** 退場は、背後に回ったときの1回だけ。閉じるときは、シーンをアンロードする直前の通知と、破棄が届く
- **検証**: 自動 Session_closed_while_covered_gets_no_exit_but_is_disposed

### Requirement: Session のシーンの Canvas は、その Session のどの Screen よりも奥に描かれる

Session のシーンに元からある Canvas は、その Session が出したどの Screen よりも奥に描かれなければならない（MUST）。共通の背景は、シーンに置くだけで、Screen の奥に出せる。（要件: C6）

#### Scenario: Canvas のあるシーンを持つ Session が、Screen を出す

- **WHEN** Canvas を置いたシーンを宣言した Session が、シーンの次の段に、Canvas を持つプレハブの Screen を出す
- **THEN** シーンの Canvas は、Screen の Canvas より奥に描かれる
- **検証**: 自動 Scene_canvases_are_drawn_behind_all_screens

#### Scenario: シーンに、置ける数を超える Canvas がある

- **WHEN** `sortingOrder` を付け直す Canvas を101個置いたシーンを宣言した Session を呼ぶ
- **THEN** 例外になり、Session はスタックに入らず、読み込んだシーンはアンロードされる
- **検証**: 自動 Too_many_canvases_in_scene_fails_the_call

### Requirement: キャンセルすると、上の Session から順に閉じる

Session を呼ぶときに渡したトークンをキャンセルすると、その Session の上に呼ばれている Session が上から順に閉じ、最後にその Session が閉じなければならない（MUST）。待っていた側には、キャンセルが届く。これから閉じる Session は、上が閉じても再開させず、アンロードしてあった物は再生成せず、非アクティブにしてあった物もアクティブに戻さない。これは、キャンセルの通知が届く順によらない。別のスレッドでキャンセルされても、閉じる手続きはメインスレッドで行う。

#### Scenario: 上に Session を呼んでいる Session をキャンセルする

- **WHEN** Screen を出して上に Session を呼んでいる Session の、トークンをキャンセルする
- **THEN** 上の Session が先に閉じ、次に背後の Session が閉じる。待っていた側には、キャンセルが届く
- **検証**: 自動 Canceling_lower_session_closes_upper_sessions_first

#### Scenario: 下の Session が待ちに入った後で上を呼び、下をキャンセルする

- **WHEN** Screen を出して待っている Session の上に、後から、背後をアンロードする Session を呼び、背後の Session のトークンをキャンセルする
- **THEN** 上が先に閉じ、次に背後の Session が閉じる。背後の Screen に再開は届かず、背後のインスタンスは再生成されない
- **検証**: 自動 Cancel_does_not_resume_lower_session_when_upper_was_called_later

#### Scenario: 上と下に、同じトークンを渡してキャンセルする

- **WHEN** 背後の Session と、その上に呼んだ背後をアンロードする Session に、同じトークンを渡して、キャンセルする
- **THEN** 上が先に閉じ、次に背後の Session が閉じる。背後の Screen に再開は届かず、背後のインスタンスは再生成されない
- **検証**: 自動 Cancel_with_shared_token_does_not_resume_lower_session

#### Scenario: 3つ重ねた Session の、一番下をキャンセルする

- **WHEN** Session を3つ重ね、上の2つにはトークンを渡さず、一番下のトークンをキャンセルする
- **THEN** 上から順に閉じる。真ん中と一番下の Screen に再開は届かず、インスタンスは再生成されない
- **検証**: 自動 Cancel_does_not_resume_middle_session_of_three

#### Scenario: 別のスレッドでキャンセルする

- **WHEN** メインスレッドではないスレッドで、Session のトークンをキャンセルする
- **THEN** Session は閉じ、Screen の破棄はメインスレッドで行われる
- **検証**: 自動 Cancel_from_another_thread_closes_on_main_thread

#### Scenario: トークンを見ていない Session をキャンセルする

- **WHEN** 渡されたトークンを見ずに待ち続けている Session の、トークンをキャンセルする
- **THEN** Session は閉じ、Screen は破棄され、待っていた側にキャンセルが届く
- **検証**: 自動 Cancel_closes_session_even_if_its_code_ignores_the_token

#### Scenario: 下のビューが降ろされたまま、まとめて閉じる

- **WHEN** 上に背後をアンロードする Session を呼んでいる Session の、トークンをキャンセルする
- **THEN** 背後のインスタンスは、再生成されずに閉じる。アンロードする直前の通知は重ねて届かず、読み込んだ直後の通知と同じ回数になる
- **検証**: 自動 Screen_closed_while_unloaded_gets_view_unload_only_once

#### Scenario: 下が降ろされたまま閉じるときの、プレハブのアセットの解放

- **WHEN** 上に背後をアンロードする Session を呼んでいる Session の、トークンをキャンセルする
- **THEN** 背後の Screen のプレハブのアセットの解放は、アンロードしたときの1回だけ頼まれる。閉じるときに、重ねて頼まれない
- **検証**: 自動 Prefab_asset_is_released_once_when_closed_while_unloaded

#### Scenario: 下のビューが止められたまま、まとめて閉じる

- **WHEN** 上に、背後を非アクティブにする Session を呼んでいる Session の、トークンをキャンセルする
- **THEN** 背後のインスタンスは、非アクティブなまま破棄される。閉じる前に、もう一度アクティブに戻らない
- **検証**: 自動 Canceled_lower_session_is_not_shown_again_before_closing

#### Scenario: キャンセル済みのトークンで呼ぶ

- **WHEN** すでにキャンセルされているトークンを渡して呼ぶ
- **THEN** 何も始めずに、キャンセルが届く
- **検証**: 自動 Canceled_token_before_call_throws_without_opening

#### Scenario: 上の Session のシーンの読み込み中に、下の Session をキャンセルする

- **WHEN** Screen を出している Session の上に、シーンのアセットを持つ Session を呼び、そのシーンの読み込みが終わらないうちに、背後の Session のトークンをキャンセルする
- **THEN** 上の呼び出しは、キャンセルで終わる。背後の Session には、戻った通知も、Screen への再開も届かず、そのまま閉じる
- **検証**: 自動 Lower_canceled_during_upper_scene_load_is_not_resumed

### Requirement: 呼べるのは、Session と Screen の中からだけ

Session を呼ぶ口は、Session と Screen の中からだけ使えなければならない（MUST）。呼ぶ側を引数で渡す形は持たない。外から使える口は、ルートを呼ぶ入口だけ。呼んで待っている間、呼んだ側の Session と Screen の本体は破棄されない。（要件: C1、C9、合意: rebuild-on-inheritance、result-only-from-session）

#### Scenario: 公開の形を調べる

- **WHEN** 公開の型のメソッドを調べる
- **THEN** `CallAsync` は、Session と Screen の基底の型に1つずつあり、どちらも protected で、ほかの型には無い
- **検証**: 自動 Sessions_can_be_called_only_from_inside

#### Scenario: 背後をアンロードする Session を呼んで待つ

- **WHEN** Screen を出している Session の上に、背後をアンロードする Session を呼び、それが閉じる
- **THEN** 背後の Session と Screen の本体は残り、待っていた処理が続きから再開する
- **検証**: 自動 Unload_below_unloads_and_restores_lower_views

### Requirement: 背後の Session には、入力が届かない

Session がスタックに入った時点（呼ぶ操作の中で、背後への一時停止と、画面を隠す演出が済んだ後）から、背後の Session のインスタンスへの入力は届かなくならなければならない（MUST）。呼ばれた Session がまだ Screen を出していない場合も同じ。

- 基盤は、背後の Session のシーンの中にある、レイキャスター（`GraphicRaycaster`、カメラの `PhysicsRaycaster` など）を切る。Screen のプレハブのインスタンスも、シーンに元からある物も含む。最前面に戻ったときに、基盤が切った物だけを戻す。
- 画面を遮る板は置かない。最前面の Session の入力（カメラに描く UI、3D の物への入力、Layer どうし）は、遮らない。
- Session のシーンの外にある物と、背後にいる間に後から作られたレイキャスターは、切らない。

#### Scenario: 上の Session の、奥の Layer を押す

- **WHEN** Session を呼び、奥の Layer にレイキャスターのあるインスタンス、手前の Layer にレイキャスターの無いインスタンスを出して、画面の中央を押す
- **THEN** 入力は、手前の Layer を抜けて、奥の Layer に届く。背後の Session のインスタンスには、当たらない
- **検証**: 自動 Input_reaches_all_layers_of_top_session_but_not_lower_session

#### Scenario: 上の Session のビューが、カメラに描く UI

- **WHEN** 画面に直接描く UI のインスタンスを出している Session の上に、カメラに描く UI のインスタンスを出す Session を呼んで、画面の中央を押す
- **THEN** 入力は、上の Session のインスタンスに届く
- **検証**: 自動 Input_reaches_camera_space_view_of_upper_session

#### Scenario: 当たり判定の部品が複数あるビューを、覆って戻す

- **WHEN** UI のレイキャスター、3D 用のレイキャスター、利用者が切ってあるレイキャスターを持つインスタンスの Session の上に、Session を呼んで、閉じる
- **THEN** 背後にいる間は、有効だった2つが切られる。戻ったときに、その2つだけが有効に戻る。利用者が切ってあった物は、切れたまま
- **検証**: 自動 Covering_disables_enabled_raycasters_and_restores_only_those

#### Scenario: Screen のプレハブの外に、当たり判定と選択できる物があるシーンを、覆って戻す

- **WHEN** シーンに、カメラのレイキャスターと、選択中の物を持つ Session の上に、Screen を1つ出す Session を呼んで、閉じる
- **THEN** 背後にいる間は、Screen のプレハブの外にあるレイキャスターも切られ、選択も外れる。背後はアクティブなまま。戻ったときに、レイキャスターは有効に戻る
- **検証**: 自動 Covering_cuts_input_of_everything_in_lower_session_scene

### Requirement: 背後の Session の物には、選択が残らない

背後の Session のシーンの物が選択されていてはならない（MUST）。キーやパッドの決定は、レイキャスターを通らずに、選択中の物へ届くため。

- Session がスタックに入ったときに、背後の Session のシーンの物が選択されていたら、選択を外す。
- Session がスタックに2つ以上ある間は、選択を毎フレーム見る。背後の Session のシーンの物に選択が移ったら、直前に選択されていた、最前面の Session か、Session の外の物へ戻す。無ければ、外す。uGUI のキーやパッドでの移動は、レイキャスターに関係なく、近くの選べる物へ選択を移すため。
- 戻ったときに、背後に回る前の選択を戻すことはしない。

#### Scenario: 呼ばれた Session が、Screen を出す前に待つ間に、下を押す

- **WHEN** UI を選択中のインスタンスを出している Session の上に、Session を呼び、その Session が Screen を出す前に待つ
- **THEN** 背後のインスタンスは見えているが、入力は当たらず、選択は外れる。上が閉じると、また当たる
- **検証**: 自動 Lower_session_gets_no_input_from_the_moment_upper_is_called

#### Scenario: 上の Session が Screen を出す前に、背後の物が選択される

- **WHEN** 上に Session を呼び、その Session が Screen を出す前に待つ間に、キーやパッドの移動と同じように、背後の Session のボタンが選択される
- **THEN** 選択は、直前に選択されていた、Session の外のボタンへ戻る
- **検証**: 自動 Selection_does_not_stay_on_lower_session_while_upper_is_loading

### Requirement: アンロードの順と、再生成の順が決まっている

背後をアンロードするときは、上の Session から、その中では手前の Layer の Screen のインスタンスから順に破棄し、最後にその Session のシーンをアンロードしなければならない（MUST）。再生成するときは、スタックの下の Session から、その中ではシーンを先に用意し、奥の Layer の Screen から順に生成し直し、全部が揃ってから再開を届けなければならない（MUST）。（要件: C5）

#### Scenario: 2つの Layer に Screen を出した Session の上に、下を降ろす Session を呼ぶ

- **WHEN** 2つの Layer に Screen を出した Session の上に、背後をアンロードする Session を呼び、それが閉じる
- **THEN** アンロードするのは手前の Layer から、再生成するのは奥の Layer から行われる。再開は、2つとも再生成した後に届く
- **検証**: 自動 Unload_and_restore_follow_layer_order

#### Scenario: シーンのアセットを持つ Session の上に、下を降ろす Session を呼ぶ

- **WHEN** シーンのアセットを持ち、Screen を出している Session の上に、背後をアンロードする Session を呼び、それが閉じる
- **THEN** アンロードするときは、Screen のインスタンスが破棄されてから、シーンがアンロードされる。再生成するときは、シーンが読み込み直されてから、Screen のプレハブから生成し直される。再生成したインスタンスは、再生成したシーンにいる。再開は、Session に届いてから、Screen に届く
- **検証**: 自動 Scene_is_unloaded_after_prefabs_and_restored_before_them

#### Scenario: 2つの Session の上に、背後をアンロードする Session を呼ぶ

- **WHEN** Session を2つ重ねた上に、背後をアンロードする Session を呼び、それが閉じる
- **THEN** アンロードは、上の Session から行われる。閉じると、最前面に戻った Session だけが再生成され、一番下は、自分が最前面に戻るときに再生成される
- **検証**: 自動 Sessions_are_unloaded_from_top_and_restored_when_they_return_to_top

### Requirement: Session は、シーンを1つ持つ

Session は、呼ばれてから閉じるまで、自分のシーンを1つ持たなければならない（MUST）。シーンの名前は、引数と、初期化（`InitializeAsync`）で用意した状態から決められる（`GetSceneName`）。名前を決めるのは、初期化の後の1回だけで、再生成するときも同じ名前を使う。名前を返した Session は、そのシーンのアセットを、追加で読み込む。既定のローダーでは、シーンを用意した直後のフックは、シーンのコンポーネントの `Start` より前に呼ばれる。宣言しない Session には、基盤が空のシーンを作る。閉じるときに、シーンはアンロードされる。上の Session の都合でアンロードされたシーンは、戻るときに、読み込み直す（空のシーンは、再生成する）。この仕様で「背後のインスタンス」と書くときは、背後の Session のシーンにある物と、その中の Screen のプレハブのインスタンスを指す。（要件: C2）

#### Scenario: シーンを宣言しない Session を呼ぶ

- **WHEN** シーンを宣言しない Session を呼び、閉じる
- **THEN** 動いている間は、空のシーンを持つ。そのシーンは、アクティブなシーンにはならない。閉じると、シーンはアンロードされる
- **検証**: 自動 Session_without_scene_declaration_gets_an_empty_scene

#### Scenario: 2つのコンテキストで、同時に Session を持つ

- **WHEN** 別々のコンテキストで、同じ型の Screen を1つ出す Session を、同時に呼ぶ
- **THEN** どちらも出る。基盤が作るシーンは、コンテキストごとに別で、名前も重ならない
- **検証**: 自動 Two_contexts_can_hold_sessions_at_the_same_time

#### Scenario: シーンを宣言した Session を呼ぶ

- **WHEN** シーンを宣言した Session を呼び、Screen を出して、閉じる
- **THEN** 宣言したシーンが読み込まれ、シーンができた直後の通知の後に、Screen のプレハブから生成される。閉じるときは、Screen のインスタンスが破棄されてから、シーンをアンロードする直前の通知が届き、シーンがアンロードされる。シーンの寿命のトークンは、アンロードされるとキャンセルされる
- **検証**: 自動 Session_scene_is_unloaded_when_session_closes

#### Scenario: 同じ名前のシーンが、先に読み込まれている

- **WHEN** 同じ名前のシーンが先に読み込まれている状態で、そのシーンを宣言した Session を呼び、閉じる
- **THEN** Session は、自分が読み込んだシーンを持ち、アクティブなシーンにする。閉じるときは、自分のシーンだけをアンロードする
- **検証**: 自動 Scene_session_owns_the_scene_it_loaded_even_if_same_name_is_loaded

#### Scenario: シーンの読み込みの途中で、キャンセルする

- **WHEN** シーンを宣言した Session を呼び、読み込みの途中でキャンセルする
- **THEN** キャンセルの例外が届く。読み込まれたシーンは残らず、Session はスタックに入らず、`StartAsync` は呼ばれない
- **検証**: 自動 Canceling_during_scene_load_does_not_leave_the_scene_loaded

#### Scenario: シーンの読み込みに失敗する

- **WHEN** インスタンスを出している Session の上に、読み込めないシーンを宣言した Session を呼ぶ
- **THEN** 原因がそのまま届く。Session はスタックに入らず、シーンができた後の通知も、アンロードする直前の通知も届かない。背後はアクティブなままで、再開が届く
- **検証**: 自動 Scene_load_failure_fails_the_call_and_restores_lower

#### Scenario: シーンができた直後の通知で、失敗する

- **WHEN** シーンを宣言した Session を呼び、シーンができた直後の通知の中で、例外が出る
- **THEN** 原因がそのまま届く。Session はスタックに入らない。読み込んだシーンは、アンロードする直前の通知を届けてから、アンロードされる
- **検証**: 自動 Scene_loaded_hook_failure_fails_the_call_and_unloads_the_scene

#### Scenario: 戻るときにシーンを作り直せなかった Session が、次の Screen を出す

- **WHEN** シーンのアセットを持つ Session の上に、背後をアンロードする Session を呼び、戻るときのシーンの読み直しが失敗する。その後、読み込めるようになってから、背後の Session が Screen を出す
- **THEN** 戻った時点では、シーンは無い。Screen を出すときに、シーンを再生成し、アンロードしてあった Screen のインスタンスも再生成する。出した Screen のインスタンスは、Session のシーンにいる。再生成したシーンが、アクティブになる
- **検証**: 自動 Scene_is_reopened_on_next_show_after_failed_restore

#### Scenario: シーンを用意し直した後で、上に Session を呼んで、戻る

- **WHEN** 戻るときにシーンを再生成できなかった Session が、Screen を出してシーンを再生成する。その後、上に Session を呼んで、戻る
- **THEN** 上が出ている間、再生成したシーンは非アクティブになる。戻っても、シーンをもう一度読み込まず、同じシーンのまま。読み込まれているそのシーンは1つだけ。アンロードしてあった Screen には、戻ったときの入場で、再生成されたことが届く
- **検証**: 自動 Reopened_scene_is_not_loaded_again_when_upper_session_returns

#### Scenario: シーンを用意し直すときの入れ替えが、アセットの読み込みで失敗する

- **WHEN** 戻るときにシーンを再生成できなかった Session が、アンロードしてあった Screen の載っている Layer に、アセットを読み込めない Screen を出す
- **THEN** 出す操作は失敗する。載っていた Screen は残り、そのインスタンスは、再生成したシーンに再生成されている
- **検証**: 自動 Screen_on_layer_is_restored_when_replacement_fails_after_reopen

#### Scenario: 空のシーンを持つ Session の上に、下を降ろす Session を呼ぶ

- **WHEN** シーンを宣言しない Session の上に、背後をアンロードする Session を呼び、それが閉じる
- **THEN** 基盤が作った空のシーンも、置いてあった物ごとアンロードされる。戻ると、空のシーンが再生成され、Screen のプレハブから、そこに生成し直される
- **検証**: 自動 Empty_scene_is_recreated_after_being_unloaded

#### Scenario: 引数でシーンの名前とプレハブのキーを決める

- **WHEN** 引数を初期化で状態にして、それからシーンの名前を決める Session と、引数からプレハブのキーを決める Screen を出し、背後でアンロードされてから戻る
- **THEN** 決めた名前とキーで読み込まれる。戻るときも同じ名前とキーを使い、もう一度は聞かれない
- **検証**: 自動 Scene_name_and_prefab_key_are_decided_once_from_args

#### Scenario: シーンのアセットを持つ Session を、既定のローダーで呼ぶ

- **WHEN** 既定のローダーで、コンポーネントを置いたシーンの Session を呼ぶ
- **THEN** シーンを用意した直後のフックの時点では、コンポーネントの `Start` は走っていない
- **検証**: 自動 Scene_loaded_hook_runs_before_start_of_scene_components

### Requirement: 選ばなければ、背後の Session は非アクティブになる

呼ばれる Session が背後の扱いを選ばなければ、背後の Session のシーンのルートは、非アクティブになり、閉じたときにアクティブに戻らなければならない（MUST）。非アクティブにするのは、その時点でアクティブだったルートだけで、戻すのも、基盤が非アクティブにしたルートだけである。選べるのは、非アクティブにする（`BelowMode.Deactivate`）か、アンロードする（`BelowMode.Unload`）の2つ。（合意: rebuild-on-inheritance）

#### Scenario: 下の扱いを選ばない

- **WHEN** 背後の扱いを選んでいない Session を呼ぶ
- **THEN** 背後のインスタンスは非アクティブになるが、破棄はされない。閉じると、同じインスタンスがアクティブに戻る
- **検証**: 自動 Below_is_deactivated_by_default

#### Scenario: 元から止めてあった物があるビューを、止めて戻す

- **WHEN** 利用者が最初から非アクティブにしてある物を含むインスタンスが、上に Session を呼ばれて非アクティブになり、戻る
- **THEN** 基盤が非アクティブにした物だけがアクティブに戻る。元から非アクティブだった物は、そのまま
- **検証**: 自動 Deactivation_keeps_initially_inactive_objects_inactive

### Requirement: 背後を非アクティブにするのは、上が見せる物を出したとき

背後を非アクティブにする時期は、次のとおりでなければならない（MUST）。

- 非アクティブにするのは、呼ばれた Session が見せる物を出し終えたときで、それまでは背後を見せたままにする。見せる物は、アセットから読み込んだシーンと、Screen のプレハブのインスタンス。基盤が作った空のシーンは、数えない。
- 画面を隠している間は、見せる物を読み込む前に非アクティブにする。
- 呼ばれた Session が何も出さなくても、その上に呼ばれた Session が見せる物を出したら、非アクティブにする。
- 一度非アクティブにしたら、その Session が閉じるまで、そのままにする。
- 先に非アクティブにしたのに、読み込みに失敗して見せる物が出なかったら、元に戻す。

#### Scenario: 呼ばれた Session が、Screen を出す前に待つ

- **WHEN** 背後の扱いを選んでいない Session を呼び、その Session が Screen を出す前に待つ
- **THEN** 一時停止は、呼んだ時点で背後に届く。背後のインスタンスは、上が Screen を出し終えるまで見えたままで、出し終えたときに非アクティブになる
- **検証**: 自動 Lower_view_stays_until_upper_session_shows_a_screen

#### Scenario: 画面を覆っている間に、最初の Screen を出す

- **WHEN** 画面を隠す演出があるときに、背後の扱いを選んでいない Session が、最初の Screen を出す
- **THEN** 背後のインスタンスは、上のプレハブを読み込む前に非アクティブになる
- **検証**: 自動 Lower_is_stopped_before_upper_view_loads_when_covered

#### Scenario: 覆っている間に、最初の Screen を出すのに失敗する

- **WHEN** 背後の扱いを選んでいない Session が、画面を隠す演出を渡して最初の Screen を出し、プレハブの読み込みに失敗して、何も出さずに待つ
- **THEN** 背後のインスタンスは、非アクティブなままにならず、アクティブに戻る
- **検証**: 自動 Failed_first_show_under_cover_does_not_leave_lower_stopped

#### Scenario: 覆っている間に、ビューを持たない Screen を最初に出す

- **WHEN** 画面を隠す演出があるときに、背後の扱いを選んでいない Session が、プレハブを持たない Screen を最初に出して、待つ
- **THEN** 背後のインスタンスは、入場のフックの間も、出し終えた後も、非アクティブにならない
- **検証**: 自動 Lower_stays_active_when_first_screen_under_cover_has_no_view

#### Scenario: シーンのアセットを持つ Session を呼ぶ

- **WHEN** インスタンスを出している Session の上に、シーンのアセットを持ち、Screen を出さない Session を呼ぶ
- **THEN** 上のシーンが読み込まれた時点で、背後は非アクティブになる。上が閉じると、背後はアクティブに戻る
- **検証**: 自動 Lower_is_stopped_when_upper_scene_is_loaded

#### Scenario: 画面を覆っている間に、シーンのアセットを持つ Session を呼ぶ

- **WHEN** 画面を隠す演出があるときに、シーンのアセットを持つ Session を呼ぶ
- **THEN** 背後は、上のシーンを読み込む前に非アクティブになる
- **検証**: 自動 Lower_is_stopped_before_upper_scene_loads_when_covered

#### Scenario: 覆っている間に、読み込めないシーンの Session を呼ぶ

- **WHEN** インスタンスを出している Session の上に、Screen を出さない Session をはさみ、画面を隠したまま、読み込めないシーンを宣言した Session を呼ぶ
- **THEN** 呼び出しは失敗し、先に非アクティブにした一番下は、アクティブに戻る
- **検証**: 自動 Failed_scene_load_under_cover_does_not_leave_lower_stopped

#### Scenario: Screen を出さない Session が、下を隠す Session を順に呼ぶ

- **WHEN** インスタンスを出している Session の上に、Screen を出さない Session を呼び、その Session が、背後を非アクティブにする Session と、背後をアンロードする Session を、間を空けて順に呼ぶ
- **THEN** 1つ目が閉じてから2つ目が出るまでの間、一番下のインスタンスは非アクティブなままで、再生成されない。全部閉じたときに、1回だけ元に戻る
- **検証**: 自動 Lower_stays_hidden_between_screens_called_by_session_without_views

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

### Requirement: Session に起きたことは、決まった順で、出ている Screen に届く

Session に起きたことは、Session 自身と、出ている全部の Screen に、次の順で、1つずつ届かなければならない（MUST）。ほかの Requirement にもある順を、1つの並びで見る所。

- 始まる: 初期化、シーンができた直後、入場、`StartAsync`
- Screen をまとめて出す: 奥から1つずつ、初期化と、インスタンスができた直後。そろってから、奥から順に入場
- 背後に回る: 手前の Screen から順に退場、最後に Session
- 背後でアンロードされる: 手前から順にインスタンスの破棄の直前、最後にシーンの破棄の直前
- 再生成される: 最初にシーンができた直後、奥から順にインスタンスができた直後
- 最前面に戻る: 最初に Session、奥の Screen から順に入場
- 閉じる: 手前の Screen から順に退場、次に Session。その後、手前の Screen から1つずつ、インスタンスの破棄の直前と、破棄。最後にシーンの破棄の直前と、Session の破棄

#### Scenario: シーンと、2つの Screen を持つ Session が、背後に回って戻り、閉じる

- **WHEN** シーンを持つ Session を呼び、2つの Screen を出す。その上に、背後をアンロードする Session を呼び、それが閉じた後に、元の Session も閉じる
- **THEN** 上の順のとおりに、全部のフックが1回ずつ届く
- **検証**: 自動 Session_events_reach_its_screens_in_documented_order

### Requirement: 前の操作が終わるのを待ってから、次の操作を始められる

Session を書く人は、操作の途中か（`IsOperating`）と、最前面か（`IsTop`）を見て待ち、次の操作を始められなければならない（MUST）。基盤は、ぶつかった操作を断るだけで、自動では待たせない。

#### Scenario: 同じ操作の終わりを、いくつもの流れが待つ

- **WHEN** Screen の入場の途中に、3つの流れが、操作が終わるのを待ってから、それぞれ次の段に Screen を出そうとする
- **THEN** 1つずつ順に始まり、どれも断られず、3つとも出る
- **検証**: 自動 Shows_waiting_for_the_previous_operation_run_one_by_one

#### Scenario: 背後に回っている間に待つ

- **WHEN** 上に Session が呼ばれている間に、操作の途中かだけを見て待つ流れと、最前面かも見て待つ流れが、Screen を出そうとする
- **THEN** 操作の途中かだけを見た方は、例外になる。最前面かも見た方は、上の Session が閉じるまで待ってから、Screen を出す
- **検証**: 自動 Show_waiting_until_ready_waits_for_upper_session_to_close

#### Scenario: 確認の答えが、別の操作の途中に来る

- **WHEN** 確認のポップアップを出している間に、手前に別の Screen を出し、その途中に、確認の答えが来る。答えを待っていた流れは、操作が終わるのを待ってから、確認を閉じる
- **THEN** 別の操作は最後まで進み、その後に確認が閉じて、答えの続きが走る。待たずに閉じようとすると、例外になる
- **検証**: 自動 Popup_answered_during_another_operation_closes_after_it

#### Scenario: 待っている間に、Session が閉じる

- **WHEN** Session の寿命のトークンを渡して待っている間に、その Session が閉じる
- **THEN** 待っている流れは、キャンセルになる。Screen は出ない
- **検証**: 自動 Show_waiting_until_ready_is_canceled_when_session_closes

### Requirement: 結果の要らない Session を、短く書ける

結果の要らない Session を、結果の型を書かずに定義できなければならない（MUST）。結果の型が「何も無い」の Session を継承した物で、`Complete` に何も渡さずに閉じられる。呼ぶ口も、結果のある Session と同じ。

#### Scenario: 結果の要らない Session を呼ぶ

- **WHEN** 結果の要らない Session を、引数を渡して呼ぶ
- **THEN** 引数が届く。`Complete` を呼ぶまで開いていて、呼ぶと閉じる
- **検証**: 自動 Session_without_result_can_be_called

### Requirement: 一番下の Session は、専用の入口で呼ぶ

一番下の Session（ルート）は、専用の入口（`SessionRoot.RunAsync`）で呼ばなければならない（MUST）。入口は、呼ぶたびに、Session を積む場所（コンテキスト）を新しく作る。コンテキストは、外から作れず、入口に渡すこともできない。設定は、呼んだ時点で写し取り、動いている間は外から変えられない。（要件: C1）

#### Scenario: ルートを呼び、閉じた後に、もう一度呼ぶ

- **WHEN** 設定を渡して Session をルートとして呼び、その中で Screen を出して、結果を返す。途中で、渡した設定を書き換える。閉じた後に、別の Session を、同じ設定でルートとして呼ぶ
- **THEN** 引数と結果が届く。書き換えた設定は、動いているコンテキストには届かない。ルートが閉じると、スタックは空になる。2回目は、新しいコンテキストで動く
- **検証**: 自動 Root_session_runs_with_its_own_context

#### Scenario: コンテキストの公開の形

- **WHEN** コンテキストの型を調べる
- **THEN** 公開のコンストラクタも、作る公開のメソッドも無い。公開の、書き込めるプロパティも無い
- **検証**: 自動 Context_cannot_be_created_or_changed_from_outside

### Requirement: Session は、`StartAsync` で始まり、`Complete` で閉じる

Session の始まりは、`StartAsync` でなければならない（MUST）。入場の後に1回だけ呼ばれ、その中から Screen を出したり、Session を呼んだりできる。終わっても、Session は閉じない。

Session を閉じるのは、`Complete`（結果を返す）、`Fail`（例外を返す）、`StartAsync` が投げた例外、渡されたトークンのキャンセルの4つで、最初に起きた1つだけが有効でなければならない（MUST）。操作の途中や、背後に回っている間に起きたら、操作が終わり、最前面に戻ってから閉じる。`StartAsync` が終わる前に起きたら、`StartAsync` に渡したトークンをキャンセルし、終わるのを待たずに閉じる。（合意: session-hooks-and-complete）

#### Scenario: 画面を出して、`StartAsync` が終わった後に、結果を返す

- **WHEN** `StartAsync` で Screen を出して、そのまま終わる。その後に、`Complete` を2回、`Fail` を1回呼ぶ
- **THEN** `StartAsync` が終わっても、Session は開いたまま。1回目の `Complete` で、その場で閉じ始め、その結果が届く。後の2回は、何も起こさない
- **検証**: 自動 Session_stays_open_after_start_until_complete

#### Scenario: 始まる前に、結果を返す

- **WHEN** 画面を隠す演出を設定して、シーンのアセットを持つ Session を呼び、初期化、シーンができた直後、入場のどれかのフックの中で、`Complete` を呼ぶ
- **THEN** 残りの用意は行わず、`StartAsync` も呼ばない。初期化の中なら、シーンも読み込まない。結果が届き、破棄が1回届く。退場は、入場が届いたときにだけ届く。閉じ終わるまで、画面は隠れたまま
- **検証**: 自動 Completing_before_start_closes_without_showing

#### Scenario: 操作の途中に、結果を返す

- **WHEN** 2つ目の Screen を出している途中（入場の途中）に、`Complete` を呼ぶ
- **THEN** 出し終えるまでは閉じない。その後に閉じて、結果が届く
- **検証**: 自動 Completing_during_operation_closes_after_it

#### Scenario: 操作の途中に結果を返し、その操作を待っていた続きが走る

- **WHEN** `StartAsync` が Screen を出している途中に、`Complete` を呼ぶ。別の流れも、その操作が終わるのを待っている。別の Session では、`StartAsync` が Session を2つ順に呼び、1つ目が出ている間に `Complete` を呼ぶ
- **THEN** 出している途中の操作と、上に呼んだ Session は、最後まで続く。待っていた続きが走るときには、Session のトークンは、もうキャンセルされている。次の操作は始まらず、例外はログに出ない
- **検証**: 自動 Lifetime_is_canceled_before_code_waiting_for_the_operation_continues

#### Scenario: 結果を返した後に、`StartAsync` が例外を投げる

- **WHEN** `StartAsync` が、`Complete` を呼んだ後に例外を投げる。別の Session では、`Complete` を呼んだ後に、渡されたトークンのキャンセルで終わる
- **THEN** どちらも結果が届く。例外は、届け先が無いのでログに出る。キャンセルは、ログに出ない
- **検証**: 自動 Exception_in_start_after_complete_is_logged

#### Scenario: 1つ目の Session が閉じる途中に、呼んだ側がキャンセルされる

- **WHEN** `StartAsync` が、渡されたトークンを渡して Session を2つ順に呼ぶ。1つ目が結果を返して閉じる途中に、呼んだ側のトークンをキャンセルする
- **THEN** 2つ目の呼び出しは、キャンセルで終わり、始まらない。例外はログに出ない
- **検証**: 自動 Call_from_closing_session_with_its_token_is_canceled

#### Scenario: 結果とキャンセルが、重なる

- **WHEN** `Complete` を呼んだ直後に、トークンをキャンセルする。2つ目の Session では、トークンをキャンセルした直後に、`Complete` を呼ぶ。3つ目では、キャンセルを受けて走った後始末が、`Complete` を呼ぶ
- **THEN** 先に起きた方になる。1つ目は結果が届き、2つ目と3つ目はキャンセルが届く
- **検証**: 自動 First_of_complete_and_cancel_decides_the_end

### Requirement: Session の用意に失敗したら、始めずに片付ける

Session の用意（初期化、シーンの読み込み、シーンができた直後のフック、入場）が失敗したら、`StartAsync` を呼ばずに、原因をそのまま呼んだ側に返さなければならない（MUST）。用意した物は片付け、Session の破棄を1回だけ届け、背後の Session を最前面に戻す。初期化の途中でキャンセルされたら、渡したトークンを利用者のコードが見ていなくても、待つのをやめる。初期化や失敗が別のスレッドで終わっても、続きはメインスレッドで行う。

#### Scenario: 用意のフックが、例外を投げる

- **WHEN** Screen を出している Session の上に Session を呼び、初期化、シーンができた直後、入場のどれかのフックが、例外を投げる
- **THEN** 原因が、そのまま届く。`StartAsync` も退場も届かず、破棄が1回届く。その後に、背後の Session の Screen に入場が届く
- **検証**: 自動 Failed_preparation_fails_the_call_and_disposes_session

#### Scenario: 初期化が、別のスレッドで終わる

- **WHEN** 初期化が、別のスレッドへ移ったまま終わる
- **THEN** シーンの読み込みから後は、メインスレッドで行われる
- **検証**: 自動 Initialize_ending_on_another_thread_continues_on_main_thread

#### Scenario: 初期化が、別のスレッドで失敗する

- **WHEN** 背後をアンロードする Session の初期化が、別のスレッドで例外を投げる
- **THEN** 原因が、そのまま届く。片付けと、背後のインスタンスの再生成は、メインスレッドで行われる
- **検証**: 自動 Failure_on_another_thread_is_cleaned_up_on_main_thread

#### Scenario: 初期化が終わらない Session を、キャンセルする

- **WHEN** 初期化が、渡されたトークンを見ずに待ち続けている間に、呼ぶときに渡したトークンを、別のスレッドでキャンセルする
- **THEN** 待っていた側にキャンセルが届き、Session の破棄が1回届く。呼んだ側へ戻る
- **検証**: 自動 Session_can_be_canceled_from_another_thread_while_initializing
