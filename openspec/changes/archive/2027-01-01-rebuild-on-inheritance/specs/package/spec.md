## ADDED Requirements

### Requirement: 公開する型は、決めた物だけ

公開する型は、使う場面ごとに決めた物だけでなければならない（MUST）。足すときは、テストの一覧に足し、要る理由を変更記録に書く。（要件: C10）

#### Scenario: 公開の型を数える

- **WHEN** 実行時のアセンブリの、公開の型を調べる
- **THEN** 継承する物、呼んで並べる物、読む物、差し替える物の、決めた一覧と同じ
- **検証**: 自動 Public_types_are_only_the_listed_ones
