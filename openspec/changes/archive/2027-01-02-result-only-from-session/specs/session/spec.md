## ADDED Requirements

### Requirement: Session に起きたことは、決まった順で、出ている Screen に届く

Session に起きたことは、出ている全部の Screen と、Session 自身に、次の順で届かなければならない（MUST）。1つずつ届け、待てる物は、終わるのを待ってから次へ進む。順の一つ一つは、ほかの Requirement にもある。ここは、全体を1つの並びで見る所。

- 背後に回る: 手前の Screen から順に退場（一時停止）、最後に Session
- 背後でアンロードされる: 手前の Screen から順にインスタンスの破棄の直前、最後に Session のシーンの破棄の直前
- 再生成される: 最初に Session のシーンができた直後、奥の Screen から順にインスタンスができた直後
- 最前面に戻る: 最初に Session、奥の Screen から順に入場（再開）
- 閉じる: 手前の Screen から順に退場。その後、手前の Screen から1つずつ、インスタンスの破棄の直前と、Screen の破棄。最後に Session のシーンの破棄の直前

#### Scenario: シーンと、2つの Screen を持つ Session が、背後に回って戻り、閉じる

- **WHEN** シーンを持ち、2つの Screen を出している Session の上に、背後をアンロードする Session を呼び、それが閉じた後に、元の Session も閉じる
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

結果の要らない Session を、結果の型を書かずに定義できなければならない（MUST）。中身は、結果の型が「何も無い」の Session の、短い書き方である。中身が終わると閉じる。

#### Scenario: 結果の要らない Session を呼ぶ

- **WHEN** 結果の要らない Session を、引数を渡して呼ぶ
- **THEN** 引数が届き、中身が終わるまで待ってから、Session が閉じる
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

## MODIFIED Requirements

### Requirement: Session の中身が失敗したら、閉じて、下を元に戻す

Session の中身が例外で終わったら、その Session を閉じ、アンロードしていた背後のインスタンスを再生成し、呼んだ側を再開させてから、原因を呼んだ側に返さなければならない（MUST）。

#### Scenario: Screen を出した後に、中身が例外を投げる

- **WHEN** 背後をアンロードする Session が、Screen を出した後に例外を投げる
- **THEN** その Session の Screen は破棄され、背後のインスタンスは再生成され、呼んだ側は再開する。例外は、呼んだ側で受け取れる
- **検証**: 自動 Exception_in_run_closes_session_and_restores_below

#### Scenario: 背後をアンロードする Session が、最初の Screen を読み込めない

- **WHEN** 背後をアンロードする Session を呼び、その Session が最初に出す Screen の、プレハブを読み込めない
- **THEN** 原因がそのまま届く。呼んだ Session はスタックに残らず、いったんアンロードした背後のインスタンスは再生成され、呼んだ側は再開する
- **検証**: 自動 Load_failure_of_first_screen_ends_session_and_restores_lower_views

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

#### Scenario: 寿命の通知に登録した処理が例外を投げる

- **WHEN** 2つの Layer に Screen を出した Session が閉じるときに、手前の Screen の寿命の通知に登録した処理が例外を投げる
- **THEN** 例外はログに出る。奥の Screen の破棄まで進み、Session はスタックに残らない
- **検証**: 自動 Exception_in_lifetime_callback_does_not_leave_session_stacked

#### Scenario: 下のビューを作り直せない

- **WHEN** アンロードしていた背後のインスタンスが、再生成するときに読み込めない
- **THEN** 例外はログに出る。上の結果はそのまま返り、背後の Session はスタックに残り、最後まで動ける
- **検証**: 自動 Failed_restore_is_logged_and_session_continues

### Requirement: 画面を覆う演出は、呼ぶときに始まり、Screen を出し終えたときに外れる

画面を隠す演出が設定されていれば、Session を呼ぶときに画面を隠し、その Session が Screen を出し終えたときに画面を見せなければならない（MUST）。複数の Layer にまとめて出したときは、全部の入場が終わってから見せる。閉じるときは、Screen に退場を届けてから画面を隠し、画面を隠している間にインスタンスを破棄する。見せる物を出していない Session が最前面の間は、画面を隠したままにする。アセットのシーンを持つ Session は、Screen を出さなくても見せる物があるので、中身が最初の待ちに入ったときに画面を見せる。中身が最初に Screen を出しているなら、出し終えたときに見せる。出せなかったときは、中身がまだ続いていれば見せる。中身が1度も待たずに終わったら、隠したまま閉じる。画面を見せる演出の途中に次に画面を隠す演出が要るときは、見せ終わるのを待つ。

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
- **THEN** シーンができた後、中身が待ちに入ったときに、画面が見える
- **検証**: 自動 Cover_is_lifted_when_session_with_scene_shows_no_screen

#### Scenario: シーンのアセットを持つ Session が、中身の最初で Screen を出す

- **WHEN** 画面を隠す演出を設定して、シーンのアセットを持つ Session を呼び、その Session が中身の最初で、読み込みに時間のかかる Screen を出す
- **THEN** Screen を出している途中は、画面は隠れたまま。入場が届いた後に、1回だけ画面が見える
- **検証**: 自動 Cover_stays_until_first_show_ends_when_session_with_scene_shows_a_screen

#### Scenario: シーンのアセットを持つ Session が、中身の最初で出す Screen に失敗する

- **WHEN** 画面を隠す演出を設定して、シーンのアセットを持つ Session を呼び、中身の最初で出す Screen のアセットの読み込みが、待った後に失敗する。中身は、失敗を受け止めて続ける
- **THEN** 出している途中は、画面は隠れたまま。失敗した後に、画面が見える
- **検証**: 自動 Cover_is_lifted_when_first_show_of_session_with_scene_fails

#### Scenario: シーンのアセットを持つ Session が、中身の最初で出す Screen に失敗して、そのまま終わる

- **WHEN** 画面を隠す演出を設定して、シーンのアセットを持つ Session を呼び、中身の最初で出す Screen のアセットの読み込みが、待った後に失敗する。中身は、失敗を受け止めずに終わる
- **THEN** 画面を隠す演出も、見せる演出も、1回ずつだけ行われる
- **検証**: 自動 Cover_is_not_lifted_when_first_show_fails_and_session_ends

#### Scenario: シーンのアセットを持つ Session の中身が、1度も待たずに終わる

- **WHEN** 画面を隠す演出を設定して、シーンのアセットを持ち、中身が1度も待たずに終わる Session を呼ぶ
- **THEN** 画面を隠す演出も、見せる演出も、1回ずつだけ行われる
- **検証**: 自動 Cover_is_not_lifted_when_session_with_scene_ends_without_waiting

#### Scenario: 覆いを外している途中に、覆う演出つきで Screen を出す

- **WHEN** 画面を見せるのに時間のかかる演出を設定して、シーンのアセットを持つ Session を呼び、中身が、画面を見せる演出の途中に、同じ演出つきで Screen を出す
- **THEN** 見せ終わるまで、次に画面を隠す演出は始まらない。見せ終わってから画面を隠し、Screen が出る
- **検証**: 自動 Cover_waits_until_uncover_finishes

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

### Requirement: 呼べるのは、Session と Screen の中からだけ

Session を呼ぶ口は、Session と Screen の中からだけ使えなければならない（MUST）。呼ぶ側を引数で渡す形は持たない。外から使える口は、ルートを呼ぶ入口だけ。呼んで待っている間、呼んだ側の Session と Screen の本体は破棄されない。（要件: C1、C9、合意: rebuild-on-inheritance、result-only-from-session）

#### Scenario: 公開の形を調べる

- **WHEN** 公開の型のメソッドを調べる
- **THEN** `CallAsync` は、Session と Screen の基底の型に2つずつ（結果のある Session と、無い Session）あり、どれも protected で、ほかの型には無い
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

### Requirement: Session は、シーンを1つ持つ

Session は、呼ばれてから閉じるまで、自分のシーンを1つ持たなければならない（MUST）。シーンの名前は、引数から決められる（`GetSceneName`）。名前を決めるのは最初の1回だけで、再生成するときも同じ名前を使う。名前を返した Session は、そのシーンのアセットを、追加で読み込む。既定のローダーでは、シーンを用意した直後のフックは、シーンのコンポーネントの `Start` より前に呼ばれる。宣言しない Session には、基盤が空のシーンを作る。閉じるときに、シーンはアンロードされる。上の Session の都合でアンロードされたシーンは、戻るときに、読み込み直す（空のシーンは、再生成する）。この仕様で「背後のインスタンス」と書くときは、背後の Session のシーンにある物と、その中の Screen のプレハブのインスタンスを指す。（要件: C2）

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
- **THEN** キャンセルの例外が届く。読み込まれたシーンは残らず、Session はスタックに入らず、中身は始まらない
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

- **WHEN** 引数から、シーンの名前とプレハブのキーを決める Session と Screen を出し、背後でアンロードされてから戻る
- **THEN** 引数で決めた名前とキーで読み込まれる。戻るときも同じ名前とキーを使い、もう一度は聞かれない
- **検証**: 自動 Scene_name_and_prefab_key_are_decided_once_from_args

#### Scenario: シーンのアセットを持つ Session を、既定のローダーで呼ぶ

- **WHEN** 既定のローダーで、コンポーネントを置いたシーンの Session を呼ぶ
- **THEN** シーンを用意した直後のフックの時点では、コンポーネントの `Start` は走っていない
- **検証**: 自動 Scene_loaded_hook_runs_before_start_of_scene_components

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

## REMOVED Requirements

### Requirement: Screen だけで呼べる

**Reason**: 結果を返すのは、Session だけにする（合意: result-only-from-session）。Screen は、起きたことを Session に知らせるだけになる。

**Migration**: Screen を1つ出して待つ Session を書いて、呼ぶ。

### Requirement: 結果の要らない Session と Screen を、短く書ける

**Reason**: 結果の要らない Screen という物が無くなる。

**Migration**: Session の分は、「結果の要らない Session を、短く書ける」に移す。

### Requirement: ルートの Session は、専用の入口で呼ぶ

**Reason**: Screen を単独で呼べなくなるので、ルートとしても呼べない。

**Migration**: ほかの決まりは、そのまま「一番下の Session は、専用の入口で呼ぶ」に移す。
