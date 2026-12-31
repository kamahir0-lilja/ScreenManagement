## ADDED Requirements

### Requirement: 描画の順は、Layer の通し番号で付ける

基盤は、Session のシーンと、足した Layer に、積まれている Session を通して、下から順に通し番号を付けなければならない（MUST）。Session のシーンが、その Session の最初の番号を使い、足した Layer が、その続きを使う。上に呼んだ Session は、下の Session が使っている番号の続きから始める。Canvas の順は「通し番号 × 100 + その中での順」にする。通し番号は 326 まで（Canvas の順の数値の上限のため）。Session ごとの Layer の数と、重ねる Session の数には、これとは別の上限を設けない。`SessionLayer` の番号は、Session の中の番号のままにする。（要件: C6）

#### Scenario: 2つの Layer を持つ Session の上に、Session を呼ぶ

- **WHEN** Session が Layer を2つ足して、それぞれに Canvas を持つ Screen を出し、その上に Screen を1つ持つ Session を呼ぶ。上を閉じた後に、Layer をもう1つ足して Screen を出す
- **THEN** 下の2つの Layer の Canvas の順は 100 からと 200 から。上の Session の Screen は 400 から（シーンが通し番号 3、Layer が 4）。上を閉じた後に足した Layer は 300 から。`SessionLayer` の番号は、0 と 1 のまま
- **検証**: 自動 Canvas_order_follows_layer_serial_across_sessions

#### Scenario: 通し番号の上限まで、Layer を足す

- **WHEN** 1つの Session に、Layer を326枚足し、最後の Layer に Screen を出す。その後、もう1枚足そうとする
- **THEN** 326枚目の Layer の Canvas の順は 32600 から。327枚目は、例外になる
- **検証**: 自動 Session_can_add_layers_up_to_the_total_limit

#### Scenario: 通し番号を使い切った状態で、Session を呼ぶ

- **WHEN** Layer を326枚足した Session の上に、Session を呼ぶ
- **THEN** 呼び出しは例外になり、呼んだ Session は積まれない
- **検証**: 自動 Session_cannot_be_called_when_no_layer_serial_is_left

## MODIFIED Requirements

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

- **WHEN** 1つのプレハブに置ける数（100）を超える Canvas を持つビューの Screen を出す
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
