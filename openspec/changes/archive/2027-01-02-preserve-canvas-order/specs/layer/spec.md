## ADDED Requirements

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

## MODIFIED Requirements

### Requirement: 出すのに失敗したら、片付けて、原因を返す

Screen を出す途中（アセットの先読み、初期化、インスタンスの生成、入場）で失敗したら、その操作で出そうとした Screen を全部片付け、先読みしたアセットを手放し、原因を出そうとした側に返さなければならない（MUST）。その操作で初めて出そうとした Screen は、破棄する。閉じるだけで残してあった Screen は、閉じた状態に戻し、破棄しない。Session は、その後も続けられる。先読みで失敗したときは、Layer に載っていた Screen は閉じずに残る。

#### Scenario: アセットの先読みで失敗する

- **WHEN** Screen が載っている Layer と空の Layer に、まとめて Screen を出し、片方の先読みは成功して、もう片方の先読みが失敗する
- **THEN** 原因がそのまま届く。出そうとした2つの Screen は破棄され、先読みしたアセットは手放される。載っていた Screen は、そのまま残る
- **検証**: 自動 Preload_failure_disposes_screens_and_releases_preloaded_assets

#### Scenario: 先読みの後、初期化で失敗する

- **WHEN** プレハブを持つ Screen を出し、先読みは成功して、初期化が例外を投げる
- **THEN** 原因がそのまま届き、Screen は破棄され、先読みしたプレハブは手放される
- **検証**: 自動 Initialize_failure_releases_preloaded_assets

#### Scenario: 残してあった Screen を、失敗する Screen とまとめて出す

- **WHEN** 閉じるだけで残してあった Screen を、先読みに失敗する Screen とまとめて出す
- **THEN** 残してあった Screen は破棄されず、もう一度出せる。失敗した Screen は破棄される
- **検証**: 自動 Kept_screen_survives_failed_batch

#### Scenario: 残してあった Screen を出した後で、まとめて出したもう1つが失敗する

- **WHEN** 閉じるだけで残してあった Screen を、プレハブを読み込めない Screen とまとめて出す
- **THEN** 残してあった Screen は、インスタンスがアンロードされて閉じた状態に戻り、破棄されない。もう一度出せる。失敗した Screen は破棄される
- **検証**: 自動 Kept_screen_survives_view_load_failure_in_batch

#### Scenario: ビューを読み込めない

- **WHEN** プレハブを読み込めない Screen を出す
- **THEN** 原因がそのまま届き、Screen は破棄され、Layer には残らない。読み込んだ直後の通知が届いていないので、アンロードする直前の通知も届かない。その Layer には、続けて別の Screen を出せる
- **検証**: 自動 View_load_failure_fails_show_and_disposes_screen

#### Scenario: 描画の順を付けられないビュー

- **WHEN** `sortingOrder` を付け直す Canvas を、上限（100個）を超えて持つプレハブの Screen を出す
- **THEN** 例外になり、Screen は破棄される。読み込んだ直後の通知が届いていないので、アンロードする直前の通知も届かない
- **検証**: 自動 Too_many_canvases_fails_show_without_view_hooks

#### Scenario: 入場が失敗する

- **WHEN** 入場が例外を投げる Screen を出す
- **THEN** 原因が届き、インスタンスが破棄され、Screen が破棄される。入場が終わっていないので、退場は届かない
- **検証**: 自動 Enter_failure_fails_show_and_closes_screen

#### Scenario: まとめて出す途中で、1つが失敗する

- **WHEN** 2つの Layer にまとめて Screen を出し、2つ目のプレハブを読み込めない
- **THEN** 原因が届き、2つとも破棄され、どちらの Layer にも残らない。入場は、どちらにも届いていない
- **検証**: 自動 Failure_in_batch_discards_all_screens_of_the_batch
