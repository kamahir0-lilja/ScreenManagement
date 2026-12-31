# Spec Delta

## ADDED Requirements

### Requirement: 対応する Unity は 7 以降

パッケージは、Unity 7 以降を対象にしなければならない（MUST）。定義ファイルの対応する Unity の版は 7000.0 以上にし、テストは Unity 7 以降のエディタで動かす。（要件: C8）

#### Scenario: 対応する Unity の版を調べる

- **WHEN** パッケージの定義ファイルと、テスト用のプロジェクトの Unity の版を調べる
- **THEN** 定義ファイルの対応する Unity の版が 7000.0 以上で、テスト用のプロジェクトの Unity の版が 7000 以上になっている
- **検証**: 自動 package_targets_unity_7
