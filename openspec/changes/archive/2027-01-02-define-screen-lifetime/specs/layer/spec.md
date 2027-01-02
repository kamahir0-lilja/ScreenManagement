## ADDED Requirements

### Requirement: Screen は、出てから閉じるまで生きる

Screen は、Layer に出てから閉じるまで、同じ Session に属し、同じ Layer に出ていなければならない（MUST）。背後でインスタンスがアンロードされても、画面は出たままで、属する Session と Layer は変わらない。閉じた Screen は、入れ替えで閉じたときも、Session と一緒に閉じたときも、破棄する。閉じた Screen を、もう一度出すことはできない。出ている Screen を、別の Layer に出すこともできない。Screen からは、属する Session と、そのコンテキストと、出ている Layer を、出ている間だけ読める。（合意: define-screen-lifetime）

#### Scenario: 背後でアンロードされてから、最前面に戻り、閉じる

- **WHEN** Session が Layer に Screen を出し、その上に、背後をアンロードする Session を呼ぶ。それが閉じた後に、Screen を閉じる
- **THEN** Screen から読める Session、コンテキスト、Layer は、出る前は無く、出ている間は同じ物で、インスタンスがアンロードされている間も変わらない。閉じた後は無い
- **検証**: 自動 Screen_keeps_its_session_and_layer_until_it_closes

#### Scenario: 閉じた Screen を、もう一度出す

- **WHEN** 閉じる操作で閉じた Screen と、入れ替えで閉じた Screen を、それぞれもう一度出す
- **THEN** どちらも例外になる。今出ている Screen は、出たまま
- **検証**: 自動 Closed_screen_cannot_be_shown_again

#### Scenario: 出ている Screen を、別の Layer に出す

- **WHEN** ある Layer に出ている Screen を、同じ Session の別の Layer に出す。次に、まだ出していない Screen を、1回の操作で、2つの Layer に出す
- **THEN** どちらも例外になる。出ていた Screen は、元の Layer に出たまま
- **検証**: 自動 Shown_screen_cannot_be_moved_to_another_layer

### Requirement: もう出ている Screen を渡しても、そのまま残る

もう出ている Screen を、出ている Layer にもう一度渡したら、そのまま残さなければならない（MUST）。引数は使わず、インスタンスは作り直さず、フックも呼ばない。ほかの Layer の Screen とまとめて渡し、そちらを出すのに失敗したときも、出たまま残る。中身の Screen と、出したままの枠を、毎回まとめて渡せるようにするため。（要件: C6）

#### Scenario: 出したままの枠と、新しい中身を、まとめて渡す

- **WHEN** 中身と枠を2つの Layer に出した後に、新しい中身と、もう出ている枠を、まとめて渡す。その後に、枠だけを渡す
- **THEN** 中身だけが入れ替わる。枠のインスタンスは同じ物のままで、初期化、入場、退場は、もう一度は届かない。渡した引数は使われない
- **検証**: 自動 Shown_screen_stays_when_passed_again

#### Scenario: まとめて渡した、ほかの Screen を出すのに失敗する

- **WHEN** もう出ている枠を、アセットの読み込みに失敗する Screen とまとめて渡す。次に、生成した直後のフックが失敗する Screen とまとめて渡す
- **THEN** どちらも原因が届き、失敗した Screen は破棄される。枠は、インスタンスも含めて、出たまま残る
- **検証**: 自動 Shown_screen_survives_failed_batch

### Requirement: 出すのに失敗したら、出そうとした Screen を片付けて、原因を返す

Screen を出す途中（アセットの読み込み、初期化、インスタンスの生成、入場）で失敗したら、その操作で出そうとした Screen を全部破棄し、読み込んだアセットを手放し、原因を出そうとした側に返さなければならない（MUST）。Session は、その後も続けられる。アセットの読み込みで失敗したときは、Layer に載っていた Screen は閉じずに残る。

#### Scenario: アセットの読み込みで失敗する

- **WHEN** Screen が載っている Layer と空の Layer に、まとめて Screen を出し、片方の読み込みは成功して、もう片方の読み込みが失敗する
- **THEN** 原因がそのまま届く。出そうとした2つの Screen は破棄され、読み込んだアセットは手放される。載っていた Screen は、そのまま残る
- **検証**: 自動 Preload_failure_disposes_screens_and_releases_preloaded_assets

#### Scenario: アセットを読み込んだ後、初期化で失敗する

- **WHEN** プレハブを持つ Screen を出し、読み込みは成功して、初期化が例外を投げる
- **THEN** 原因がそのまま届き、Screen は破棄され、読み込んだプレハブは手放される
- **検証**: 自動 Initialize_failure_releases_preloaded_assets

#### Scenario: インスタンスを生成した直後のフックが、失敗する

- **WHEN** インスタンスを生成した直後のフックが例外を投げる Screen を出す
- **THEN** 原因がそのまま届き、Screen は破棄され、Layer には残らない。生成した直後のフックは呼ばれているので、破棄する直前のフックも呼ばれる。その Layer には、続けて別の Screen を出せる
- **検証**: 自動 View_load_failure_fails_show_and_disposes_screen

#### Scenario: 描画の順を付けられないプレハブ

- **WHEN** `sortingOrder` を付け直す Canvas を、上限（100個）を超えて持つプレハブの Screen を出す
- **THEN** 例外になり、Screen は破棄される。生成した直後のフックが呼ばれていないので、破棄する直前のフックも呼ばれない
- **検証**: 自動 Too_many_canvases_fails_show_without_view_hooks

#### Scenario: 入場が失敗する

- **WHEN** 入場が例外を投げる Screen を出す
- **THEN** 原因が届き、インスタンスが破棄され、Screen が破棄される。入場が終わっていないので、退場は届かない
- **検証**: 自動 Enter_failure_fails_show_and_closes_screen

#### Scenario: まとめて出す途中で、1つが失敗する

- **WHEN** 2つの Layer にまとめて Screen を出し、2つ目の、インスタンスを生成した直後のフックが失敗する
- **THEN** 原因が届き、2つとも破棄され、どちらの Layer にも残らない。入場は、どちらにも届いていない
- **検証**: 自動 Failure_in_batch_discards_all_screens_of_the_batch

### Requirement: Layer は、重なりの1段で、Session を知らない

Layer は、重なりの1段でなければならない（MUST）。Session のシーンが載る Layer と、Session が足して Screen を1つ載せる Layer がある。シーンの Layer には Screen を出せないので、番号だけで持ち、利用者に見せない。足した Layer は、Screen を出していない間は空になる。番号はスタック全体で数えるので、Layer は、どの Session が足したかを知らない。利用者が Layer から読めるのは、今出ている Screen だけにする。（合意: define-screen-lifetime）

#### Scenario: 足した Layer を読む

- **WHEN** Session が Layer を2つ足し、奥の Layer に Screen を出し、閉じる
- **THEN** 足す前の Layer の一覧は空で、足した後は、足した Layer が奥から順に並ぶ。Layer からは、今出ている Screen を読める。Screen からは、出ている Layer を読め、出ていない間は無い
- **検証**: 自動 Layer_tells_its_current_screen

#### Scenario: Session が閉じた後に、Layer を読む

- **WHEN** Session が足して Screen を出した Layer を、外で持ち続け、Session が閉じた後に読む
- **THEN** 出ている Screen は無い
- **検証**: 自動 Layer_is_empty_after_session_closes

#### Scenario: Layer の代わりに、null を渡す

- **WHEN** Layer に出ていない Screen の Layer（null）を、出す、出して待つ、閉じる、のそれぞれに渡す
- **THEN** どれも、Layer が null だと分かる例外になる
- **検証**: 自動 Null_layer_is_rejected

## MODIFIED Requirements

### Requirement: 描画の順は、Layer の番号で決まる

Session は、呼ばれたときに、シーンが載る Layer の番号を1つ取らなければならない（MUST）。シーンを宣言しない Session も、1つ取る。新しい Layer の番号は、シーンの Layer も、後から足す Layer も、スタックの一番手前の Layer の番号に1を足した物にする。スタックが空なら 0 にする。Canvas の順は「Layer の番号 × 100 + その中での順」にする。シーンやプレハブを再生成したときも、同じ順を付ける。Layer の順に重なるのは、Render Mode と、描くカメラと、Sorting Layer が同じ Canvas どうしで、基盤は、これらを変えない。番号は 326 まで（Canvas の順の数値の上限のため）。Session ごとの Layer の数と、重ねる Session の数には、これとは別の上限を設けない。番号は、利用者に見せない。（要件: C6、合意: unify-session-layer）

#### Scenario: 2つの Layer を足した Session の上に、Session を呼ぶ

- **WHEN** Session が Layer を2つ足して、それぞれに Canvas を持つ Screen を出し、その上に Screen を1つ持つ Session を呼ぶ。上を閉じた後に、Layer をもう1つ足して Screen を出す
- **THEN** 背後の2つの Layer の Canvas の順は 100 からと 200 から。上の Session の Screen は 400 から（シーンの Layer が 3、足した Layer が 4）。上を閉じた後に足した Layer は 300 から
- **検証**: 自動 Canvas_order_follows_layer_number_across_sessions

#### Scenario: 上に呼んだ Session の、シーンと Screen が、再生成される

- **WHEN** Session の上に、Canvas を置いたシーンを宣言した Session を呼び、Layer を1つ足して Screen を出す。その上に、背後をアンロードする Session を呼び、それが閉じる
- **THEN** シーンの Canvas の順は 100 から、Screen の Canvas の順は 200 からで、再生成した後も変わらない
- **検証**: 自動 Canvas_order_follows_layer_number_before_and_after_reload

#### Scenario: 番号の上限まで、Layer を足す

- **WHEN** 1つの Session に、Layer を326枚足し、最後の Layer に Screen を出す。その後、もう1枚足そうとする
- **THEN** 326枚目の Layer の Canvas の順は 32600 から。327枚目は、例外になる
- **検証**: 自動 Session_can_add_layers_up_to_the_total_limit

#### Scenario: 番号を使い切った状態で、Session を呼ぶ

- **WHEN** Layer を326枚足した Session の上に、Session を呼ぶ
- **THEN** 呼び出しは例外になり、呼んだ Session はスタックに入らない。背後の Session には、何も届かない
- **検証**: 自動 Session_cannot_be_called_when_no_layer_number_is_left

### Requirement: Screen の結果は、出した側が受け取る

Screen は結果を返せ、Screen を出した側は、その結果を待てなければならない（MUST）。結果は1回だけで、2回目に返した物は無視する。Screen が失敗として終わったら、待っていた側に例外が届く。結果や失敗が、操作の途中（フックの中など）で出たときは、待っていた側の続きは、その操作が終わってから走る。待ち始めたのが、前の操作のフックの中でも、Screen を出す前でも同じ。別のスレッドで待つのをやめさせても、続きはメインスレッドで走る。（要件: C1）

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

#### Scenario: Screen が、結果を2回返す

- **WHEN** 出ている Screen が、結果を2回返し、その後に、結果を2回待つ
- **THEN** どちらも、1回目に返した結果が届く
- **検証**: 自動 Only_the_first_result_is_returned

### Requirement: Screen が持てるのは、プレハブ1つ

Screen が持てる Unity の側の物は、プレハブ1つでなければならない（MUST）。プレハブのキーは、Screen が、引数から決めて返す（`GetPrefabKey`）。返さない Screen は、プレハブを持たない。キーを決めるのは、出すときの1回だけ。基盤は、プレハブから、所属する Session のシーンに、直接生成する。生成してから移すことはしない。（要件: C3）

#### Scenario: プレハブを持つ Screen を出す

- **WHEN** プレハブを持つ Screen を、Session の Layer に出す
- **THEN** インスタンスは、所属する Session のシーンにいる。インスタンスのコンポーネントが最初に動く時点で、もうそのシーンにいる
- **検証**: 自動 Prefab_is_instantiated_into_session_scene

#### Scenario: プレハブのキーを返す Screen を、単独で呼ぶ

- **WHEN** プレハブのキーを返す Screen を、単独で呼んで、閉じる
- **THEN** 返したキーのプレハブから生成される。アセットの読み込みと解放は、1回ずつ行われる
- **検証**: 自動 Prefab_asset_is_loaded_and_released_once_per_screen

#### Scenario: Screen を入れ替える

- **WHEN** プレハブを持つ Screen が載っている Layer に、別の Screen を出す
- **THEN** 出ていった Screen の、プレハブのインスタンスは、破棄される。Session のシーンに残るのは、今出ている Screen のインスタンスだけ
- **検証**: 自動 Closed_screen_instance_is_destroyed

## REMOVED Requirements

### Requirement: Screen の寿命は、Session を書く人が決める

**Reason**: 閉じた Screen を破棄せずに残し、もう一度出せる機能を消した。Screen は、出てから閉じるまで生きる、と決めたため。
**Migration**: もう一度出すときは、新しい Screen を作る。残したい状態は、Session か、渡した物に持つ。出したままにするなら、別の Layer に出しておく。

### Requirement: 出すのに失敗したら、片付けて、原因を返す

**Reason**: 残してあった Screen を、失敗しても破棄しない、という決まりが要らなくなった。ほかの決まりは、「出すのに失敗したら、出そうとした Screen を片付けて、原因を返す」に引き継いだ。
**Migration**: 無し。

### Requirement: Layer は、重なりの1段

**Reason**: Layer から、持ち主の Session と、まだ使えるかを、読めなくした。番号は Session をまたいで数えるので、Layer が1つの Session に属する形と合わない。ほかの決まりは、「Layer は、重なりの1段で、Session を知らない」に引き継いだ。
**Migration**: Session は、Layer を足した Session が自分で知っている。Screen の Session は、`Screen.Session` で読める。
