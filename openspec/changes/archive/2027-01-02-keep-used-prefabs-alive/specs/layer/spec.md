## ADDED Requirements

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

## MODIFIED Requirements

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
