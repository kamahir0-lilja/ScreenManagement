## ADDED Requirements

### Requirement: 呼べるのは、Session と Screen の中からだけ

Session を呼ぶ口は、Session と Screen の中からだけ使えなければならない（MUST）。呼ぶ側を引数で渡す形は持たない。外から使える口は、ルートを呼ぶ入口だけ。呼んで待っている間、呼んだ側の Session と Screen の本体は破棄されない。（要件: C1、C9、合意: rebuild-on-inheritance）

#### Scenario: 公開の形を調べる

- **WHEN** 公開の型のメソッドを調べる
- **THEN** `CallAsync` は、Session と Screen の基底の型に3つずつあり、どれも protected で、ほかの型には無い
- **検証**: 自動 Sessions_can_be_called_only_from_inside

#### Scenario: 背後をアンロードする Session を呼んで待つ

- **WHEN** Screen を出している Session の上に、背後をアンロードする Session を呼び、それが閉じる
- **THEN** 背後の Session と Screen の本体は残り、待っていた処理が続きから再開する
- **検証**: 自動 Unload_below_unloads_and_restores_lower_views

### Requirement: 背後の Session には、入力が届かない

Session が積まれた時点（呼ぶ操作の中で、下への一時停止と、覆う演出が済んだ後）から、下の Session のビューへの入力は届かなくならなければならない（MUST）。呼ばれた Session がまだ Screen を出していない場合も同じ。

- 基盤は、先頭でない Session のシーンの中にある、当たり判定の部品（`GraphicRaycaster`、カメラの `PhysicsRaycaster` など）を切る。Screen のプレハブから生成した物も、シーンに元からある物も含む。先頭に戻ったときに、基盤が切った物だけを戻す。
- 画面を遮る板は置かない。先頭の Session の入力（カメラに描く UI、3D の物への入力、Layer どうし）は、遮らない。
- Session のシーンの外にある物と、覆われている間に後から作られた当たり判定の部品は、切らない。

#### Scenario: 上の Session の、奥の Layer を押す

- **WHEN** Session を呼び、奥の Layer に当たり判定のあるビュー、手前の Layer に当たり判定の無いビューを出して、画面の中央を押す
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

#### Scenario: Screen のプレハブの外に、当たり判定と選択できる物があるシーンを、覆って戻す

- **WHEN** シーンに、カメラの当たり判定と、選択中の物を持つ Session の上に、Screen を単独で呼んで、閉じる
- **THEN** 覆われている間は、Screen のプレハブの外にある当たり判定も切られ、選択も外れる。下は動いたまま。戻ったときに、当たり判定は有効に戻る
- **検証**: 自動 Covering_cuts_input_of_everything_in_lower_session_scene

### Requirement: 背後の Session の物には、選択が残らない

覆われた Session のシーンの物が選択されていてはならない（MUST）。キーやパッドの決定は、当たり判定を通らずに、選択中の物へ届くため。

- Session が積まれたときに、覆われた Session のシーンの物が選択されていたら、選択を外す。
- Session が2つ以上積まれている間は、選択を毎フレーム見る。覆われた Session のシーンの物に選択が移ったら、直前に選択されていた、覆われていない物へ戻す。無ければ、外す。uGUI のキーやパッドでの移動は、当たり判定に関係なく、近くの選べる物へ選択を移すため。
- 戻ったときに、覆われる前の選択を戻すことはしない。

#### Scenario: 呼ばれた Session が、Screen を出す前に待つ間に、下を押す

- **WHEN** UI を選択中のビューを出している Session の上に、Session を呼び、その Session が Screen を出す前に待つ
- **THEN** 下のビューは見えているが、入力は当たらず、選択は外れる。上が閉じると、また当たる
- **検証**: 自動 Lower_session_gets_no_input_from_the_moment_upper_is_called

#### Scenario: 上の Session が Screen を出す前に、背後の物が選択される

- **WHEN** 上に Session を呼び、その Session が Screen を出す前に待つ間に、キーやパッドの移動と同じように、背後の Session のボタンが選択される
- **THEN** 選択は、直前に選択されていた、Session の外のボタンへ戻る
- **検証**: 自動 Selection_does_not_stay_on_lower_session_while_upper_is_loading

### Requirement: アンロードの順と、再生成の順が決まっている

下を降ろすときは、上の Session から、その中では手前の Layer の Screen のプレハブの物から順に破棄し、最後にその Session のシーンを降ろさなければならない（MUST）。作り直すときは、下の Session から、その中ではシーンを先に用意し、奥の Layer の Screen から順に生成し直し、全部が揃ってから再開を届けなければならない（MUST）。（要件: C5）

#### Scenario: 2つの Layer に Screen を出した Session の上に、下を降ろす Session を呼ぶ

- **WHEN** 2つの Layer に Screen を出した Session の上に、下を降ろす Session を呼び、それが閉じる
- **THEN** 降ろすのは手前の Layer から、作り直すのは奥の Layer から行われる。再開は、2つとも作り直した後に届く
- **検証**: 自動 Unload_and_restore_follow_layer_order

#### Scenario: シーンのアセットを持つ Session の上に、下を降ろす Session を呼ぶ

- **WHEN** シーンのアセットを持ち、Screen を出している Session の上に、下を降ろす Session を呼び、それが閉じる
- **THEN** 降ろすときは、Screen のプレハブの物が破棄されてから、シーンが降ろされる。作り直すときは、シーンが読み込み直されてから、Screen のプレハブから生成し直される。作り直した物は、作り直したシーンにいる。再開は、Session に届いてから、Screen に届く
- **検証**: 自動 Scene_is_unloaded_after_prefabs_and_restored_before_them

#### Scenario: 2つの Session の上に、背後をアンロードする Session を呼ぶ

- **WHEN** Session を2つ重ねた上に、背後をアンロードする Session を呼び、それが閉じる
- **THEN** アンロードは、上の Session から行われる。閉じると、最前面に戻った Session だけが再生成され、一番下は、自分が最前面に戻るときに再生成される
- **検証**: 自動 Sessions_are_unloaded_from_top_and_restored_when_they_return_to_top

### Requirement: Session は、シーンを1つ持つ

Session は、呼ばれてから閉じるまで、自分のシーンを1つ持たなければならない（MUST）。シーンの名前は、引数から決められる（`GetSceneName`）。名前を決めるのは最初の1回だけで、再生成するときも同じ名前を使う。名前を返した Session は、そのシーンのアセットを、追加で読み込む。既定の読み込み方では、シーンを用意した直後のフックは、シーンのコンポーネントの `Start` より前に呼ばれる。宣言しない Session には、基盤が空のシーンを作る。閉じるときに、シーンは降ろされる。上の Session の都合で降ろされたシーンは、戻るときに、読み込み直す（空のシーンは、作り直す）。この仕様で「ビュー」と書くときは、Session のシーンと、その中の Screen のプレハブから生成した物を指す。（要件: C2）

#### Scenario: シーンを宣言しない Session を呼ぶ

- **WHEN** シーンを宣言しない Session を呼び、閉じる
- **THEN** 動いている間は、空のシーンを持つ。そのシーンは、アクティブなシーンにはならない。閉じると、シーンは降ろされる
- **検証**: 自動 Session_without_scene_declaration_gets_an_empty_scene

#### Scenario: 2つのコンテキストで、同時に Session を持つ

- **WHEN** 別々のコンテキストで、同じ型の Screen を、同時に単独で呼ぶ
- **THEN** どちらも出る。基盤が作るシーンは、コンテキストごとに別で、名前も重ならない
- **検証**: 自動 Two_contexts_can_hold_sessions_at_the_same_time

#### Scenario: シーンを宣言した Session を呼ぶ

- **WHEN** シーンを宣言した Session を呼び、Screen を出して、閉じる
- **THEN** 宣言したシーンが読み込まれ、シーンができた直後の通知の後に、Screen のプレハブから生成される。閉じるときは、Screen の物が破棄されてから、シーンを降ろす直前の通知が届き、シーンが降ろされる。シーンの寿命のトークンは、降ろされるとキャンセルされる
- **検証**: 自動 Session_scene_is_unloaded_when_session_closes

#### Scenario: 同じ名前のシーンが、先に読み込まれている

- **WHEN** 同じ名前のシーンが先に読み込まれている状態で、そのシーンを宣言した Session を呼び、閉じる
- **THEN** Session は、自分が読み込んだシーンを持ち、アクティブなシーンにする。閉じるときは、自分のシーンだけを降ろす
- **検証**: 自動 Scene_session_owns_the_scene_it_loaded_even_if_same_name_is_loaded

#### Scenario: シーンの読み込みの途中で、キャンセルする

- **WHEN** シーンを宣言した Session を呼び、読み込みの途中でキャンセルする
- **THEN** キャンセルの例外が届く。読み込まれたシーンは残らず、Session は積まれず、中身は始まらない
- **検証**: 自動 Canceling_during_scene_load_does_not_leave_the_scene_loaded

#### Scenario: シーンの読み込みに失敗する

- **WHEN** プレハブの物を出している Session の上に、読み込めないシーンを宣言した Session を呼ぶ
- **THEN** 原因がそのまま届く。Session は積まれず、シーンができた後の通知も、降ろす前の通知も届かない。下は動いたままで、再開が届く
- **検証**: 自動 Scene_load_failure_fails_the_call_and_restores_lower

#### Scenario: シーンができた直後の通知で、失敗する

- **WHEN** シーンを宣言した Session を呼び、シーンができた直後の通知の中で、例外が出る
- **THEN** 原因がそのまま届く。Session は積まれない。読み込んだシーンは、降ろす直前の通知を届けてから、降ろされる
- **検証**: 自動 Scene_loaded_hook_failure_fails_the_call_and_unloads_the_scene

#### Scenario: 戻るときにシーンを作り直せなかった Session が、次の Screen を出す

- **WHEN** シーンのアセットを持つ Session の上に、下を降ろす Session を呼び、戻るときのシーンの読み直しが失敗する。その後、読み込めるようになってから、下の Session が Screen を出す
- **THEN** 戻った時点では、シーンは無い。Screen を出すときに、シーンを用意し直し、降ろしてあった Screen の物も作り直す。出した物は、Session のシーンにいる。用意し直したシーンが、アクティブになる
- **検証**: 自動 Scene_is_reopened_on_next_show_after_failed_restore

#### Scenario: シーンを用意し直した後で、上に Session を呼んで、戻る

- **WHEN** 戻るときにシーンを作り直せなかった Session が、Screen を出してシーンを用意し直す。その後、上に Session を呼んで、戻る
- **THEN** 上が出ている間、用意し直した Session の物は止まる。戻っても、シーンをもう一度読み込まず、同じシーンのまま。読み込まれているそのシーンは1つだけ。降ろしてあった Screen には、戻ったときの入場で、作り直されたことが届く
- **検証**: 自動 Reopened_scene_is_not_loaded_again_when_upper_session_returns

#### Scenario: シーンを用意し直すときの入れ替えが、アセットの読み込みで失敗する

- **WHEN** 戻るときにシーンを作り直せなかった Session が、降ろしてあった Screen の載っている Layer に、アセットを読み込めない Screen を出す
- **THEN** 出す操作は失敗する。載っていた Screen は残り、その物は、用意し直したシーンに作り直されている
- **検証**: 自動 Screen_on_layer_is_restored_when_replacement_fails_after_reopen

#### Scenario: 空のシーンを持つ Session の上に、下を降ろす Session を呼ぶ

- **WHEN** シーンを宣言しない Session の上に、下を降ろす Session を呼び、それが閉じる
- **THEN** 基盤が作った空のシーンも、置いてあった物ごと降ろされる。戻ると、空のシーンが作り直され、Screen のプレハブから、そこに生成し直される
- **検証**: 自動 Empty_scene_is_recreated_after_being_unloaded

#### Scenario: 引数でシーンの名前とプレハブのキーを決める

- **WHEN** 引数から、シーンの名前とプレハブのキーを決める Session と Screen を出し、背後でアンロードされてから戻る
- **THEN** 引数で決めた名前とキーで読み込まれる。戻るときも同じ名前とキーを使い、もう一度は聞かれない
- **検証**: 自動 Scene_name_and_prefab_key_are_decided_once_from_args

#### Scenario: シーンのアセットを持つ Session を、既定の読み込み方で呼ぶ

- **WHEN** 既定の読み込み方で、コンポーネントを置いたシーンの Session を呼ぶ
- **THEN** シーンを用意した直後のフックの時点では、コンポーネントの `Start` は走っていない
- **検証**: 自動 Scene_loaded_hook_runs_before_start_of_scene_components

### Requirement: 選ばなければ、背後の Session は非アクティブになる

呼ばれる Session が下の扱いを選ばなければ、下の Session のシーンは止まり（シーンのルートが非アクティブになり）、閉じたときに元に戻らなければならない（MUST）。止めるのは、止める時点でアクティブだったルートだけで、戻すのも、基盤が止めたルートだけである。選べるのは、止める（`BelowMode.Deactivate`）か、降ろす（`BelowMode.Unload`）の2つ。（合意: rebuild-on-inheritance）

#### Scenario: 下の扱いを選ばない

- **WHEN** 下の扱いを選んでいない Session を呼ぶ
- **THEN** 下のビューは止まるが、破棄はされない。閉じると、同じビューが動き出す
- **検証**: 自動 Below_is_deactivated_by_default

#### Scenario: 元から止めてあった物があるビューを、止めて戻す

- **WHEN** 利用者が最初から止めてある物を含むビューが、上に Session を呼ばれて止まり、戻る
- **THEN** 基盤が止めた物だけが動き出す。元から止めてあった物は、止まったまま
- **検証**: 自動 Deactivation_keeps_initially_inactive_objects_inactive

### Requirement: 背後を非アクティブにするのは、上が見せる物を出したとき

下を止める時期は、次のとおりでなければならない（MUST）。

- 止めるのは、呼ばれた Session が見せる物を出し終えたときで、それまでは下を見せたままにする。見せる物は、アセットから読み込んだシーンと、Screen のプレハブから生成した物。基盤が作った空のシーンは、数えない。
- 画面を覆っている間は、見せる物を読み込む前に止める。
- 呼ばれた Session が何も出さなくても、その上に呼ばれた Session が見せる物を出したら、止める。
- 一度止めたら、その Session が閉じるまで、止めたままにする。
- 先に止めたのに、読み込みに失敗して見せる物が出なかったら、元に戻す。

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

#### Scenario: シーンのアセットを持つ Session を呼ぶ

- **WHEN** プレハブの物を出している Session の上に、シーンのアセットを持ち、Screen を出さない Session を呼ぶ
- **THEN** 上のシーンが読み込まれた時点で、下は止まる。上が閉じると、下は動き出す
- **検証**: 自動 Lower_is_stopped_when_upper_scene_is_loaded

#### Scenario: 画面を覆っている間に、シーンのアセットを持つ Session を呼ぶ

- **WHEN** 画面を覆う演出があるときに、シーンのアセットを持つ Session を呼ぶ
- **THEN** 下は、上のシーンを読み込む前に止まる
- **検証**: 自動 Lower_is_stopped_before_upper_scene_loads_when_covered

#### Scenario: 覆っている間に、読み込めないシーンの Session を呼ぶ

- **WHEN** プレハブの物を出している Session の上に、Screen を出さない Session をはさみ、画面を覆ったまま、読み込めないシーンを宣言した Session を呼ぶ
- **THEN** 呼び出しは失敗し、先に止めた一番下は、動き出す
- **検証**: 自動 Failed_scene_load_under_cover_does_not_leave_lower_stopped

#### Scenario: Screen を出さない Session が、下を隠す Screen を順に呼ぶ

- **WHEN** ビューを出している Session の上に、Screen を出さない Session を呼び、その Session が、下を止める Screen と、下を降ろす Screen を、間を空けて順に単独で呼ぶ
- **THEN** 1つ目が閉じてから2つ目が出るまでの間、一番下のビューは止まったままで、作り直されない。全部閉じたときに、1回だけ元に戻る
- **検証**: 自動 Lower_stays_hidden_between_screens_called_by_session_without_views

### Requirement: ルートの Session は、専用の入口で呼ぶ

一番下の Session（ルート）は、専用の入口（`SessionRoot.RunAsync`）で呼ばなければならない（MUST）。入口は、呼ぶたびに、Session を積む場所（コンテキスト）を新しく作る。コンテキストは、外から作れず、入口に渡すこともできない。設定は、呼んだ時点で写し取り、動いている間は外から変えられない。Screen を単独で、ルートとして呼ぶこともできる。（要件: C1）

#### Scenario: ルートを呼び、閉じた後に、もう一度呼ぶ

- **WHEN** 設定を渡して Session をルートとして呼び、その中で Screen を出して、結果を返す。途中で、渡した設定を書き換える。閉じた後に、別の Session を、同じ設定でルートとして呼ぶ
- **THEN** 引数と結果が届く。書き換えた設定は、動いているコンテキストには届かない。ルートが閉じると、何も積まれていない。2回目は、新しいコンテキストで動く
- **検証**: 自動 Root_session_runs_with_its_own_context

#### Scenario: Screen を単独で、ルートとして呼ぶ

- **WHEN** Screen をルートとして呼び、Screen が結果を出す
- **THEN** Screen が出て、結果が届く
- **検証**: 自動 Root_screen_runs_alone

#### Scenario: コンテキストの公開の形

- **WHEN** コンテキストの型を調べる
- **THEN** 公開のコンストラクタも、作る公開のメソッドも無い。公開の、書き込めるプロパティも無い
- **検証**: 自動 Context_cannot_be_created_or_changed_from_outside

## MODIFIED Requirements

### Requirement: Screen からも Session を呼べる

Layer に出ている Screen は、自分の中から Session を呼び、結果を待てなければならない（MUST）。（要件: C1、合意: session-screen-layer）

#### Scenario: Screen が Session を呼ぶ

- **WHEN** Layer に出ている Screen が、下を降ろす Session を呼び、その Session が結果を返す
- **THEN** 結果は呼んだ Screen の側で受け取れる。待っている間に降ろされていたビューは、戻ったときに作り直されている
- **検証**: 自動 Screen_can_call_session_and_continue_after_it

### Requirement: 基盤が作った空のシーンは、アクティブにしない

アクティブなシーンは、積まれている Session を上から見て、最初に見つかった、アセットから読み込んだシーンでなければならない（MUST）。基盤が作った空のシーンは、アクティブにしない。アクティブにすると、照明の設定が、そのシーンの物（既定値）に変わる。アセットのシーンを持つ Session が無くなったら、基盤がアクティブなシーンを変える前にアクティブだったシーンに戻す。

#### Scenario: シーンのアセットを持つ Session の上に、シーンを宣言しない Screen を呼ぶ

- **WHEN** シーンのアセットを持つ Session の上に、Screen を、単独で呼ぶ
- **THEN** 呼んだ Screen の物は、その Screen の Session の空のシーンにいる。アクティブなシーンは、下の Session のシーンのまま
- **検証**: 自動 Created_scene_is_not_made_active

#### Scenario: シーンのアセットを持つ Session が、全部閉じる

- **WHEN** 一覧の先頭ではないシーンをアクティブにした状態で、シーンのアセットを持つ Session を呼び、閉じる
- **THEN** 開いている間は、Session のシーンがアクティブ。閉じると、呼ぶ前にアクティブだったシーンに戻る
- **検証**: 自動 Active_scene_returns_to_original_when_scene_sessions_close

## REMOVED Requirements

### Requirement: 下の Session には、入力が届かない

**Reason**: 「背後の Session には、入力が届かない」に書き直した。

**Migration**: 無し。

### Requirement: 覆われた Session の物には、選択が残らない

**Reason**: 「背後の Session の物には、選択が残らない」に書き直した。

**Migration**: 無し。

### Requirement: 降ろす順と、作り直す順が決まっている

**Reason**: 「アンロードの順と、再生成の順が決まっている」に書き直した。

**Migration**: 無し。

### Requirement: Session は、実行時にシーンを1つ持つ

**Reason**: 「Session は、シーンを1つ持つ」に書き直した。

**Migration**: 無し。

### Requirement: 選ばなければ、下は止まる

**Reason**: 「選ばなければ、背後の Session は非アクティブになる」に書き直した。

**Migration**: 無し。

### Requirement: 下を止めるのは、上が見せる物を出したとき

**Reason**: 「背後を非アクティブにするのは、上が見せる物を出したとき」に書き直した。

**Migration**: 無し。

### Requirement: 一番下の Session は、専用の入口で呼ぶ

**Reason**: 「ルートの Session は、専用の入口で呼ぶ」に書き直した。

**Migration**: 無し。
