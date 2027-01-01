## RENAMED Requirements

- FROM: `### Requirement: Session のシーンの Canvas は、全部の Layer より奥に描かれる`
- TO: `### Requirement: Session のシーンの Canvas は、その Session のどの Screen よりも奥に描かれる`

## MODIFIED Requirements

### Requirement: Session のシーンの Canvas は、その Session のどの Screen よりも奥に描かれる

Session のシーンに元からある Canvas は、その Session が足したどの Layer の Screen よりも奥に描かれなければならない（MUST）。共通の背景は、シーンに置くだけで、Screen の奥に出せる。（要件: C6）

#### Scenario: Canvas のあるシーンを持つ Session が、Screen を出す

- **WHEN** Canvas を置いたシーンを宣言した Session が、足した中で一番奥の Layer に、Canvas を持つプレハブの Screen を出す
- **THEN** シーンの Canvas は、Screen の Canvas より奥に描かれる
- **検証**: 自動 Scene_canvases_are_drawn_behind_all_screens

#### Scenario: シーンに、置ける数を超える Canvas がある

- **WHEN** `sortingOrder` を付け直す Canvas を101個置いたシーンを宣言した Session を呼ぶ
- **THEN** 例外になり、Session はスタックに入らず、読み込んだシーンはアンロードされる
- **検証**: 自動 Too_many_canvases_in_scene_fails_the_call
