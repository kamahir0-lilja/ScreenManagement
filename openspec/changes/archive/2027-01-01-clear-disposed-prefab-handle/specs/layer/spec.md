## ADDED Requirements

### Requirement: 破棄した `PrefabHandle` は、プレハブを持たない

`PrefabHandle` を破棄したら、その `Prefab` は null にならなければならない（MUST）。ローダーが、破棄済みの `PrefabHandle` をもう一度返したら、読み込めなかったとして扱う。（合意: clear-disposed-prefab-handle）

#### Scenario: ローダーが、破棄済みの `PrefabHandle` をもう一度返す

- **WHEN** いつも同じ `PrefabHandle` を返すローダーで、Screen を出して閉じ、同じキーの別の Screen を出す
- **THEN** 1回目は出せて、閉じると解放される。2回目は、キーのプレハブを読み込めなかったという例外になり、プレハブのインスタンスは作られない。解放は1回だけで、キーへの参照は残らない
- **検証**: 自動 Loader_reusing_a_disposed_handle_fails_the_show
