# layer Specification

## Purpose

Session の中の Layer と Screen の動作を定める。重なりの位置を決める、Screen を出す・入れ替える・閉じる、ライフサイクルの順、インスタンスの受け取り方、寿命の伝え方を含む。

## Requirements

### Requirement: 複数の Layer の Screen は、一緒に出ていられる

1つの Layer の Screen を入れ替えても、ほかの Layer の Screen には何も届かず、出たままでなければならない（MUST）。複数の画面で共通の背景やヘッダーは、別の Layer に出しておくことで扱える。（要件: C6）

#### Scenario: 背景、中身、ヘッダーを出して、中身だけ入れ替える

- **WHEN** 3つの Layer に背景、中身、ヘッダーを出し、中身の Layer に別の Screen を出す
- **THEN** 中身だけが入れ替わる。背景とヘッダーのインスタンスは再生成されず、一時停止も退場も届かない
- **検証**: 自動 Replacing_content_keeps_other_layers

### Requirement: 複数の Layer に、まとめて出せる

複数の Layer に、1回の操作でまとめて Screen を出せなければならない（MUST）。渡した順に関係なく、奥の Layer から順に読み込み、全部のインスタンスが揃ってから、奥の Layer から順に入場を届ける。（要件: C5）

#### Scenario: 手前の Layer を先に渡して、まとめて出す

- **WHEN** 2つの Layer に、手前の Layer を先に渡して、まとめて Screen を出す
- **THEN** 奥の Layer の Screen から読み込まれ、2つとも読み込んだ後に、奥の Layer から入場が届く
- **検証**: 自動 Batch_is_loaded_from_back_layer_regardless_of_argument_order

### Requirement: 同じ Layer に出すと、入れ替わる

Screen が載っている Layer に別の Screen を出すと、載っていた Screen が閉じてから、新しい Screen が出なければならない（MUST）。入れ替えは、既定では画面を隠さない。入れ替えごとに、画面を隠す演出を渡せる。渡したときは、載っていた Screen に退場を届けてから画面を隠し、画面を隠している間に入れ替えて、出し終えたら画面を見せる。出すのに失敗したときも、その操作で隠した画面は見せる。

#### Scenario: Screen が載っている Layer に、別の Screen を出す

- **WHEN** Screen が載っている Layer に、別の Screen を出す
- **THEN** 載っていた Screen に退場が届き、インスタンスが破棄され、Screen が破棄される。その後に、新しい Screen が初期化され、インスタンスが生成され、入場が届く
- **検証**: 自動 Show_replaces_current_screen

#### Scenario: 画面を覆う演出を渡して、入れ替える

- **WHEN** Screen が載っている Layer に、画面を隠す演出を渡して、別の Screen を出す
- **THEN** 載っていた Screen に退場が届いてから画面を隠し、画面を隠している間にインスタンスが入れ替わり、新しい Screen の入場の後に画面が見える
- **検証**: 自動 Show_with_transition_covers_the_replacement

#### Scenario: 画面を覆う演出を渡した入れ替えが、失敗する

- **WHEN** 画面を隠す演出を渡して、プレハブを読み込めない Screen を出す
- **THEN** 例外が届いた時点で、画面は見えている
- **検証**: 自動 Failed_show_with_transition_lifts_the_cover

### Requirement: Screen のライフサイクルは、決まった順で届く

Screen には、初期化、プレハブを読み込んだ直後、入場、退場、インスタンスをアンロードする直前、破棄が、この順で届かなければならない（MUST）。プレハブを持たない Screen には、インスタンスについての通知は届かない。

#### Scenario: Screen を出して、閉じる

- **WHEN** プレハブを持つ Screen を出し、結果を返して閉じる
- **THEN** 初期化、読み込んだ直後、入場、退場、アンロードする直前、破棄が、この順で1回ずつ届く
- **検証**: 自動 Screen_lifecycle_runs_in_order

#### Scenario: ビューを持たない Screen を出す

- **WHEN** プレハブを持たない Screen を出し、結果を返して閉じる
- **THEN** 初期化、入場、退場、破棄だけが届く
- **検証**: 自動 Screen_without_view_can_be_shown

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

### Requirement: 寿命を、キャンセルで受け取れる

Screen は、自分が破棄されたことと、今のインスタンスがアンロードされたことを、それぞれキャンセルとして受け取れなければならない（MUST）。インスタンスが再生成されると、新しいインスタンスの分が渡される。

#### Scenario: ビューが降ろされ、作り直され、最後に破棄される

- **WHEN** Screen が上に背後をアンロードする Session を呼んで戻り、その後に Session が閉じる
- **THEN** インスタンスがアンロードされた時点で、そのインスタンスの分だけがキャンセルされる。再生成したインスタンスには新しい分が付く。破棄されると、Screen の分がキャンセルされる
- **検証**: 自動 View_token_is_canceled_when_view_is_unloaded

### Requirement: Screen を動かせるのは、Session を書く人だけ

Screen を出す、入れ替える、閉じる操作は、Session の中からだけ行えなければならない（MUST）。Layer を読めるだけの外の仕組みや、Screen からは、Screen を動かせない。Session が指定できるのは、自分のシーンより手前の Layer だけである。背後の Session に出ている Screen の Layer は、シーンより手前ではないので、断る。まだ何も出していない段や、閉じた Session の段は、ただの位置なので、見分けない。そのときも、ほかの Session の Screen は動かない。

#### Scenario: 別の Session の Layer を動かそうとする

- **WHEN** 上に呼ばれた Session が、背後の Session の Screen が出ている Layer を、閉じる、出す、出して待つ、のそれぞれに渡す
- **THEN** どれも例外になり、背後の Session の Screen は出たままで、渡した Screen は初期化されない
- **検証**: 自動 Layer_of_other_session_is_rejected

#### Scenario: 覆われている Session が、上の Session の Layer を閉じようとする

- **WHEN** 上に Session を呼んだ背後の Session が、上の Session の Layer を「閉じる」に渡す
- **THEN** 例外になり、上の Session の Screen は出たままで、破棄されない
- **検証**: 自動 Covered_session_cannot_close_layer_of_upper_session

#### Scenario: 公開されている操作を調べる

- **WHEN** 公開の型の、待つメソッドを調べる
- **THEN** ルートの入口と、差し替える物（演出、ローダー）と、Screen の結果を待つメソッドのほかは、外から呼べない
- **検証**: 自動 Screens_can_be_operated_only_from_inside

### Requirement: Screen と Session は、部品を型で受け取る

Screen は、プレハブのインスタンスの中から、Session は、自分のシーンの中から、コンポーネントを型で指定して受け取れなければならない（MUST）。子も、非アクティブな物も探す。見つからないとき、探す先が無いとき（生成する前、アンロードされた後）は、例外にする。Session は、Screen のプレハブのインスタンスの中は、探さない。基盤は、受け取るコンポーネントの型も、ロジックの置き場も定めない。（要件: C3、C4）

#### Scenario: 種類の違う部品を受け取る

- **WHEN** Unity のコンポーネントと自作のコンポーネントを持つプレハブの Screen を出し、閉じる
- **THEN** 出ている間は、両方のコンポーネントを、自分のプレハブのインスタンスの中から受け取れる。生成する前と、閉じた後は、例外になる
- **検証**: 自動 Screen_receives_parts_of_any_type

#### Scenario: Screen が、プレハブに無い部品を受け取ろうとする

- **WHEN** 出ている Screen が、プレハブに無い型のコンポーネントを受け取ろうとする
- **THEN** 例外になり、何が見つからなかったかが伝わる
- **検証**: 自動 Require_throws_when_part_is_missing

#### Scenario: Session が、シーンの中の部品を受け取る

- **WHEN** シーンの中の、非アクティブな子にコンポーネントを持つ Session が、同じ型のコンポーネントをプレハブに持つ Screen を出して、その型のコンポーネントを受け取る
- **THEN** シーンの中のコンポーネントが返る。Screen のプレハブのインスタンスのコンポーネントは、返らない。シーンが無くなった後は、例外になる
- **検証**: 自動 Session_receives_parts_from_its_scene_but_not_from_screen_prefabs

#### Scenario: Session が、シーンに無い部品を受け取ろうとする

- **WHEN** 空のシーンを持つ Session が、Screen のプレハブにしか無い型のコンポーネントを受け取ろうとする
- **THEN** 例外になり、何が見つからなかったかが伝わる
- **検証**: 自動 Session_require_throws_when_part_is_missing

#### Scenario: Session が、閉じたばかりの Screen と同じ型の部品を受け取ろうとする

- **WHEN** 空のシーンを持つ Session が、Screen を閉じた直後（インスタンスの破棄が済む前）に、その Screen のプレハブにしか無い型のコンポーネントを受け取ろうとする
- **THEN** 例外になる。破棄を待っている物のコンポーネントは、返らない
- **検証**: 自動 Session_does_not_receive_parts_of_screen_just_closed

### Requirement: Screen が持てるのは、プレハブ1つ

Screen が持てる Unity の側の物は、プレハブ1つでなければならない（MUST）。プレハブのキーは、Screen が、引数から決めて返す（`GetPrefabKey`）。返さない Screen は、プレハブを持たない。キーを決めるのは、出すときの1回だけ。基盤は、プレハブから、所属する Session のシーンに、直接生成する。生成してから移すことはしない。（要件: C3）

#### Scenario: プレハブを持つ Screen を出す

- **WHEN** プレハブを持つ Screen を、Session の Layer に出す
- **THEN** インスタンスは、所属する Session のシーンにいる。インスタンスのコンポーネントが最初に動く時点で、もうそのシーンにいる
- **検証**: 自動 Prefab_is_instantiated_into_session_scene

#### Scenario: プレハブのキーを返す Screen を、出して閉じる

- **WHEN** プレハブのキーを返す Screen を、単独で呼んで、閉じる
- **THEN** 返したキーのプレハブから生成される。アセットの読み込みと解放は、1回ずつ行われる
- **検証**: 自動 Prefab_asset_is_loaded_and_released_once_per_screen

#### Scenario: Screen を入れ替える

- **WHEN** プレハブを持つ Screen が載っている Layer に、別の Screen を出す
- **THEN** 出ていった Screen の、プレハブのインスタンスは、破棄される。Session のシーンに残るのは、今出ている Screen のインスタンスだけ
- **検証**: 自動 Closed_screen_instance_is_destroyed

### Requirement: プレハブのアセットを、キーで先に読んでおける

Session は、プレハブのアセットを、出す前に読んでおけなければならない（MUST）。先読みは、キーを並べて頼む。アセットを読み込んで持っておくだけで、生成はしない。読んだアセットは、返された物を破棄するか、先読みした Session が閉じると、手放される。先読みの失敗は、例外にせず、ログに出す。先読みをしてもしなくても、Screen を出す手順は変わらない。同梱のローダーでは、先読みが終わっていれば、出すときに、アセットの読み込みを待たない。何を先に読むかを、どこに並べておくかは、利用する側が決める。基盤は、型から先読みする口を持たない。

#### Scenario: キーを指定して先読みし、その Screen を出す

- **WHEN** Session が、Screen のプレハブのキーを指定して先読みし、その Screen を出して、閉じる
- **THEN** 先読みの時点で、アセットが1回読み込まれ、何も生成されない。出すときに、Screen の分の読み込みを、ローダーにもう一度頼む。Screen を閉じると、Screen の分だけが解放され、先読みの分は残る
- **検証**: 自動 Preload_loads_asset_without_instantiating

#### Scenario: 先読みした Session が閉じる

- **WHEN** キーを指定して先読みした Session が、閉じる
- **THEN** 先読みしたアセットは、解放される
- **検証**: 自動 Preloaded_prefab_is_released_when_session_closes

#### Scenario: 先読みした物を、破棄する

- **WHEN** 先読みで返された物を、2回破棄し、その後 Session が閉じる
- **THEN** アセットの解放は、1回だけ頼まれる
- **検証**: 自動 Disposing_preload_releases_the_asset

#### Scenario: 先読みに失敗する

- **WHEN** 読み込めないキーを先読みし、その後、同じキーの Screen を出す
- **THEN** 先読みの失敗は、ログに出るだけで、Session は続く。出すときに、もう一度読み込みを試し、そこで原因が届く
- **検証**: 自動 Preload_failure_is_logged_and_show_reports_the_error

#### Scenario: キーをいくつも並べて、先読みする

- **WHEN** 同じキーが重なっている、キーの並びを渡して先読みし、返された物を破棄する
- **THEN** 並べたキーのプレハブが、1回ずつ読み込まれる。破棄すると、どれも解放される
- **検証**: 自動 Preload_of_several_keys_loads_each_once

#### Scenario: 同じキーを重ねて先読みし、失敗する

- **WHEN** 読み込めないキーを、2つ重ねて渡して、先読みする
- **THEN** 読み込みを試すのは1回で、失敗のログも1回だけ出る
- **検証**: 自動 Preload_failure_of_repeated_key_is_logged_once

#### Scenario: Addressables のプレハブを先読みして、出す

- **WHEN** Addressables のローダーで先読みし、読み込みが終わった後に、同じキーの Screen を出す
- **THEN** 次のフレームを待たずに、プレハブから生成される
- **検証**: 自動 Preloaded_addressable_is_shown_without_waiting

### Requirement: DI のスコープを、生成した直後のフックで組み立てられる

DI ライブラリのスコープは、シーンを用意した直後と、インスタンスを生成した直後のフックの中で、親を指定して組み立てられなければならない（MUST）。シーンが先に用意され、奥の Layer から生成されるので、再生成の後も親子の順が守られる。（要件: C5）

#### Scenario: DI ライブラリのスコープを、奥の Layer と手前の Layer で親子にする

- **WHEN** プレハブに DI のスコープを置いた Screen を、奥の Layer と手前の Layer に出す。手前の Screen は、生成した直後のフックで、奥のスコープを親に指定して組み立てる。その後、背後をアンロードする Session を呼んで戻る
- **THEN** 手前のスコープは奥のスコープの子になり、奥に登録した物を解決できる。戻った後は、再生成した手前が、再生成した奥から解決できる
- **検証**: 自動 Scope_in_front_layer_becomes_child_of_scope_in_back_layer

#### Scenario: DI ライブラリのスコープを、Session のシーンと、Screen のプレハブで親子にする

- **WHEN** シーンに DI のスコープを置いた Session が、プレハブに DI のスコープを置いた Screen を出す。Screen は、生成した直後のフックで、シーンのスコープを親に指定して組み立てる。その後、背後をアンロードする Session を呼んで戻る
- **THEN** Screen のスコープは、シーンのスコープの子になり、シーンに登録した物を解決できる。戻った後は、再生成した Screen が、再生成したシーンのスコープから解決できる
- **検証**: 自動 Scope_in_screen_prefab_becomes_child_of_scope_in_session_scene

#### Scenario: 生成した直後のフックが、失敗する

- **WHEN** Screen の、インスタンスを生成した直後のフックが例外を投げる
- **THEN** 出す操作は失敗する。インスタンスは残らず、読み込んだアセットは手放される。失敗した直後に Session が同じ型のコンポーネントを探しても、破棄を待っている物からは返らない
- **検証**: 自動 Instantiated_hook_failure_destroys_the_instance

### Requirement: ローダーは、読み込み1回につき、`PrefabHandle` を1つ返す

プレハブのローダー（`IPrefabLoader`）は、読み込み1回につき、`PrefabHandle` を1つ返さなければならない（MUST）。`PrefabHandle` は、読み込んだプレハブを持ち、破棄すると、その読み込みの分を解放する。解放が要らないローダーは、解放する処理を渡さずに作る。（要件: C7、合意: prefab-handle）

#### Scenario: 解放が要らないローダー

- **WHEN** 解放する処理を渡さずに `PrefabHandle` を返すローダーで、Screen を出して閉じ、同じキーの別の Screen を出す
- **THEN** どちらも出せる。読み込みは、Screen ごとに頼まれる
- **検証**: 自動 Loader_without_release_works

### Requirement: `PrefabHandle` は、基盤が破棄する

ローダーが返した `PrefabHandle` は、それを受け取った Screen か先読みが、1回の読み込みにつき1つずつ破棄しなければならない（MUST）。ローダーは、返した後に破棄しない。`PrefabHandle` を何度破棄しても、解放は1回だけ行う。ローダーが null か、プレハブの無い `PrefabHandle` を返したら、読み込めなかったとして扱う。（要件: C7）

#### Scenario: 2回破棄する

- **WHEN** 解放する処理を渡して作った `PrefabHandle` を、2回破棄する
- **THEN** 渡した処理は、1回だけ呼ばれる
- **検証**: 自動 Prefab_handle_releases_only_once

#### Scenario: ローダーが、プレハブを返さない

- **WHEN** ローダーが、null か、プレハブの無い `PrefabHandle` を返すキーで、Screen を出す
- **THEN** どちらも、キーのプレハブを読み込めなかったという例外になる。返された `PrefabHandle` は、破棄される
- **検証**: 自動 Loader_returning_no_prefab_fails_the_show

### Requirement: Addressables のローダーは、読み込み1回につき、Addressables のハンドルを1つ持つ

同梱の Addressables のローダーは、読み込み1回につき Addressables のハンドルを1つ持ち、返した `PrefabHandle` が破棄されたとき、読み込めなかったとき、待つのをやめたときに、そのハンドルを解放しなければならない（MUST）。（要件: C7）

#### Scenario: Addressables のローダーで、読み込んで、返された `PrefabHandle` を破棄する

- **WHEN** Addressables のローダーでプレハブを読み込み、返された `PrefabHandle` を2回破棄する
- **THEN** 読み込むと、Addressables の参照が1つ増える。1回目の破棄で、元の数に戻る。2回目の破棄では、変わらない
- **検証**: 自動 Load_holds_one_handle_and_release_gives_it_back_once

#### Scenario: Addressables のローダーで、同じキーを2回読み込む

- **WHEN** Addressables のローダーで、同じキーを2回読み込み、返された `PrefabHandle` を1つずつ破棄する
- **THEN** 読み込むたびに、Addressables の参照が1つ増える。破棄するたびに、1つ減り、最後は元の数に戻る
- **検証**: 自動 Each_load_holds_its_own_handle

#### Scenario: Addressables の読み込みを、待つのをやめる

- **WHEN** Addressables のローダーで読み込みを始め、終わる前にキャンセルする
- **THEN** 読み込みはキャンセルの例外になる。読み込みそのものが終わった後に、Addressables のハンドルは残っていない
- **検証**: 自動 Canceled_load_does_not_leave_a_handle

#### Scenario: キャンセルした読み込みが続いている間に、別のキーを読み込む

- **WHEN** Addressables のローダーで、読み込みをキャンセルし、別のキーを読み込む。その途中で、キャンセルした側の読み込みそのものが終わる
- **THEN** 返るのは、頼んだキーのプレハブ
- **検証**: 自動 Load_after_canceled_load_returns_its_own_prefab

#### Scenario: Addressables の読み込みを、別のスレッドでキャンセルする

- **WHEN** Addressables のローダーの読み込みを、別のスレッドでキャンセルする
- **THEN** キャンセルの例外は、メインスレッドで届く
- **検証**: 自動 Load_canceled_from_another_thread_ends_on_main_thread

#### Scenario: Addressables のローダーで、無いキーを読み込む

- **WHEN** Addressables のローダーで、登録されていないキーを読み込む
- **THEN** 例外になる
- **検証**: 自動 Unknown_key_fails

#### Scenario: Addressables のローダーを使って、同じキーの Screen を2つ出す

- **WHEN** Addressables のローダーを渡したコンテキストで、同じキーの Screen を2つの Layer に出し、1つずつ閉じる
- **THEN** 2つとも出している間、Addressables の参照は2つ増えている。1つ閉じるたびに、1つ減り、両方閉じると元の数に戻る
- **検証**: 自動 Screen_holds_the_asset_only_while_shown

### Requirement: 破棄した `PrefabHandle` は、プレハブを持たない

`PrefabHandle` を破棄したら、その `Prefab` は null にならなければならない（MUST）。ローダーが、破棄済みの `PrefabHandle` をもう一度返したら、読み込めなかったとして扱う。（合意: clear-disposed-prefab-handle）

#### Scenario: ローダーが、破棄済みの `PrefabHandle` をもう一度返す

- **WHEN** いつも同じ `PrefabHandle` を返すローダーで、Screen を出して閉じ、同じキーの別の Screen を出す
- **THEN** 1回目は出せて、閉じると解放される。2回目は、キーのプレハブを読み込めなかったという例外になり、プレハブのインスタンスは作られない。解放は1回だけ行われる
- **検証**: 自動 Loader_reusing_a_disposed_handle_fails_the_show

### Requirement: Canvas の順を付け直しても、1つのプレハブやシーンの中の Canvas どうしの重なり方は変わらない

基盤が `sortingOrder` を付け直すのは、親に Canvas が無い Canvas と、`overrideSorting` が付いている入れ子の Canvas だけでなければならない（MUST）。World Space の Canvas と、その中の Canvas には付けない。`overrideSorting` は、基盤からは変えない。元の値の大小は保ち、元が同じ値なら、付け直した後も同じ値にする。Canvas が非アクティブでも、同じように扱う。付け直せるのは、1つのプレハブやシーンにつき、100個まで。付け直さない Canvas は、数えない。付け直した Canvas と、Sprite やパーティクル、World Space の Canvas との前後は、保たない。（合意: preserve-canvas-order）

#### Scenario: 入れ子の Canvas の後ろに、親の UI がある

- **WHEN** 親の Canvas の中に、`overrideSorting` を付けていない入れ子の Canvas を持つプレハブの Screen を出す
- **THEN** 親の Canvas にだけ順が付く。入れ子の Canvas は `overrideSorting` が付いていないままで、親の中での並びのとおりに描かれる
- **検証**: 自動 Nested_canvas_is_still_sorted_inside_its_parent

#### Scenario: 切り抜く範囲の中に、入れ子の Canvas がある

- **WHEN** `RectMask2D` の中に、入れ子の Canvas を持つプレハブの Screen を出す
- **THEN** 入れ子の Canvas の中の UI も、切り抜かれる
- **検証**: 自動 Nested_canvas_in_rect_mask_is_still_clipped

#### Scenario: `sortingOrder` が同じ Canvas が、並んでいる

- **WHEN** `sortingOrder` が 1、1、0 の Canvas を持つプレハブの Screen を、100 から始まる Layer に出す
- **THEN** 付け直した値は 101、101、100 になる
- **検証**: 自動 Canvases_with_same_order_stay_at_same_order

#### Scenario: 非アクティブな入れ子の Canvas が、自分で順を決めている

- **WHEN** `overrideSorting` を付けた入れ子の Canvas が非アクティブなプレハブの Screen を出し、後でその Canvas をアクティブにする
- **THEN** その Canvas にも、Screen を出したときに、その Layer の順が付いている
- **検証**: 自動 Inactive_nested_canvas_with_override_sorting_gets_layer_order

#### Scenario: World Space の Canvas がある

- **WHEN** World Space の Canvas と、その中で `overrideSorting` を付けた入れ子の Canvas（アクティブな物と、非アクティブな物）と、画面に描く Canvas を持つプレハブの Screen を出す
- **THEN** World Space の Canvas と、その中の Canvas の値は変わらない。画面に描く Canvas には、その Layer の最初の順が付く
- **検証**: 自動 World_space_canvas_keeps_its_order

#### Scenario: 入れ子の Canvas が、たくさんある

- **WHEN** 1つの Canvas の中に、`overrideSorting` を付けていない入れ子の Canvas を100個持つプレハブの Screen を出す
- **THEN** 例外にならずに出る
- **検証**: 自動 Nested_canvases_do_not_count_toward_the_limit

### Requirement: Screen と先読みは、それぞれプレハブを読み込み、自分の分を解放する

Screen と先読みは、それぞれローダーにプレハブの読み込みを頼み、返された `PrefabHandle` を1つずつ持って、自分で破棄しなければならない（MUST）。Screen の分は、プレハブのインスタンスと一緒に破棄する。背後でアンロードされたときも破棄し、再生成するときに、もう一度読み込む。先読みの分は、先読みを破棄するか、先読みした Session が閉じると、破棄する。基盤は、同じキーの読み込みを1回にまとめず、使われている数も数えない。1つが破棄されても、同じキーのほかの分のアセットを残すことは、ローダーに求める。（要件: C7、合意: remove-prefab-refcount）

#### Scenario: 先読みの途中に、同じキーの Screen を出す

- **WHEN** あるキーの先読みが終わらないうちに、同じキーの Screen を出し、その後 Session が閉じる
- **THEN** ローダーへの読み込みは、先読みと Screen で1回ずつ、合わせて2回頼まれる。Screen の分の読み込みが終わるまで、生成には進まない。Session が閉じると、解放も2回行われる
- **検証**: 自動 Same_prefab_key_is_loaded_separately_while_loading

#### Scenario: 先読みの途中に、先読みを破棄する

- **WHEN** あるキーを先読みし、読み込みが終わる前に、先読みを破棄する。ローダーは、キャンセルされても、最後まで読み込んで返す
- **THEN** 破棄した時点では、解放は行われない。読み込みが終わった後に、1回だけ行われる
- **検証**: 自動 Prefab_released_while_loading_is_unloaded_after_load

#### Scenario: 先読みの途中に、先読みを破棄して、もう一度先読みする

- **WHEN** あるキーを先読みし、読み込みが終わる前に破棄して、同じキーをもう一度先読みする。その後、両方の読み込みが終わる
- **THEN** 破棄した分だけが、解放される。2つ目の分は、破棄するまで残る
- **検証**: 自動 Prefab_preloaded_again_while_loading_survives_the_first_release

#### Scenario: まとめて出す Screen の、1つの読み込みが失敗する

- **WHEN** 2つの Screen をまとめて出し、1つの読み込みがすぐに失敗して、もう1つの読み込みは、その後に終わる
- **THEN** 出す操作は、両方の読み込みの終わりを待ってから、失敗の原因を投げる。後から読み込めたアセットも、解放される
- **検証**: 自動 Failed_batch_releases_the_asset_loaded_later

#### Scenario: 出す操作の、覆う演出が失敗する

- **WHEN** 画面を隠す演出を渡して Screen を出し、演出が例外を投げる
- **THEN** 出そうとした Screen は破棄され、先に読んだアセットは解放される
- **検証**: 自動 Failed_cover_releases_acquired_assets

#### Scenario: 入れ替えの、覆う演出が失敗する

- **WHEN** Screen が載っている Layer に、画面を隠す演出を渡して別の Screen を出し、演出が例外を投げる
- **THEN** 載っていた Screen には、退場、アンロードする直前の通知、破棄の順に届き、Layer には何も載っていない。出そうとした Screen も破棄される
- **検証**: 自動 Failed_cover_closes_the_screen_being_replaced

### Requirement: Screen を出す途中のキャンセルは、ローダーの終わりを待って、片付ける

Screen を出す操作は、プレハブの読み込みの途中でキャンセルされたら、ローダーが例外を投げるか、`PrefabHandle` を返すまで待ち、メインスレッドで片付けなければならない（MUST）。ローダーが返した `PrefabHandle` は、使わずに破棄する。そのため、キャンセルを見ないローダーでは、読み込みが終わるまで、Session は閉じ終わらない。再生成の途中でも、同じように待つ。同梱のローダーは、キャンセルされたら、読み込みの終わりを待たずに、例外を投げる。

#### Scenario: キャンセルを見るローダーの読み込みの途中に、別のスレッドでキャンセルする

- **WHEN** キャンセルされたら例外を投げるローダーで、Screen を出す操作が読み込みを待っている間に、別のスレッドで Session のトークンをキャンセルする
- **THEN** 読み込みが終わらなくても、Session は閉じる。出そうとした Screen の片付けは、メインスレッドで行われる
- **検証**: 自動 Show_canceled_from_another_thread_cleans_up_on_main_thread

#### Scenario: キャンセルを見ないローダーの読み込みの途中に、キャンセルする

- **WHEN** キャンセルされても最後まで読み込んで返すローダーで、Screen を出す操作が読み込みを待っている間に、Session のトークンをキャンセルする
- **THEN** 読み込みが終わるまで、Session は閉じ終わらない。終わると、プレハブは生成されず、返された `PrefabHandle` は1回破棄され、Session はキャンセルの例外で閉じる。片付けは、メインスレッドで行われる
- **検証**: 自動 Canceled_show_waits_for_loader_ignoring_the_token

#### Scenario: Resources の読み込みの途中に、キャンセルする

- **WHEN** 既定のローダーで読み込みを始め、終わる前にキャンセルする
- **THEN** 読み込みは、キャンセルの例外になる
- **検証**: 自動 Canceled_resource_load_throws

### Requirement: Resources のローダーは、読み込み済みのプレハブを、弱い参照で覚える

既定の Resources のローダーは、読み込んだプレハブを弱い参照で覚え、使われている物をもう一度頼まれたら、待たずに返さなければならない（MUST）。覚えていても、使われなくなったアセットのアンロードを妨げない。アンロードされた物は返さず、読み込み直す。（合意: remove-prefab-refcount）

#### Scenario: Resources のプレハブを先読みして、出す

- **WHEN** 既定のローダーで先読みし、読み込みが終わった後に、同じキーの Screen を出す
- **THEN** 次のフレームを待たずに、プレハブから生成される
- **検証**: 自動 Preloaded_resource_is_shown_without_waiting

#### Scenario: 使われなくなった Resources のプレハブを、アンロードする

- **WHEN** 既定のローダーで読み込んだ `PrefabHandle` を破棄し、`Resources.UnloadUnusedAssets()` を呼ぶ
- **THEN** ローダーが残っていても、プレハブのアセットはメモリから消える
- **検証**: 自動 Unused_resource_can_be_unloaded

#### Scenario: 破棄された Resources のプレハブを、もう一度頼む

- **WHEN** 既定のローダーで読み込んだプレハブが、メモリから破棄された後に、同じキーをもう一度読み込む
- **THEN** 破棄された物は返らず、読み込み直した物が返る
- **検証**: 自動 Destroyed_resource_is_loaded_again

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
- **THEN** 2枚とも出ていて、後から出した方が手前に描かれる。手前から順に答えると、それぞれの結果が届いて閉じる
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

- **WHEN** 値を入れ忘れた Layer を、出す、出して待つ、閉じる、のそれぞれに渡す
- **THEN** どれも例外になり、次の段の読み方が文で分かる
- **検証**: 自動 Unset_layer_is_rejected

### Requirement: 出ている Screen は、Session の一覧で調べる

Session は、出ている Screen の一覧を、奥から手前の順で見せなければならない（MUST）。段を取っただけでは、増えない。Session が閉じると、空になる。（合意: layer-as-position）

#### Scenario: 手前の Layer から先に出し、途中の Screen を閉じる

- **WHEN** 段を3つ取り、手前、奥、間の順に Screen を出し、間の Screen を閉じる
- **THEN** 段を取っただけの間は、一覧は空。出すと、奥から手前の順に並び、外から書き換えられない。閉じた Screen は一覧から外れる。Screen から読める Layer は、出ている間だけある
- **検証**: 自動 Screens_are_listed_from_back_to_front

#### Scenario: 閉じた Session の一覧を読む

- **WHEN** Screen を出した Session を外で持ち続け、閉じた後に、一覧を読む
- **THEN** 空になっている
- **検証**: 自動 Screens_are_empty_after_session_closes

### Requirement: 出ている Screen は、別のルートへ移せない

もう出ている Screen を、別の Session に渡したら、例外にしなければならない（MUST）。ルートを2つ動かすと、別の Session に同じ番号の段ができるので、段だけでなく、属する Session も見る。

#### Scenario: もう1つのルートの、同じ段に出す

- **WHEN** ルートを2つ動かし、片方に出ている Screen を、もう片方の、同じ番号の段に出す
- **THEN** 例外になる。Screen は、元の Session に出たまま
- **検証**: 自動 Shown_screen_cannot_be_shown_in_another_root

### Requirement: 描画の順は、Layer の番号で決まり、番号には上限がある

シーンが載る段は、Session を呼んだときに、背後の Session の一番手前の段の次に決めなければならない（MUST）。シーンを宣言しない Session も、1段使う。スタックが空なら、番号は 0。Canvas の順は「Layer の番号 × 100 + その中での順」にし、再生成したときも同じ順を付ける。番号は 326 まで（Canvas の順の数値の上限のため）。Screen を出すときと、Session を呼ぶときに確かめる。Session ごとの段の数と、重ねる Session の数には、これとは別の上限を設けない。Layer の順に重なるのは、Render Mode と、描くカメラと、Sorting Layer が同じ Canvas どうしで、基盤は、これらを変えない。（要件: C6、合意: unify-session-layer）

#### Scenario: 2つの Layer を使う Session の上に、Session を呼ぶ

- **WHEN** Session が、2つの Layer に Canvas を持つ Screen を出し、その上に Screen を1つ持つ Session を呼ぶ。上を閉じた後に、もう1つ手前の Layer に Screen を出す
- **THEN** 背後の2つの Screen の Canvas の順は 100 からと 200 から。上の Session の Screen は 400 から（シーンの段が 3、Screen の段が 4）。上を閉じた後に出した Screen は 300 から
- **検証**: 自動 Canvas_order_follows_layer_number_across_sessions

#### Scenario: 上に呼んだ Session の、シーンと Screen が、再生成される

- **WHEN** Session の上に、Canvas を置いたシーンを宣言した Session を呼び、Screen を1つ出す。その上に、背後をアンロードする Session を呼び、それが閉じる
- **THEN** シーンの Canvas の順は 100 から、Screen の Canvas の順は 200 からで、再生成した後も変わらない
- **検証**: 自動 Canvas_order_follows_layer_number_before_and_after_reload

#### Scenario: 番号の上限の段に、Screen を出す

- **WHEN** 1つの Session で、326 段目に Screen を出す。その後、次の段に、もう1つ出そうとする
- **THEN** 326 段目の Canvas の順は 32600 から。次の段に出すのは例外になり、渡した Screen は初期化されない
- **検証**: 自動 Screen_can_be_shown_up_to_the_last_layer

#### Scenario: 番号を使い切った状態で、Session を呼ぶ

- **WHEN** 326 段目に Screen を出した Session の上に、Session を呼ぶ
- **THEN** 呼び出しは例外になり、呼んだ Session はスタックに入らない。背後の Session には、何も届かない
- **検証**: 自動 Session_cannot_be_called_when_no_layer_number_is_left

### Requirement: 使っている間のプレハブは、`Resources.UnloadUnusedAssets()` で消えない

先読みした物と、Screen を出す途中の物と、出ている Screen のプレハブは、`Resources.UnloadUnusedAssets()` を呼んでも、残らなければならない（MUST）。背後でアンロードしている間の Screen のプレハブは、手放しているので、消えてよい。Unity は、static からたどれない物を、使われていないと見なすことがあるので、動いているルートを static な一覧に持つ。ルートが終わったら、どの終わり方でも一覧から外す。ルートが2つあっても、互いの出し入れに影響しない。前の再生のルートは、次の再生に残さない。（合意: keep-used-prefabs-alive）

#### Scenario: 使っている間に、static な一覧からたどる

- **WHEN** 先読みした後、ほかの Screen の読み込みを待つ間、その間に別の操作が断られた後、画面を隠す演出の間、まとめて出すほかの Screen を生成している間、出ている間、背後で非アクティブになっている間に、動いているルートの一覧から、プレハブをたどる
- **THEN** どの時点でもたどれる。先読みを破棄した後と、Screen を閉じた後は、たどれない。出す途中の Screen は、まだ一覧（`Screens`）に入らず、Layer も無い
- **検証**: 自動 Used_prefabs_are_reachable_from_running_roots

#### Scenario: Screen を出す操作が、いろいろな終わり方をする

- **WHEN** Screen を出す操作が、成功する、失敗する、途中で Session ごとキャンセルされる
- **THEN** どの場合も、出す途中の Screen を持つ所は、空に戻る
- **検証**: 自動 Opening_screens_are_let_go_however_the_show_ends

#### Scenario: ルートが、いろいろな終わり方をする

- **WHEN** ルートを2つ同時に動かし、片方は結果を返し、もう片方は失敗する。ほかに、途中でキャンセルするルートと、始める前に断られるルートを呼ぶ
- **THEN** 動いている間だけ一覧にあり、どの終わり方でも外れる。片方が終わっても、もう片方は残る
- **検証**: 自動 Running_roots_are_held_until_they_end

#### Scenario: ルートを動かしたまま、再生を止める

- **WHEN** 終わらないルートを動かしたまま再生を止め、コードを読み直さずに、もう一度再生する
- **THEN** 一覧は空に戻っている。テストでは、Unity に空へ戻すよう頼む印が付いていることを見る
- **検証**: 自動 Running_roots_are_cleared_between_plays
