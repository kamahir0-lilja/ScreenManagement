## ADDED Requirements

### Requirement: ローダーは、読み込み1回につき、`PrefabHandle` を1つ返す

プレハブのローダー（`IPrefabLoader`）は、読み込み1回につき、`PrefabHandle` を1つ返さなければならない（MUST）。`PrefabHandle` は、読み込んだプレハブを持ち、破棄すると、その読み込みの分を解放する。解放が要らないローダーは、解放する処理を渡さずに作る。（要件: C7、合意: prefab-handle）

#### Scenario: 解放が要らないローダー

- **WHEN** 解放する処理を渡さずに `PrefabHandle` を返すローダーで、Screen を出して閉じ、同じキーの別の Screen を出す
- **THEN** どちらも出せる。最後の1つが手放した後は、読み込み直す
- **検証**: 自動 Loader_without_release_works

### Requirement: `PrefabHandle` は、基盤が破棄する

ローダーは、参照を数えない。基盤が、キーごとに `PrefabHandle` を1つ持ち、最後の参照が手放されたときに破棄しなければならない（MUST）。`PrefabHandle` を何度破棄しても、解放は1回だけ行う。ローダーが null か、プレハブの無い `PrefabHandle` を返したら、読み込めなかったとして扱う。（要件: C7）

#### Scenario: 2回破棄する

- **WHEN** 解放する処理を渡して作った `PrefabHandle` を、2回破棄する
- **THEN** 渡した処理は、1回だけ呼ばれる
- **検証**: 自動 Prefab_handle_releases_only_once

#### Scenario: ローダーが、プレハブを返さない

- **WHEN** ローダーが、null か、プレハブの無い `PrefabHandle` を返すキーで、Screen を出す
- **THEN** どちらも、キーのプレハブを読み込めなかったという例外になる。返された `PrefabHandle` は破棄され、キーへの参照は残らない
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

#### Scenario: Addressables のローダーで、無いキーを読み込む

- **WHEN** Addressables のローダーで、登録されていないキーを読み込む
- **THEN** 例外になる
- **検証**: 自動 Unknown_key_fails

#### Scenario: Addressables のローダーを使って、同じキーの Screen を2つ出す

- **WHEN** Addressables のローダーを渡したコンテキストで、同じキーの Screen を2つの Layer に出し、1つずつ閉じる
- **THEN** 出している間、Addressables の参照は1つだけ増えている。1つ閉じても、変わらない。最後の1つを閉じると、元の数に戻る
- **検証**: 自動 Screen_holds_the_asset_only_while_shown

## MODIFIED Requirements

### Requirement: プレハブのアセットは、参照の数で読み込み、解放する

基盤は、プレハブのアセットを、キーごとの参照の数で管理しなければならない（MUST）。最初の参照で読み込み、最後の参照が手放されたら、ローダーが返した `PrefabHandle` を破棄して、解放を頼む。同じキーを同時に参照しようとしても、読み込みは1回にまとめる。読み込みの途中で参照が全部手放されたら、読み込みが終わってから、解放を頼む。解放は、ローダーが `PrefabHandle` を返した読み込みにつき、1回だけ頼む。ローダーが例外を投げた読み込みでは、頼まない。

#### Scenario: 読み込みの途中に、同じキーをもう一度参照する

- **WHEN** あるキーの読み込みが終わらないうちに、先読みと、Screen を出す操作が、同じキーを参照する
- **THEN** ローダーへの読み込みは、1回だけ頼まれる。読み込みが終わるまで、生成には進まない。参照が全部手放されたら、解放は1回だけ頼まれる
- **検証**: 自動 Same_prefab_key_is_loaded_once_while_loading

#### Scenario: 読み込みの途中に、参照を手放す

- **WHEN** あるキーを先読みし、読み込みが終わる前に、参照を手放す
- **THEN** 手放した時点では、ローダーに解放を頼まない。読み込みが終わった後に、1回だけ頼む
- **検証**: 自動 Prefab_released_while_loading_is_unloaded_after_load

#### Scenario: 読み込みの途中に、参照を全部手放してから、もう一度参照する

- **WHEN** あるキーを先読みし、読み込みが終わる前に参照を手放し、読み込みが終わらないうちに、同じキーをもう一度先読みする
- **THEN** ローダーへの読み込みは、1回だけ頼まれる。読み込みが終わっても、参照が残っている間は、解放を頼まない。参照を手放したら、1回だけ頼む
- **検証**: 自動 Prefab_reacquired_while_loading_joins_the_same_load

#### Scenario: 出す操作の、覆う演出が失敗する

- **WHEN** 画面を隠す演出を渡して Screen を出し、演出が例外を投げる
- **THEN** 出そうとした Screen は破棄され、先に読んだアセットへの参照は手放される
- **検証**: 自動 Failed_cover_releases_acquired_assets

#### Scenario: 入れ替えの、覆う演出が失敗する

- **WHEN** Screen が載っている Layer に、画面を隠す演出を渡して別の Screen を出し、演出が例外を投げる
- **THEN** 載っていた Screen には、退場、アンロードする直前の通知、破棄の順に届き、Layer には何も載っていない。出そうとした Screen も破棄される
- **検証**: 自動 Failed_cover_closes_the_screen_being_replaced

#### Scenario: アセットの読み込みを待つ間に、別のスレッドでキャンセルする

- **WHEN** Screen を出す操作が、アセットの読み込みを待っている間に、別のスレッドで Session のトークンをキャンセルする
- **THEN** 出そうとした Screen の片付けは、メインスレッドで行われる
- **検証**: 自動 Show_canceled_from_another_thread_cleans_up_on_main_thread

## REMOVED Requirements

### Requirement: ローダーは、読み込み1回につき、解放する物を返す

**Reason**: 返す物が、プレハブと解放する物の組から、それ自体を破棄できる `PrefabHandle` に変わった。合意した形と、AI が決めた細部を分けるため、3つの項目に分けた。
**Migration**: `new LoadedPrefab(prefab, release)` を、`new PrefabHandle(prefab, release.Dispose)` に変える。
