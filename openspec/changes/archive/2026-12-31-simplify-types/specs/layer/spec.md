## ADDED Requirements

### Requirement: Screen が持てるのは、プレハブ1つ

Screen が持てる Unity の側の物は、プレハブ1つでなければならない（MUST）。プレハブのキーは、Screen が、キーのプロパティ（`PrefabKey`）を上書きして返す。上書きしない Screen は、プレハブを持たない。キーは、最初に出すときに、1回だけ読む。基盤は、プレハブから、所属する Session のシーンに、直接生成する。生成してから移すことはしない。（要件: C3）

#### Scenario: プレハブを持つ Screen を出す

- **WHEN** プレハブを持つ Screen を、Session の Layer に出す
- **THEN** 生成された物は、所属する Session のシーンにいる。生成された物の部品が最初に動く時点で、もうそのシーンにいる
- **検証**: 自動 Prefab_is_instantiated_into_session_scene

#### Scenario: プレハブのキーを返す Screen を、単独で呼ぶ

- **WHEN** プレハブのキーを返す Screen を、単独で呼んで、閉じる
- **THEN** 返したキーのプレハブから生成される。アセットの読み込みと解放は、1回ずつ行われる
- **検証**: 自動 Prefab_asset_is_loaded_and_released_once_per_screen

#### Scenario: Screen を入れ替える

- **WHEN** プレハブを持つ Screen が載っている Layer に、別の Screen を出す
- **THEN** 出ていった Screen の、プレハブから生成した物は、破棄される。Session のシーンに残るのは、今出ている Screen の物だけ
- **検証**: 自動 Closed_screen_instance_is_destroyed

### Requirement: プレハブのアセットは、参照の数で読み込み、解放する

基盤は、プレハブのアセットを、キーごとの参照の数で管理しなければならない（MUST）。最初の参照で読み込み、最後の参照が手放されたら、読み込み口に解放を頼む。同じキーを同時に参照しようとしても、読み込みは1回にまとめる。読み込みの途中で参照が全部手放されたら、読み込みが終わってから、解放を頼む。読み込み口への解放は、読み込みに成功したキーにだけ、1回の読み込みにつき1回頼む。

#### Scenario: 読み込みの途中に、同じキーをもう一度参照する

- **WHEN** あるキーの読み込みが終わらないうちに、先読みと、Screen を出す操作が、同じキーを参照する
- **THEN** 読み込み口への読み込みは、1回だけ頼まれる。読み込みが終わるまで、生成には進まない。参照が全部手放されたら、解放は1回だけ頼まれる
- **検証**: 自動 Same_prefab_key_is_loaded_once_while_loading

#### Scenario: 読み込みの途中に、参照を手放す

- **WHEN** あるキーを先読みし、読み込みが終わる前に、参照を手放す
- **THEN** 手放した時点では、読み込み口に解放を頼まない。読み込みが終わった後に、1回だけ頼む
- **検証**: 自動 Prefab_released_while_loading_is_unloaded_after_load

#### Scenario: 読み込みの途中に、参照を全部手放してから、もう一度参照する

- **WHEN** あるキーを先読みし、読み込みが終わる前に参照を手放し、読み込みが終わらないうちに、同じキーをもう一度先読みする
- **THEN** 読み込み口への読み込みは、1回だけ頼まれる。読み込みが終わっても、参照が残っている間は、解放を頼まない。参照を手放したら、1回だけ頼む
- **検証**: 自動 Prefab_reacquired_while_loading_joins_the_same_load

#### Scenario: 出す操作の、覆う演出が失敗する

- **WHEN** 覆う演出を渡して Screen を出し、演出が例外を投げる
- **THEN** 出そうとした Screen は破棄され、先に読んだアセットへの参照は手放される
- **検証**: 自動 Failed_cover_releases_acquired_assets

#### Scenario: 入れ替えの、覆う演出が失敗する

- **WHEN** Screen が載っている Layer に、覆う演出を渡して別の Screen を出し、演出が例外を投げる
- **THEN** 載っていた Screen には、退場、降ろす直前の通知、破棄の順に届き、Layer には何も載っていない。出そうとした Screen も破棄される
- **検証**: 自動 Failed_cover_closes_the_screen_being_replaced

#### Scenario: アセットの読み込みを待つ間に、別のスレッドでキャンセルする

- **WHEN** Screen を出す操作が、アセットの読み込みを待っている間に、別のスレッドで Session のトークンをキャンセルする
- **THEN** 出そうとした Screen の片付けは、メインスレッドで行われる
- **検証**: 自動 Show_canceled_from_another_thread_cleans_up_on_main_thread

### Requirement: プレハブのアセットを、キーで先に読んでおける

Session は、プレハブのアセットを、出す前に読んでおけなければならない（MUST）。先読みは、キーを並べて頼む。アセットを読み込んで持っておくだけで、生成はしない。読んだアセットは、返された物を破棄するか、先読みした Session が閉じると、手放される。先読みの失敗は、例外にせず、ログに出す。先読みをしてもしなくても、Screen を出す手順は変わらない。何を先に読むかを、どこに並べておくかは、利用する側が決める。基盤は、型から先読みする口を持たない。

#### Scenario: キーを指定して先読みし、その Screen を出す

- **WHEN** Session が、Screen のプレハブのキーを指定して先読みし、その Screen を出して、閉じる
- **THEN** 先読みの時点で、アセットが1回読み込まれ、何も生成されない。出すときに、読み込み直さない。Screen を閉じても、先読みした物が残っている間は、解放されない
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

### Requirement: 読み込み口は、読み込み1回につき、解放する物を返す

プレハブの読み込み口（`IPrefabProvider`）は、読み込んだプレハブと、その読み込みの分を解放する物を、組で返さなければならない（MUST）。解放が要らない読み込み口は、解放する物を返さなくてよい。読み込み口は、参照を数えない。基盤が、キーごとに、返された物を1つ持ち、最後の利用者が手放したときに、1回だけ破棄する。同梱の Addressables の読み込み口は、読み込み1回につき Addressables のハンドルを1つ持ち、返した物が破棄されたとき、読み込めなかったとき、待つのをやめたときに、そのハンドルを解放する。（要件: C7）

#### Scenario: 解放する物を返さない読み込み口

- **WHEN** 解放する物を返さない読み込み口で、Screen を出して閉じ、同じキーの別の Screen を出す
- **THEN** どちらも出せる。最後の1つが手放した後は、読み込み直す
- **検証**: 自動 Provider_without_release_works

#### Scenario: Addressables の読み込み口で、読み込んで、返された物を破棄する

- **WHEN** Addressables の読み込み口でプレハブを読み込み、返された物を2回破棄する
- **THEN** 読み込むと、Addressables の参照が1つ増える。1回目の破棄で、元の数に戻る。2回目の破棄では、変わらない
- **検証**: 自動 Load_holds_one_handle_and_release_gives_it_back_once

#### Scenario: Addressables の読み込み口で、同じキーを2回読み込む

- **WHEN** Addressables の読み込み口で、同じキーを2回読み込み、返された物を1つずつ破棄する
- **THEN** 読み込むたびに、Addressables の参照が1つ増える。破棄するたびに、1つ減り、最後は元の数に戻る
- **検証**: 自動 Each_load_holds_its_own_handle

#### Scenario: Addressables の読み込みを、待つのをやめる

- **WHEN** Addressables の読み込み口で読み込みを始め、終わる前にキャンセルする
- **THEN** 読み込みはキャンセルの例外になる。読み込みそのものが終わった後に、ハンドルは残っていない
- **検証**: 自動 Canceled_load_does_not_leave_a_handle

#### Scenario: Addressables の読み込み口で、無いキーを読み込む

- **WHEN** Addressables の読み込み口で、登録されていないキーを読み込む
- **THEN** 例外になる
- **検証**: 自動 Unknown_key_fails

#### Scenario: Addressables の読み込み口を使って、同じキーの Screen を2つ出す

- **WHEN** Addressables の読み込み口を渡したコンテキストで、同じキーの Screen を2つの Layer に出し、1つずつ閉じる
- **THEN** 出している間、Addressables の参照は1つだけ増えている。1つ閉じても、変わらない。最後の1つを閉じると、元の数に戻る
- **検証**: 自動 Screen_holds_the_asset_only_while_shown

## MODIFIED Requirements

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
- **THEN** 出す操作は失敗する。生成した物は残らず、読んだアセットは手放され、生成した直後の通知は届かない。失敗した直後に Session が同じ型の部品を受け取ろうとしても、破棄を待っている物の部品は返らない
- **検証**: 自動 Loading_scope_dispose_failure_destroys_the_instance

#### Scenario: DI ライブラリのスコープを、奥の Layer と手前の Layer で親子にする

- **WHEN** プレハブに DI のスコープを置いた Screen を、奥の Layer と手前の Layer に出す。手前の Screen は、生成を囲む処理で、奥のスコープを親に指定する。その後、上に下を降ろす Session を呼んで戻る
- **THEN** 手前のスコープは奥のスコープの子になり、奥に登録した物を解決できる。戻った後は、作り直した手前が、作り直した奥から解決できる
- **検証**: 自動 Scope_in_front_layer_becomes_child_of_scope_in_back_layer

#### Scenario: DI ライブラリのスコープを、Session のシーンと、Screen のプレハブで親子にする

- **WHEN** シーンに DI のスコープを置いた Session が、プレハブに DI のスコープを置いた Screen を出す。Screen は、生成を囲む処理で、シーンのスコープを親に指定する。その後、上に下を降ろす Session を呼んで戻る
- **THEN** Screen のスコープは、シーンのスコープの子になり、シーンに登録した物を解決できる。戻った後は、作り直した Screen が、作り直したシーンのスコープから解決できる
- **検証**: 自動 Scope_in_screen_prefab_becomes_child_of_scope_in_session_scene

## REMOVED Requirements

### Requirement: Screen が持てるのは、プレハブ

**Reason**: 言葉を、キャッシュと参照にそろえた。型に宣言する口（`IPrefabScreen` など）と、型から先読みする口を無くした。

**Migration**: 同じ中身の項目を、新しい名前で足してある。

### Requirement: プレハブのアセットは、握りの数で読み込み、解放する

**Reason**: 言葉を、キャッシュと参照にそろえた。型に宣言する口（`IPrefabScreen` など）と、型から先読みする口を無くした。

**Migration**: 同じ中身の項目を、新しい名前で足してある。

### Requirement: プレハブのアセットを、先に読んでおける

**Reason**: 言葉を、キャッシュと参照にそろえた。型に宣言する口（`IPrefabScreen` など）と、型から先読みする口を無くした。

**Migration**: 同じ中身の項目を、新しい名前で足してある。

### Requirement: 読み込み口は、読み込み1回につき、解放する握りを1つ返す

**Reason**: 言葉を、キャッシュと参照にそろえた。型に宣言する口（`IPrefabScreen` など）と、型から先読みする口を無くした。

**Migration**: 同じ中身の項目を、新しい名前で足してある。

