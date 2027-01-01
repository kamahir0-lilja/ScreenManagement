## REMOVED Requirements

### Requirement: プレハブのアセットは、参照の数で読み込み、解放する

**Reason**: 基盤が参照を数えるのをやめた。「Screen と先読みは、それぞれプレハブを読み込み、自分の分を解放する」と、「Screen を出す途中のキャンセルは、ローダーの終わりを待って、片付ける」に置き換える。

**Migration**: 使われている数を数えない仕組みで読む独自のローダーは、自分で数える。

## MODIFIED Requirements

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

## ADDED Requirements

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

既定の Resources のローダーは、読み込んだプレハブを弱い参照で覚え、使われている物をもう一度頼まれたら、待たずに返さなければならない（MUST）。覚えていても、使われなくなったアセットのアンロードを妨げない。アンロードされた物は返さず、読み込み直す。プレイヤーでは、先読みで持っているプレハブも、`Resources.UnloadUnusedAssets()` で消えることがある。そのときも、出すときに読み込み直す。（合意: remove-prefab-refcount）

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
