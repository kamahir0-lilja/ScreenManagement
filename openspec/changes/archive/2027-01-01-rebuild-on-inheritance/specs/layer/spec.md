## ADDED Requirements

### Requirement: DI のスコープを、生成した直後のフックで組み立てられる

DI ライブラリのスコープは、シーンを用意した直後と、インスタンスを生成した直後のフックの中で、親を指定して組み立てられなければならない（MUST）。シーンが先に用意され、奥の Layer から生成されるので、再生成の後も親子の順が守られる。（要件: C5）

#### Scenario: DI ライブラリのスコープを、奥の Layer と手前の Layer で親子にする

- **WHEN** プレハブに DI のスコープを置いた Screen を、奥の Layer と手前の Layer に出す。手前の Screen は、生成した直後のフックで、奥のスコープを親に指定して組み立てる。その後、背後をアンロードする Session を呼んで戻る
- **THEN** 手前のスコープは奥のスコープの子になり、奥に登録した物を解決できる。戻った後は、再生成した手前が、再生成した奥から解決できる
- **検証**: 自動 Scope_in_front_layer_becomes_child_of_scope_in_back_layer

#### Scenario: DI ライブラリのスコープを、Session のシーンと、Screen のプレハブで親子にする

- **WHEN** シーンに DI のスコープを置いた Session が、プレハブに DI のスコープを置いた Screen を出す。Screen は、生成した直後のフックで、シーンのスコープを親に指定して組み立てる。その後、背後をアンロードする Session を呼んで戻る
- **THEN** Screen のスコープは、シーンのスコープの子になり、シーンに登録した物を解決できる。戻った後は、再生成した Screen が、再生成したシーンのスコープから解決できる
- **検証**: 自動 Scope_in_screen_prefab_becomes_child_of_scope_in_session_scene

#### Scenario: 生成した直後のフックが、失敗する

- **WHEN** Screen の、インスタンスを生成した直後のフックが例外を投げる
- **THEN** 出す操作は失敗する。インスタンスは残らず、読み込んだアセットは手放される。失敗した直後に Session が同じ型のコンポーネントを探しても、破棄を待っている物からは返らない
- **検証**: 自動 Instantiated_hook_failure_destroys_the_instance

## MODIFIED Requirements

### Requirement: Screen のライフサイクルは、決まった順で届く

Screen には、初期化、ビューを読み込んだ直後、入場、退場、ビューを降ろす直前、破棄が、この順で届かなければならない（MUST）。ビューを持たない Screen には、ビューについての通知は届かない。

#### Scenario: Screen を出して、閉じる

- **WHEN** ビューを持つ Screen を出し、結果を返して閉じる
- **THEN** 初期化、読み込んだ直後、入場、退場、降ろす直前、破棄が、この順で1回ずつ届く
- **検証**: 自動 Screen_lifecycle_runs_in_order

#### Scenario: ビューを持たない Screen を出す

- **WHEN** ビューを持たない Screen を出し、結果を返して閉じる
- **THEN** 初期化、入場、退場、破棄だけが届く
- **検証**: 自動 Screen_without_view_can_be_shown

### Requirement: Screen を動かせるのは、Session を書く人だけ

Screen を出す、入れ替える、閉じる操作と、Layer を足す操作は、Session の中からだけ行えなければならない（MUST）。Layer を読めるだけの外の仕組みや、Screen からは、Layer の Screen を動かせない。Session が動かせるのは、自分が足した Layer だけである。

#### Scenario: 別の Session の Layer を動かそうとする

- **WHEN** 上に呼ばれた Session が、下の Session の Layer を、閉じる、出す、出して待つ、のそれぞれに渡す
- **THEN** どれも例外になり、下の Session の Screen は載ったままで、渡した Screen は初期化されない
- **検証**: 自動 Layer_of_other_session_is_rejected

#### Scenario: 覆われている Session が、上の Session の Layer を閉じようとする

- **WHEN** 上に Session を呼んだ下の Session が、上の Session の Layer を「閉じる」に渡す
- **THEN** 例外になり、上の Session の Screen は載ったままで、破棄されない
- **検証**: 自動 Covered_session_cannot_close_layer_of_upper_session

#### Scenario: 公開されている操作を調べる

- **WHEN** 公開の型の、待つメソッドと、Layer を足すメソッドを調べる
- **THEN** ルートの入口と、差し替える物（演出、読み込み方）と、Screen の結果を待つメソッドのほかは、外から呼べない
- **検証**: 自動 Screens_can_be_operated_only_from_inside

### Requirement: Screen が持てるのは、プレハブ1つ

Screen が持てる Unity の側の物は、プレハブ1つでなければならない（MUST）。プレハブのキーは、Screen が、引数から決めて返す（`GetPrefabKey`）。返さない Screen は、プレハブを持たない。キーを決めるのは、最初に出すときの1回だけ。基盤は、プレハブから、所属する Session のシーンに、直接生成する。生成してから移すことはしない。（要件: C3）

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

## REMOVED Requirements

### Requirement: シーンとプレハブの読み込みを囲める

**Reason**: 要るのは、VContainer を自動で組み立てる使い方だけだった。生成した直後のフックで、手動で組み立てれば足りる。

**Migration**: スコープの `autoRun` を切り、`OnPrefabInstantiated` か `OnSceneLoaded` で、`parentReference.Object` を入れて `Build()` を呼ぶ。
