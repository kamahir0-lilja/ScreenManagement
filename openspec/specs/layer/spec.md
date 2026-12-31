# layer Specification

## Purpose

Session の中の Layer と Screen の動作を定める。Layer を足す、Screen を出す・入れ替える・閉じる、ライフサイクルの順、ビューの受け取り方、寿命の伝え方を含む。

## Requirements

### Requirement: Session は Layer を足し、Screen を割り当てる

Session は、Layer を自由に足し、Layer に Screen を割り当てられなければならない（MUST）。1つの Layer に載る Screen は1つ。Layer を足した順が、奥から手前の描画の順になる。上に呼んだ Session は、下の Session の全部の Layer より手前になる。（要件: C6、合意: session-screen-layer）

#### Scenario: 2つの Layer に Screen を出し、その上に Session を呼ぶ

- **WHEN** 2つの Layer に、手前の Layer から先に Screen を出し、その上に Session を呼ぶ
- **THEN** 出した順に関係なく、後から足した Layer が手前に描かれる。1つのビューの中の順は保たれる。上に呼んだ Session は、下の全部の Layer より手前に描かれる
- **検証**: 自動 Layers_are_drawn_in_added_order

### Requirement: 複数の Layer の Screen は、一緒に出ていられる

1つの Layer の Screen を入れ替えても、ほかの Layer の Screen には何も届かず、出たままでなければならない（MUST）。複数の画面で共通の背景やヘッダーは、別の Layer に出しておくことで扱える。（要件: C6）

#### Scenario: 背景、中身、ヘッダーを出して、中身だけ入れ替える

- **WHEN** 3つの Layer に背景、中身、ヘッダーを出し、中身の Layer に別の Screen を出す
- **THEN** 中身だけが入れ替わる。背景とヘッダーのビューは作り直されず、一時停止も退場も届かない
- **検証**: 自動 Replacing_content_keeps_other_layers

### Requirement: 複数の Layer に、まとめて出せる

複数の Layer に、1回の操作でまとめて Screen を出せなければならない（MUST）。渡した順に関係なく、奥の Layer から順に読み込み、全部のビューが揃ってから、奥の Layer から順に入場を届ける。（要件: C5）

#### Scenario: 手前の Layer を先に渡して、まとめて出す

- **WHEN** 2つの Layer に、手前の Layer を先に渡して、まとめて Screen を出す
- **THEN** 奥の Layer の Screen から読み込まれ、2つとも読み込んだ後に、奥の Layer から入場が届く
- **検証**: 自動 Batch_is_loaded_from_back_layer_regardless_of_argument_order

### Requirement: 同じ Layer に出すと、入れ替わる

Screen が載っている Layer に別の Screen を出すと、載っていた Screen が閉じてから、新しい Screen が出なければならない（MUST）。入れ替えは、既定では画面を覆わない。入れ替えごとに、画面を覆う演出を渡せる。渡したときは、載っていた Screen に退場を届けてから覆い、覆っている間に入れ替えて、出し終えたら覆いを外す。出すのに失敗したときも、その操作で覆った分は外す。

#### Scenario: Screen が載っている Layer に、別の Screen を出す

- **WHEN** Screen が載っている Layer に、別の Screen を出す
- **THEN** 載っていた Screen に退場が届き、ビューが破棄され、Screen が破棄される。その後に、新しい Screen が初期化され、ビューが読み込まれ、入場が届く
- **検証**: 自動 Show_replaces_current_screen

#### Scenario: 画面を覆う演出を渡して、入れ替える

- **WHEN** Screen が載っている Layer に、画面を覆う演出を渡して、別の Screen を出す
- **THEN** 載っていた Screen に退場が届いてから覆い、覆っている間にビューが入れ替わり、新しい Screen の入場の後に覆いが外れる
- **検証**: 自動 Show_with_transition_covers_the_replacement

#### Scenario: 画面を覆う演出を渡した入れ替えが、失敗する

- **WHEN** 画面を覆う演出を渡して、ビューを読み込めない Screen を出す
- **THEN** 例外が届いた時点で、覆いは外れている
- **検証**: 自動 Failed_show_with_transition_lifts_the_cover

### Requirement: Screen の寿命は、Session を書く人が決める

入れ替えや閉じるときに、Screen を破棄するか、閉じるだけで残すかを選べなければならない（MUST）。残した Screen は、もう一度出せる。初期化は最初の1回だけ行われる。残したままの Screen は、Session が閉じるときに破棄される。（合意: session-screen-layer）

#### Scenario: 破棄せずに入れ替えて、もう一度出す

- **WHEN** 載っていた Screen を破棄せずに入れ替え、後でその Screen をもう一度出し、最後に閉じるだけで残したまま Session が終わる
- **THEN** 残した Screen は破棄されず、ビューだけが降ろされる。もう一度出すと、初期化はされず、ビューが読み込み直されて入場が届く。Session が閉じると、残してあった Screen も破棄される
- **検証**: 自動 Closed_screen_can_be_kept_and_shown_again

### Requirement: Screen のライフサイクルは、決まった順で届く

Screen には、初期化、ビューを読み込む直前、ビューを読み込んだ直後、入場、退場、ビューを降ろす直前、破棄が、この順で届かなければならない（MUST）。ビューを持たない Screen には、ビューについての通知は届かない。

#### Scenario: Screen を出して、閉じる

- **WHEN** ビューを持つ Screen を出し、結果を返して閉じる
- **THEN** 初期化、読み込む直前、読み込んだ直後、入場、退場、降ろす直前、破棄が、この順で1回ずつ届く
- **検証**: 自動 Screen_lifecycle_runs_in_order

#### Scenario: ビューを持たない Screen を出す

- **WHEN** ビューを持たない Screen を出し、結果を返して閉じる
- **THEN** 初期化、入場、退場、破棄だけが届く
- **検証**: 自動 Screen_without_view_can_be_shown

### Requirement: Screen の結果は、出した側が受け取る

Screen は結果を返せ、Screen を出した側は、その結果を待てなければならない（MUST）。Screen が失敗として終わったら、待っていた側に例外が届く。結果や失敗が、操作の途中（フックの中など）で出たときは、待っていた側の続きは、その操作が終わってから走る。待ち始めたのが、前の操作のフックの中でも、Screen を出す前でも同じ。別のスレッドで待つのをやめさせても、続きはメインスレッドで走る。（要件: C1）

フックの中で待ち始めて、同じ操作の中で結果が出たときは、操作の終わりを待たずに続きを走らせる。待つと、操作はフックの終わりを待ち、フックは操作の終わりを待って、止まるため。操作の外で待ち始めた物を、結果が出るフックの中で待つ使い方は、守れない（止まる）。

#### Scenario: Session が、Layer に出した Screen の結果を待つ

- **WHEN** Session が Layer に Screen を出して結果を待ち、Screen が結果を返す
- **THEN** 結果が Session に届く。Screen は閉じて破棄され、Layer は空く
- **検証**: 自動 Layer_call_returns_screen_result_and_disposes_screen

#### Scenario: Screen が、フックの中で結果を返す

- **WHEN** 結果を待たれている Screen が、上の Session が閉じて戻ったときの入場のフックの中で、結果を返す
- **THEN** 待っていた側の続きは、その操作が終わってから走る。続きの中で、すぐ次の Screen を出せる
- **検証**: 自動 Result_set_inside_hook_resumes_waiter_after_operation

#### Scenario: Screen が、フックの中で失敗として終わる

- **WHEN** 結果を待たれている Screen が、上の Session が閉じて戻ったときの入場のフックの中で、失敗として終わる
- **THEN** 待っていた側は例外を受け取り、その中で、すぐ次の Screen を出せる
- **検証**: 自動 Waiter_can_show_next_screen_after_screen_fails_inside_hook

#### Scenario: フックの中で、ほかの Screen の結果を待つ

- **WHEN** Screen の入場のフックの中で、すでに結果を返している別の Screen の結果を待つ
- **THEN** 止まらずに、結果を受け取れる
- **検証**: 自動 Waiting_for_result_inside_hook_does_not_hang

#### Scenario: フックの中から見張り始めた処理が、後の操作の途中で結果を受け取る

- **WHEN** 入場のフックの中から、待たずに、別の Screen の結果を見張り始める。その Screen が、後の別の操作の途中（上の Session が閉じて戻ったときの入場のフックの中）で、結果を返す
- **THEN** 見張っていた側の続きは、その操作が終わってから走る。続きの中で、すぐ次の Screen を出せる
- **検証**: 自動 Wait_started_in_hook_resumes_after_later_operation

#### Scenario: 出す前から結果を待っていた Screen が、入れ替えで破棄される

- **WHEN** Screen を出す前から結果を待ち始め、その Screen を出した後、同じ Layer に別の Screen を出す
- **THEN** 待っていた側にキャンセルが届く。その続きは、入れ替えの操作が終わってから走り、すぐ次の Screen を出せる
- **検証**: 自動 Wait_started_before_show_resumes_after_operation_when_disposed

#### Scenario: 出す前から結果を待っていた Screen が、一度も載らずに破棄される

- **WHEN** Screen を出す前から結果を待ち始め、その Screen を出す操作が、アセットの先読みで失敗する
- **THEN** 待っていた側にキャンセルが届く。その続きは、出す操作が終わってから走り、すぐ次の Screen を出せる
- **検証**: 自動 Wait_started_before_show_resumes_after_operation_when_show_fails

#### Scenario: 別のスレッドで、結果を待つのをやめさせる

- **WHEN** 結果を待つときに渡したトークンを、メインスレッドではないスレッドでキャンセルする
- **THEN** 待っていた側の続きは、メインスレッドで走る
- **検証**: 自動 Waiter_resumes_on_main_thread_when_canceled_from_another_thread

#### Scenario: Screen が失敗として終わる

- **WHEN** 結果を待たれている Screen が、失敗として終わる
- **THEN** 待っていた側に、その例外が届く。Screen は破棄される
- **検証**: 自動 Screen_failure_reaches_the_waiter

### Requirement: Screen は、ビューの部品を型で受け取る

Screen の本体はビューを持たないクラスで、ビューが読み込まれるたびに、ビューの中の部品を型で指定して受け取れなければならない（MUST）。基盤は、受け取る部品の型も、ロジックの置き場も定めない。ビューが降ろされると、受け取った参照は外れる。（要件: C3、C4）

#### Scenario: 種類の違う部品を受け取る

- **WHEN** Unity の部品と自作の部品を受け取る Screen を出し、閉じる
- **THEN** 出ている間は両方の部品を受け取っていて、閉じると参照は外れる
- **検証**: 自動 Screen_receives_view_components_of_any_type

### Requirement: ビューの読み込みを囲める

Screen は、ビューを読み込む直前に呼ばれ、読み込みが終わったときに片付けられる処理を、差し込めなければならない（MUST）。ビューが作り直されるたびに呼ばれる。DI ライブラリのスコープを、Session の中で親子にするために使える。（要件: C5）

#### Scenario: 読み込みを囲む処理を差し込む

- **WHEN** 読み込みを囲む処理を持つ Screen を出す
- **THEN** 処理は読み込む前に呼ばれ、返した物は読み込んだ後に片付けられる。その後に、読み込んだ直後の通知が届く
- **検証**: 自動 View_loading_hook_wraps_the_load

#### Scenario: DI ライブラリのスコープを、奥の Layer と手前の Layer で親子にする

- **WHEN** ビューに DI のスコープを置いた Screen を、奥の Layer と手前の Layer に出す。手前の Screen は、読み込みを囲む処理で、奥のスコープを親に指定する。その後、上に下を降ろす Session を呼んで戻る
- **THEN** 手前のスコープは奥のスコープの子になり、奥に登録した物を解決できる。戻った後は、作り直した手前が、作り直した奥から解決できる
- **検証**: 自動 Scope_in_front_layer_becomes_child_of_scope_in_back_layer

### Requirement: 寿命を、キャンセルで受け取れる

Screen は、自分が破棄されたことと、今のビューの個体が降ろされたことを、それぞれキャンセルとして受け取れなければならない（MUST）。ビューが作り直されると、新しい個体の分が渡される。

#### Scenario: ビューが降ろされ、作り直され、最後に破棄される

- **WHEN** Screen が上に下を降ろす Session を呼んで戻り、その後に Session が閉じる
- **THEN** ビューが降ろされた時点で、そのビューの分だけがキャンセルされる。作り直したビューには新しい分が付く。破棄されると、Screen の分がキャンセルされる
- **検証**: 自動 View_token_is_canceled_when_view_is_unloaded

### Requirement: 出すのに失敗したら、片付けて、原因を返す

Screen を出す途中（アセットの先読み、初期化、ビューの読み込み、入場）で失敗したら、その操作で出そうとした Screen を全部片付け、先読みしたアセットを手放し、原因を出そうとした側に返さなければならない（MUST）。その操作で初めて出そうとした Screen は、破棄する。閉じるだけで残してあった Screen は、閉じた状態に戻し、破棄しない。Session は、その後も続けられる。先読みで失敗したときは、Layer に載っていた Screen は閉じずに残る。

#### Scenario: アセットの先読みで失敗する

- **WHEN** Screen が載っている Layer と空の Layer に、まとめて Screen を出し、片方の先読みは成功して、もう片方の先読みが失敗する
- **THEN** 原因がそのまま届く。出そうとした2つの Screen は破棄され、先読みしたアセットは手放される。載っていた Screen は、そのまま残る
- **検証**: 自動 Preload_failure_disposes_screens_and_releases_preloaded_assets

#### Scenario: 先読みの後、初期化で失敗する

- **WHEN** プレハブのビューを持つ Screen を出し、先読みは成功して、初期化が例外を投げる
- **THEN** 原因がそのまま届き、Screen は破棄され、先読みしたプレハブは手放される
- **検証**: 自動 Initialize_failure_releases_preloaded_assets

#### Scenario: 残してあった Screen を、失敗する Screen とまとめて出す

- **WHEN** 閉じるだけで残してあった Screen を、先読みに失敗する Screen とまとめて出す
- **THEN** 残してあった Screen は破棄されず、もう一度出せる。失敗した Screen は破棄される
- **検証**: 自動 Kept_screen_survives_failed_batch

#### Scenario: 残してあった Screen を出した後で、まとめて出したもう1つが失敗する

- **WHEN** 閉じるだけで残してあった Screen を、ビューを読み込めない Screen とまとめて出す
- **THEN** 残してあった Screen は、ビューが降ろされて閉じた状態に戻り、破棄されない。もう一度出せる。失敗した Screen は破棄される
- **検証**: 自動 Kept_screen_survives_view_load_failure_in_batch

#### Scenario: ビューを読み込めない

- **WHEN** ビューを読み込めない Screen を出す
- **THEN** 原因がそのまま届き、Screen は破棄され、Layer には残らない。読み込んだ直後の通知が届いていないので、降ろす直前の通知も届かない。その Layer には、続けて別の Screen を出せる
- **検証**: 自動 View_load_failure_fails_show_and_disposes_screen

#### Scenario: 描画の順を付けられないビュー

- **WHEN** 1つのビューに置ける数（40）を超える Canvas を持つビューの Screen を出す
- **THEN** 例外になり、Screen は破棄される。読み込んだ直後の通知が届いていないので、降ろす直前の通知も届かない
- **検証**: 自動 Too_many_canvases_fails_show_without_view_hooks

#### Scenario: 入場が失敗する

- **WHEN** 入場が例外を投げる Screen を出す
- **THEN** 原因が届き、ビューが破棄され、Screen が破棄される。入場が終わっていないので、退場は届かない
- **検証**: 自動 Enter_failure_fails_show_and_closes_screen

#### Scenario: まとめて出す途中で、1つが失敗する

- **WHEN** 2つの Layer にまとめて Screen を出し、2つ目のビューを読み込めない
- **THEN** 原因が届き、2つとも破棄され、どちらの Layer にも残らない。入場は、どちらにも届いていない
- **検証**: 自動 Failure_in_batch_discards_all_screens_of_the_batch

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
