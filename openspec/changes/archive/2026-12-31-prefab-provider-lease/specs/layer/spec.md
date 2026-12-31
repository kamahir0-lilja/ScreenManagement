## ADDED Requirements

### Requirement: 読み込み口は、読み込み1回につき、解放する握りを1つ返す

プレハブの読み込み口（`IPrefabProvider`）は、読み込んだプレハブと、その読み込みの分を解放する握りを、組で返さなければならない（MUST）。解放が要らない読み込み口は、握りを返さなくてよい。読み込み口は、参照を数えない。基盤が、キーごとに握りを1つ持ち、最後の利用者が手放したときに、1回だけ破棄する。同梱の Addressables の読み込み口は、読み込み1回につき Addressables のハンドルを1つ持ち、握りが破棄されたとき、読み込めなかったとき、待つのをやめたときに、そのハンドルを解放する。（要件: C7）

#### Scenario: 解放する握りを返さない読み込み口

- **WHEN** 握りを返さない読み込み口で、Screen を出して閉じ、同じキーの別の Screen を出す
- **THEN** どちらも出せる。最後の1つが手放した後は、読み込み直す
- **検証**: 自動 Provider_without_release_works

#### Scenario: Addressables の読み込み口で、読み込んで、握りを破棄する

- **WHEN** Addressables の読み込み口でプレハブを読み込み、返された握りを2回破棄する
- **THEN** 読み込むと、Addressables の参照が1つ増える。1回目の破棄で、元の数に戻る。2回目の破棄では、変わらない
- **検証**: 自動 Load_holds_one_handle_and_release_gives_it_back_once

#### Scenario: Addressables の読み込み口で、同じキーを2回読み込む

- **WHEN** Addressables の読み込み口で、同じキーを2回読み込み、握りを1つずつ破棄する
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
