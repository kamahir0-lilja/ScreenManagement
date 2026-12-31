# Spec Delta

## ADDED Requirements

### Requirement: 結果の要らない Session と Screen を、短く書ける

結果を返さない Session と Screen を、結果の型を書かずに定義できなければならない（MUST）。結果を返さない Session は、中身が終わると閉じる。結果を返さない Screen は、終わりを知らせるだけで、待っている側が再開する。（要件: C1）

#### Scenario: 結果を返さない Session を呼ぶ

- **WHEN** 結果を返さない Session を、引数を渡して呼ぶ
- **THEN** 引数が届き、中身が終わるまで待ってから、Session が閉じる
- **検証**: 自動 Session_without_result_can_be_called

#### Scenario: 結果を持たない Screen が、終わりを知らせる

- **WHEN** 結果を持たない Screen を単独で呼び、Screen が終わりを知らせる
- **THEN** 待っている側が再開し、Session が閉じる
- **検証**: 自動 Screen_without_result_can_be_completed
