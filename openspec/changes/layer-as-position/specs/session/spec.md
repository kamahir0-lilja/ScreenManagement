## MODIFIED Requirements

### Requirement: 覆われている Session は操作できない

上に Session が呼ばれている間、背後の Session への操作（Screen を出す、Screen を閉じる、Session を呼ぶ）は、例外にならなければならない（MUST）。次の段を読むだけなら、何も変わらないので、できる。背後の Session の中身が先に終わった場合は、上の Session が閉じるまで、閉じるのを待たなければならない（MUST）。

#### Scenario: 覆われている Session を操作する

- **WHEN** 上に Session が呼ばれている間に、背後の Session で、次の段を読む、Screen を出す、Screen を閉じる、Session を呼ぶ
- **THEN** 次の段は読める。ほかは、どれも例外になり、背後の Session に出ている Screen は変わらない
- **検証**: 自動 Covered_session_rejects_operations

#### Scenario: 覆われている Session の中身が先に終わる

- **WHEN** 上に Session を呼んだまま、背後の Session の中身が終わる
- **THEN** 上の Session が開いている間は、背後の Session は閉じない。上が閉じた後に、背後だった Session が閉じて結果が届く
- **検証**: 自動 Covered_session_finishes_after_upper_closes

### Requirement: Session のシーンの Canvas は、その Session のどの Screen よりも奥に描かれる

Session のシーンに元からある Canvas は、その Session が出したどの Screen よりも奥に描かれなければならない（MUST）。共通の背景は、シーンに置くだけで、Screen の奥に出せる。（要件: C6）

#### Scenario: Canvas のあるシーンを持つ Session が、Screen を出す

- **WHEN** Canvas を置いたシーンを宣言した Session が、シーンの次の段に、Canvas を持つプレハブの Screen を出す
- **THEN** シーンの Canvas は、Screen の Canvas より奥に描かれる
- **検証**: 自動 Scene_canvases_are_drawn_behind_all_screens

#### Scenario: シーンに、置ける数を超える Canvas がある

- **WHEN** `sortingOrder` を付け直す Canvas を101個置いたシーンを宣言した Session を呼ぶ
- **THEN** 例外になり、Session はスタックに入らず、読み込んだシーンはアンロードされる
- **検証**: 自動 Too_many_canvases_in_scene_fails_the_call
