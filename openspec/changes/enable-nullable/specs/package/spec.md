## ADDED Requirements

### Requirement: null になりうるかを、型で表す

パッケージの C# のファイルは、実行時のコード、エディタのコード、テスト、サンプルのどれも、nullable を有効にしなければならない（MUST）。公開する型のメンバー、引数、結果が null になりうるなら、型に `?` を付ける。利用者が、null かの確かめ忘れに、コンパイルのときに気づけるようにするため。有効にしていない利用者のコードには、影響しない。（合意: enable-nullable）

#### Scenario: パッケージの C# のファイルを調べる

- **WHEN** パッケージの中の、全部の C# のファイルを調べる
- **THEN** どのファイルも、1行目で nullable を有効にしていて、途中で切っていない
- **検証**: 自動 csharp_files_enable_nullable
