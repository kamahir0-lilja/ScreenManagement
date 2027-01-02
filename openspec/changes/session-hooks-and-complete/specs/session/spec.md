## ADDED Requirements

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

## MODIFIED Requirements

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

### Requirement: 結果の要らない Session を、短く書ける

結果の要らない Session を、結果の型を書かずに定義できなければならない（MUST）。結果の型が「何も無い」の Session を継承した物で、`Complete` に何も渡さずに閉じられる。呼ぶ口も、結果のある Session と同じ。

#### Scenario: 結果の要らない Session を呼ぶ

- **WHEN** 結果の要らない Session を、引数を渡して呼ぶ
- **THEN** 引数が届く。`Complete` を呼ぶまで開いていて、呼ぶと閉じる
- **検証**: 自動 Session_without_result_can_be_called

## RENAMED Requirements

- FROM: `### Requirement: Session の中身が失敗したら、閉じて、下を元に戻す`
- TO: `### Requirement: Session が失敗したら、閉じて、下を元に戻す`

- FROM: `### Requirement: 画面を覆う演出は、呼ぶときに始まり、Screen を出し終えたときに外れる`
- TO: `### Requirement: 画面を隠す演出は、呼ぶときに始まり、最初の画面が出たときに外れる`

- FROM: `### Requirement: Session 自身に、覆われたことと、戻ったことが届く`
- TO: `### Requirement: Session 自身にも、入場と退場が届く`
