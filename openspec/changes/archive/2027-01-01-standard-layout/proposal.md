# リポジトリの配置を標準的にする

## お願いの原文

> リポジトリのディレクトリやテスト、サンプルの置き方として、一番標準的なものを編み出して

> sandbox配下はコミットする？

> このリポジトリを標準的にして

（2027-01-01。AI が見せた配置の案に、3つ目の返事があった）

## 解釈

- Unity プロジェクトは直下の1つだけにし、パッケージをその `Packages/` に埋め込む。
- パッケージの中は、Unity の作法どおり `Editor/`、`Runtime/`、`Tests/` にする。

## 判断

- `TestProject/` を消した。直下の `Packages/manifest.json` に UniTask、VContainer、Test Framework を足したので、直下でテストが動く。
- `Setup/Editor/` を `Editor/` にした。アセンブリの名前は `Lilja.ScreenManagement.Editor`。
- 直下の `tests/` を `tools/package/` に移した。検査の道具用のテストで、パッケージの `Tests/` と紛らわしいため。
- 中身の無い `Assets/Development/` を消した。`Assets/Sandbox/` は、要る物ができるまで作らない。個人用の `Assets/Sandbox/Local/` は、先に無視する設定に入れた。
- `scripts/analyze.sh` が、asmdef を消したり移したりしたことに気づくようにした。前に作らせたときの asmdef の一覧を残し、違っていれば、ソリューションを作り直す。

## 仮決め

- `Assets/` には `.gitkeep` だけを置いた。フォルダが無いと、Unity のプロジェクトに見えないため。

## 壊してはいけないこと

- 直下の `Library/` は git に載せない。

## 先に確かめること

なし。

## 別の AI のレビュー

なし: ファイルの移動と、それに伴う参照の直しだけ。テストの本数と結果が、前と同じであることを確かめた。

## 確かめていないこと

- まっさらな PC で clone してから開くこと。外れたら、最初の1回だけ Unity の読み込みに失敗する。
