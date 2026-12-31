# Spec Delta

## ADDED Requirements

### Requirement: Screen が持てるのは、プレハブ

Screen が持てる Unity の側の物は、プレハブ1つでなければならない（MUST）。プレハブのキーは、Screen の型に宣言する。宣言しない Screen は、プレハブを持たない。基盤は、プレハブから、所属する Session のシーンに、直接生成する。生成してから移すことはしない。（要件: C3）

#### Scenario: プレハブを持つ Screen を出す

- **WHEN** プレハブを持つ Screen を、Session の Layer に出す
- **THEN** 生成された物は、所属する Session のシーンにいる。生成された物の部品が最初に動く時点で、もうそのシーンにいる
- **検証**: 自動 Prefab_is_instantiated_into_session_scene

#### Scenario: プレハブのキーを型に宣言した Screen を、単独で呼ぶ

- **WHEN** プレハブのキーを型に宣言した Screen を、単独で呼んで、閉じる
- **THEN** 宣言したキーのプレハブから生成される。アセットの読み込みと解放は、1回ずつ行われる
- **検証**: 自動 Prefab_asset_is_loaded_and_released_once_per_screen

#### Scenario: Screen を入れ替える

- **WHEN** プレハブを持つ Screen が載っている Layer に、別の Screen を出す
- **THEN** 出ていった Screen の、プレハブから生成した物は、破棄される。Session のシーンに残るのは、今出ている Screen の物だけ
- **検証**: 自動 Closed_screen_instance_is_destroyed

### Requirement: Screen と Session は、部品を型で受け取る

Screen は、プレハブから生成した物の中から、Session は、自分のシーンの中から、部品を型で指定して受け取れなければならない（MUST）。子も、非アクティブな物も探す。見つからないとき、探す先が無いとき（生成する前、降ろされた後）は、例外にする。Session は、Screen のプレハブから生成した物の中は、探さない。基盤は、受け取る部品の型も、ロジックの置き場も定めない。（要件: C3、C4）

#### Scenario: 種類の違う部品を受け取る

- **WHEN** Unity の部品と自作の部品を持つプレハブの Screen を出し、閉じる
- **THEN** 出ている間は、両方の部品を、自分のプレハブから生成した物の中から受け取れる。生成する前と、閉じた後は、例外になる
- **検証**: 自動 Screen_receives_parts_of_any_type

#### Scenario: Screen が、プレハブに無い部品を受け取ろうとする

- **WHEN** 出ている Screen が、プレハブに無い型の部品を受け取ろうとする
- **THEN** 例外になり、何が見つからなかったかが伝わる
- **検証**: 自動 Require_throws_when_part_is_missing

#### Scenario: Session が、シーンの中の部品を受け取る

- **WHEN** シーンの中の、非アクティブな子に部品を持つ Session が、同じ型の部品をプレハブに持つ Screen を出して、その型の部品を受け取る
- **THEN** シーンの中の部品が返る。Screen のプレハブから生成した物の部品は、返らない。シーンが無くなった後は、例外になる
- **検証**: 自動 Session_receives_parts_from_its_scene_but_not_from_screen_prefabs

#### Scenario: Session が、シーンに無い部品を受け取ろうとする

- **WHEN** 空のシーンを持つ Session が、Screen のプレハブにしか無い型の部品を受け取ろうとする
- **THEN** 例外になり、何が見つからなかったかが伝わる
- **検証**: 自動 Session_require_throws_when_part_is_missing

#### Scenario: Session が、閉じたばかりの Screen と同じ型の部品を受け取ろうとする

- **WHEN** 空のシーンを持つ Session が、Screen を閉じた直後（生成した物の破棄が済む前）に、その Screen のプレハブにしか無い型の部品を受け取ろうとする
- **THEN** 例外になる。破棄を待っている物の部品は、返らない
- **検証**: 自動 Session_does_not_receive_parts_of_screen_just_closed

### Requirement: シーンとプレハブの読み込みを囲める

Screen は、プレハブから生成する直前に呼ばれ、生成が終わったときに片付けられる処理を、差し込めなければならない（MUST）。Session は、シーンができる直前に呼ばれ、シーンができたときに片付けられる処理を、差し込めなければならない（MUST）。作り直されるたびに呼ばれる。DI ライブラリのスコープを、Session の中で親子にするために使える。（要件: C5）

#### Scenario: 生成を囲む処理を差し込む

- **WHEN** 生成を囲む処理を持つ Screen を出す
- **THEN** 処理は生成する前に呼ばれ、返した物は生成した後に片付けられる。その後に、生成した直後の通知が届く
- **検証**: 自動 View_loading_hook_wraps_the_load

#### Scenario: シーンの読み込みを囲む処理を差し込む

- **WHEN** シーンの読み込みを囲む処理を持つ Session を呼ぶ
- **THEN** 処理はシーンができる前に呼ばれ、返した物はシーンができた後に片付けられる。その後に、シーンができた直後の通知が届く
- **検証**: 自動 Session_scene_is_unloaded_when_session_closes

#### Scenario: 生成を囲む処理の片付けが、失敗する

- **WHEN** 生成を囲む処理が返した物の片付けが、例外を投げる
- **THEN** 出す操作は失敗する。生成した物は残らず、握ったアセットは手放され、生成した直後の通知は届かない。失敗した直後に Session が同じ型の部品を受け取ろうとしても、破棄を待っている物の部品は返らない
- **検証**: 自動 Loading_scope_dispose_failure_destroys_the_instance

#### Scenario: DI ライブラリのスコープを、奥の Layer と手前の Layer で親子にする

- **WHEN** プレハブに DI のスコープを置いた Screen を、奥の Layer と手前の Layer に出す。手前の Screen は、生成を囲む処理で、奥のスコープを親に指定する。その後、上に下を降ろす Session を呼んで戻る
- **THEN** 手前のスコープは奥のスコープの子になり、奥に登録した物を解決できる。戻った後は、作り直した手前が、作り直した奥から解決できる
- **検証**: 自動 Scope_in_front_layer_becomes_child_of_scope_in_back_layer

#### Scenario: DI ライブラリのスコープを、Session のシーンと、Screen のプレハブで親子にする

- **WHEN** シーンに DI のスコープを置いた Session が、プレハブに DI のスコープを置いた Screen を出す。Screen は、生成を囲む処理で、シーンのスコープを親に指定する。その後、上に下を降ろす Session を呼んで戻る
- **THEN** Screen のスコープは、シーンのスコープの子になり、シーンに登録した物を解決できる。戻った後は、作り直した Screen が、作り直したシーンのスコープから解決できる
- **検証**: 自動 Scope_in_screen_prefab_becomes_child_of_scope_in_session_scene

### Requirement: プレハブのアセットは、握りの数で読み込み、解放する

基盤は、プレハブのアセットを、キーごとの握りの数で管理しなければならない（MUST）。最初の握りで読み込み、最後の握りが手放されたら、読み込み口に解放を頼む。同じキーを同時に握ろうとしても、読み込みは1回にまとめる。読み込みの途中で握りが全部手放されたら、読み込みが終わってから、解放を頼む。読み込み口への解放は、読み込みに成功したキーにだけ、1回の読み込みにつき1回頼む。

#### Scenario: 読み込みの途中に、同じキーをもう一度握る

- **WHEN** あるキーの読み込みが終わらないうちに、先読みと、Screen を出す操作が、同じキーを握る
- **THEN** 読み込み口への読み込みは、1回だけ頼まれる。読み込みが終わるまで、生成には進まない。握りが全部手放されたら、解放は1回だけ頼まれる
- **検証**: 自動 Same_prefab_key_is_loaded_once_while_loading

#### Scenario: 読み込みの途中に、握りを手放す

- **WHEN** あるキーを先読みし、読み込みが終わる前に、握りを手放す
- **THEN** 手放した時点では、読み込み口に解放を頼まない。読み込みが終わった後に、1回だけ頼む
- **検証**: 自動 Prefab_released_while_loading_is_unloaded_after_load

#### Scenario: 出す操作の、覆う演出が失敗する

- **WHEN** 覆う演出を渡して Screen を出し、演出が例外を投げる
- **THEN** 出そうとした Screen は破棄され、先に握ったアセットは手放される
- **検証**: 自動 Failed_cover_releases_acquired_assets

#### Scenario: 入れ替えの、覆う演出が失敗する

- **WHEN** Screen が載っている Layer に、覆う演出を渡して別の Screen を出し、演出が例外を投げる
- **THEN** 載っていた Screen には、退場、降ろす直前の通知、破棄の順に届き、Layer には何も載っていない。出そうとした Screen も破棄される
- **検証**: 自動 Failed_cover_closes_the_screen_being_replaced

#### Scenario: アセットの読み込みを待つ間に、別のスレッドでキャンセルする

- **WHEN** Screen を出す操作が、アセットの読み込みを待っている間に、別のスレッドで Session のトークンをキャンセルする
- **THEN** 出そうとした Screen の片付けは、メインスレッドで行われる
- **検証**: 自動 Show_canceled_from_another_thread_cleans_up_on_main_thread

### Requirement: プレハブのアセットを、先に読んでおける

Session は、Screen のプレハブのアセットを、出す前に読んでおけなければならない（MUST）。先読みは、アセットを握るだけで、生成はしない。握りは、返された物を破棄するか、先読みした Session が閉じると、手放される。先読みの失敗は、例外にせず、ログに出す。先読みをしてもしなくても、Screen を出す手順は変わらない。先読みする相手は、Screen の型、キー、使うプレハブを型に宣言した Session、のどれかで指定できる。

#### Scenario: Screen の型を指定して、先読みする

- **WHEN** Session が、プレハブのキーを型に宣言した Screen を、型を指定して先読みし、その Screen を出して、閉じる
- **THEN** 先読みの時点で、アセットが1回読み込まれ、何も生成されない。出すときに、読み込み直さない。Screen を閉じても、先読みの握りが残っている間は、解放されない
- **検証**: 自動 Preload_by_type_loads_asset_without_instantiating

#### Scenario: 先読みした Session が閉じる

- **WHEN** キーを指定して先読みした Session が、閉じる
- **THEN** 先読みしたアセットは、解放される
- **検証**: 自動 Preloaded_prefab_is_released_when_session_closes

#### Scenario: 先読みの握りを、破棄する

- **WHEN** 先読みで返された物を、2回破棄し、その後 Session が閉じる
- **THEN** アセットの解放は、1回だけ頼まれる
- **検証**: 自動 Disposing_preload_releases_the_asset

#### Scenario: 先読みに失敗する

- **WHEN** 読み込めないキーを先読みし、その後、同じキーの Screen を出す
- **THEN** 先読みの失敗は、ログに出るだけで、Session は続く。出すときに、もう一度読み込みを試し、そこで原因が届く
- **検証**: 自動 Preload_failure_is_logged_and_show_reports_the_error

#### Scenario: Session の型を指定して、先読みする

- **WHEN** 使うプレハブを型に宣言した Session を、型を指定して先読みし、返された物を破棄する
- **THEN** 宣言された Screen のプレハブと、宣言されたキーが、1回ずつ読み込まれる。破棄すると、どちらも解放される
- **検証**: 自動 Preload_session_loads_what_the_session_declares

## REMOVED Requirements

### Requirement: Screen は、ビューの部品を型で受け取る

**Reason**: 属性による注入をやめ、型を指定して受け取る形にした。Session もシーンの中から受け取れるようにしたので、「Screen と Session は、部品を型で受け取る」に置き換えた。

### Requirement: ビューの読み込みを囲める

**Reason**: Screen はプレハブ、Session はシーンを持つ形にしたので、「シーンとプレハブの読み込みを囲める」に置き換えた。
