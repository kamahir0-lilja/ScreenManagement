# 書式と静的解析の検査を入れる

## お願いの原文

> メソッドをstaticにできます、名前空間をusingすれば省略できます、などのヒント漏らしがありそうだから漏らさないフォーマット環境を整えて

（2026-12-31。AI が「`.editorconfig`、CSharpier（リポジトリ単位の dotnet tool）、.NET SDK の標準の解析を入れ、`npm run verify` に書式の検査と解析の検査を足す」と提案し、「CSharpier をリポジトリ単位の dotnet tool として入れ、.editorconfig と解析の検査を verify に足す形で進めてよいですか」と聞いたことに、「ok」と返事があった）

## 解釈

- IDE が出す種類のヒント（static にできる、名前を短く書ける、使っていない using など）が、直されないままコミットに入らないようにする。
- 「漏らさない」は、人が気を付けるのではなく、検査が止める、と読んだ。`npm run verify` と、コミットのときの検査で落ちるようにする。
- 「フォーマット環境」は、書式（整形）と、解析（ヒント）の両方を含む、と読んだ。提案への「ok」が、この読みを裏付けている。
- 今あるコードに残っている指摘も、この変更で直す。動作を変えない直しだけにする。

## 判断

### 解析の動かし方

- **採った案: Unity 7 がアセンブリ定義から作るプロジェクト（`.gen.csproj`）を、Unity の外から、Unity に付いている dotnet でビルドする（`scripts/analyze.sh`）。**
  - Unity 7 の SDK には、解析用の構成（`Analysis`）がある。この構成では、.NET の解析（CAxxxx）が推奨の組で有効になり、出力が `Library/MSBuild` の中の `Analysis` のフォルダに分かれる。Unity が読むビルド結果には触らない。
  - 本物のプロジェクトをビルドするので、参照、定義（`#if` の記号）、C# の版が、Unity のコンパイルと同じになる。
  - プロジェクトの置き場（`SolutionDir`）は、`TestProject` を渡す。渡さないと、SDK はフォルダを上へたどって Unity のプロジェクトを探し、リポジトリ直下のプロジェクト（UniTask が入っていない）を見つけてしまう。
- **解析のときだけの設定は、`scripts/analysis.props` に書き、ビルドのときに差し込む（`CustomBeforeMicrosoftCommonProps`）。** コマンドの引数に直接書いた設定は、参照している UniTask などのプロジェクトにも伝わる。警告をエラーにする設定がそこまで伝わると、直せないコードで落ちる。差し込むファイルの中で、このパッケージのプロジェクトかどうかを見て分ける。
  - このパッケージ: IDE の種類の指摘（IDExxxx）をビルドで出す（`EnforceCodeStyleInBuild`）。警告をすべてエラーにする（`TreatWarningsAsErrors`）。
  - ほかのパッケージ: 解析を動かさない。
- **警告をすべてエラーにする。** 警告のままだと、2回目からのビルドでは、変わっていないプロジェクトのコンパイルが省かれて、警告が出なくなる。エラーなら、ビルドが成立しないので、毎回出る。挙げた指摘だけでなく、コンパイラの警告と、.NET の解析の推奨の組も、残せなくなる。
- **使っていない using（IDE0005）のために、文書コメントの出力を有効にする。** IDE0005 は、文書コメントの出力を有効にしたビルドでしか出ない（.NET SDK の決まり）。その副作用で出る「文書コメントの無い公開メンバー」（CS1591）は、外した。
- **名前を短く書ける（IDE0001、IDE0002）は、`dotnet format` に調べさせる。** この2つは、ビルドでは出ない（試して確かめた）。`dotnet format style --verify-no-changes --diagnostics IDE0001 IDE0002` は、直さずに、あれば 0 以外で終わる。`dotnet format` にはプロパティを渡す引数が無いので、ビルドと合わせて、設定は環境変数で渡す。
  - `dotnet format` は、プロジェクトを読めなかったときも 0 で終わる（SDK が見つからない状態で見た）。指摘が無ければ何も出さないので、何か出ていれば失敗とみなす。
- **using を足せば短く書ける名前も、同じ IDE0001 と IDE0002 で見つける。** お願いの原文の「名前空間をusingすれば省略できます」に当たる指摘。この2つは、ふつうは using がもうある名前にしか出ない。そこで、調べる間だけ、コードの中の名前に付いている名前空間を、全部のファイルに using したことにする（SDK の `Using` の項目。`scripts/analyze.sh` が候補を集め、`scripts/analysis.props` が渡す）。
  - 直す前のコードで試すと、21 か所に出た。残りの 13 か所（`UnityEngine.Object` が 12、`UnityEditor.PackageManager.PackageInfo` が 1）は、型の名前がぶつかるので、using を足しても短くならない。出ないのが正しい。
  - 補間文字列の式の中（`$"{System.IO.Path.GetTempPath()}"`）と、文書コメントの `cref` にも出る。
  - 採らなかった案: 自前のスクリプト（`scripts/qualified-names.mjs`）で、文字の並びから探す。一度は作ったが、上のやり方で標準の解析が代わりになると分かったので、テストと一緒に消した。補間文字列の中を見ない、型の名前がぶつかる所まで指摘する、外す口が無い、という弱さもあった。
  - 採らなかった案: 候補の名前空間を、表に書いておく。書き忘れた名前空間は、黙って漏れる。
- **dotnet は、Unity に付いている物を使う（`scripts/dotnet.sh`）。** Unity 7 は、プロジェクトの直下に `global.json` を作り、Unity に付いている版の SDK（10.0.303）を名指しする。この PC に入っている SDK（10.0.103）では、そのフォルダで `dotnet` のコマンドが動かなかった。CSharpier も、同じ dotnet で動かす。
- **プロジェクトのファイルが無いか、元になる物（アセンブリ定義、依存するパッケージ、Unity の版）より古いときは、`scripts/analyze.sh` が Unity を1回動かして作らせる。** 古さは、前に作らせた時刻の印（`TestProject/Library/analyze-projects.stamp`）と比べる。Unity は、中身が同じファイルを書き直さない。プロジェクトのファイル自身の時刻と比べると、枝を切り替えてアセンブリ定義の時刻だけが新しくなったときに、何度動かしても古いままになって、検査が落ち続けた。
- **Unity の SDK の版（`global.json`）は、`TestProject` の物を読ませる（`SolutionPath` を渡す）。** パッケージは `TestProject` の外にあるので、渡さないと、`Unity.Sdk` が見つからない。この PC では、リポジトリの直下を Unity で開いたときにできた `global.json`（追跡していない）を拾って、たまたま動いていた。
- **採らなかった案: Unity のコンパイルの中で、`.editorconfig` の重大度を効かせる。** 外からのビルドが動いたので、試していない。Unity のコンパイルは、.NET の解析も IDE の種類の解析も動かさない設定なので、効かせるには、Unity のビルドに設定を差し込む必要がある。作業の途中の書きかけのコードで、テストが動かなくなるのも避けたい。
- **採らなかった案: 検査用の小さなプロジェクトを別に置く。** 参照と定義を手で写すことになり、Unity のコンパイルとずれる。
- **採らなかった案: リポジトリの直下に `Directory.Build.props` を置く。** Unity 自身のビルドも読むので、Unity のコンパイルに影響する。

### 何を指摘にするか（`.editorconfig`）

- 重大度は、このパッケージのコードにだけ効かせる（`[Packages/com.kamahir0.screen-management/**.cs]`）。`[*.cs]` に書くと、`TestProject/Library/PackageCache` にある、ほかのパッケージのコードにも効く。
- エラーに上げた物: CA1822、IDE0001、IDE0002、IDE0005、IDE0051、IDE0052、IDE0060、IDE0059、IDE0044、IDE0040、IDE1006（名前の規則）。
- 名前の規則は、今のコードの書き方をそのまま決まりにした。private のフィールドは `_` で始める。定数のフィールドは大文字で始める。インターフェースは `I`、型引数は `T` で始める。
- 外した物（パッケージ全体）: CS1591（上に書いた）、CA1016（アセンブリの版。Unity のアセンブリは版を付けない）、CA1051（公開のフィールド。Unity では、MonoBehaviour の公開のフィールドが、インスペクターに出る保存先になる）。
- 外した物（テストだけ）: CA1707（名前の下線。テストの名前は下線で区切る）、CA2016（トークンを渡していない呼び出し。テストは、渡さない呼び方もわざと通す）、CA1861（引数に直接書いた配列）、CA2201（`System.Exception` を直接投げる。テストの補助が使う）。
- **Unity の解析が出す「static を持つ型に、片付け方の属性が無い」（UAL0010、UAL0013）は、警告のまま残した（落とさない）。** Unity のコンパイルでも、前から出ている警告。直すには、static の扱いの設計が要る（属性を付ける、型を partial にする）。`.editorconfig` で消すと、Unity のコンパイルの警告からも消えるので、`scripts/analysis.props` で「エラーにしない」とだけ書いた。今は 9 か所で出ている。

### 書式（CSharpier）

- CSharpier 1.4.3 を、リポジトリ単位の dotnet tool として入れた（`.config/dotnet-tools.json`）。
- **幅は 120 にした（`.editorconfig` の `max_line_length`。CSharpier がこれを読む）。** 今のコードとの差が小さくなる幅を、写しの上で比べた。変わる行の数は、100（既定）で 3001、110 で 2232、120 で 1945、125 で 1854、130 で 1881、140 で 1972。125 が一番小さいが、差は小さいので、よく使われる 120 にした。
- **整形は `csharpier format --no-cache` で行う。** 1.4.3 は、`#endif` の直後の空行を、1回では直しきらないことがある。直し残した結果が「整形済み」としてキャッシュに残るので、次の `format` は飛ばし、`check` は落ち続ける（再現させて見た）。`--no-cache` を付ければ、2回目で直る。
- 差が大きいのは、テストのコード。今のコードは、行の折り返しの幅が場所によって違い、ラムダ式を引数に渡す所の字下げも、CSharpier 1.x の形と違っていた。幅を選んでも、この差は無くならない。
- **整形と直しで、テストの中身が変わるので、守りの印 52 か所の確かめ直しが要った。** 壊して確かめた印は、テストの中身の文字列から作るので、字下げが変わるだけで無効になる。整形だけで 48 か所、指摘の直しを入れて 52 か所。ソースの側の壊し方（`from`）は、幅 120 の整形では合わなくならなかった。合わなくなったのは、指摘の直しで書き換えた 4 か所（`SwitchToMainThread` の 3 か所と、`CloseSceneAsync` の引数）だけ。52 か所を、この変更記録の `breaks.json` に写して、確かめ直した。52 か所とも、壊すと、名指しのテストが落ちた。
- **壊し方を1つ、書き直した。** `SessionContext` のシーンの通し番号（`Two_contexts_can_hold_sessions_at_the_same_time`）。前の壊し方は、static のフィールドを static でなくす物だった。番号を作るメソッドを static にしたので（CA1822）、その壊し方ではコンパイルできなくなった。番号をいつも 1 にする壊し方に変えた。守っている動作（コンテキストをまたいで、名前が重ならない）は同じ。
- **採らなかった案: テストを整形の対象から外す。** 確かめ直しは要らなくなるが、テストの書式がそろわないまま残る。お願いは全体の環境なので、1回だけ確かめ直すほうを選んだ。

### 最初に出た指摘の直し方

直した物（71 件）。どれも、動作を変えない。

| 指摘 | 件数 | 直し方 |
| --- | --- | --- |
| IDE0001、IDE0002 名前を短く書ける | 21 | using を足して短く書いた。公開のインターフェース（`ISession`）の2か所も、型は同じ |
| （指摘ではない）型の名前がぶつかる所 | 13 | `UnityEngine.Object`（12 か所）と `UnityEditor.PackageManager.PackageInfo`（1 か所）を、using の別名にした。自前のスクリプトが挙げた物。今の検査は求めないが、短くて読みやすいので、戻さなかった |
| IDE0005 使っていない using | 18 | 消した |
| CA1510 `ArgumentNullException.ThrowIfNull` を使う | 5 | 置き換えた。どれも、Unity のオブジェクトでない型（配列、Session、Screen）の引数。例外の型と引数の名前は変わらない |
| CA1840 `Environment.CurrentManagedThreadId` を使う | 5 | 置き換えた（テスト） |
| CA2016 トークンを渡していない | 3 | `SwitchToMainThread(CancellationToken.None)` と、渡さないことを明示した。渡さないのは意図どおり（キャンセルされた後の片付けを、メインスレッドで行うため）。省略時の値と同じなので、動作は変わらない |
| IDE0060 使っていない引数 | 2 | 内部のメソッド（`CloseSceneAsync`、`UnloadSessionAsync`）の `context` を外した |
| CA1822 static にできる | 1 | `SessionContext.NextSceneName` を static にした（内部のメソッド） |
| IDE0040 アクセス修飾子 | 1 | インターフェースのメンバー（`ITransition.None`）の `public` を外した。意味は変わらない |
| IDE0051 使っていない private のメンバー | 1 | `SetupDependencies` を、UniTask が入っているときは丸ごとコンパイルしない形にした。UniTask が入っていると、メニューが無くなり、残りのメソッドを誰も呼ばなかった。UniTask を外したプロジェクトで、コンパイルが通り、メニューのメソッドが入り、このファイルに指摘が出ないことを確かめた |
| CA1310 文字列の比べ方 | 1 | テストの後始末の `StartsWith("InitTestScene")` に、`StringComparison.Ordinal` を足した。英数字だけの名前なので、結果は変わらない |

直さずに、その場所で抑制した物（理由は、コードのコメントにも書いた）。

| 指摘 | 場所 | 理由 |
| --- | --- | --- |
| CA1001 IDisposable を持つのに IDisposable でない | `ScreenBase`、`SessionBase` | 持っている物（キャンセルの元）は、破棄する・閉じる手続きが片付ける。IDisposable にすると、公開の形が変わる |
| CA2201 `System.Exception` を直接作る | `SessionProcedures.Log` | ログに出すための包みで、投げない。型を変えると、ログに出る型の名前が変わる |
| CA1822 static にできる | テストの `[UnityTearDown]` 2か所 | テストの枠組みが、テストクラスの実体を通して呼ぶ。static にして動くかは、確かめていない |
| IDE0051 使っていない private のメンバー | テストの MonoBehaviour の `Awake` | Unity が名前で呼ぶ |
| IDE0051 使っていない private のメンバー | `SetupDependencies.InstallUniTask` | Unity がメニューから呼ぶ。UniTask が無いプロジェクトでだけ出る |
| CA1822、IDE0060 | `ReadmeExamples` の `BattleDirector.PlayAsync` | README の例が呼ぶ形に合わせた、中身の無い見本 |

### そのほか

- 仕様（`openspec/specs/`）は変えない（`skip_specs: true`）。外から見える動作は変わらない。
- 検査が外されないように、node のテスト（`format_and_analysis_checks_are_enforced`）を足した。verify に2つの検査が入っていること、挙げた指摘が error であること、警告をエラーにする設定があることを見る。
- CHANGELOG は変えない。利用者から見える変更が無い。

## 仮決め

- 【見える】書式の幅は 120。100（CSharpier の既定、main と同じ）に戻すことが決まっている。次の大きな書き換えのときに行う（2026-12-31、持ち主と話して決まったと、作業を頼んだセッションから伝えられた）。変えるには、`.editorconfig` の `max_line_length` を直して、整形し直す。テストの中身が変わるので、守りの印の確かめ直しが要る。
- 【見える】using を足せば短く書ける名前（`System.IO.Path` など）は、コードに残せなくなった。IDE の上では、using がまだ無い名前には、この指摘は出ない（検査で初めて出る）。
- 【見える】名前の規則を検査に入れた（private のフィールドは `_` で始める、など）。今のコードの書き方をそのまま決まりにしただけで、新しい決まりは足していない。
- 【見える】お願いに挙がった指摘のほかに、コンパイラの警告と、.NET の解析の推奨の組も、残せなくなった（警告をすべてエラーにしたため）。厳しすぎる物が出てきたら、理由を添えて、`.editorconfig` で外す。
- 【見える】開発には、Unity に付いている dotnet を使う（`./scripts/dotnet.sh`）。README には `dotnet tool restore` でなく `./scripts/dotnet.sh tool restore` と書いた。
- 【見える】Unity の「static の片付け方」の警告（UAL0010、UAL0013）は、検査で落とさない。落とすなら、`scripts/analysis.props` の `WarningsNotAsErrors` から外す。
- CI（GitHub Actions）には、検査を足していない。CI には Unity が無いので、解析は動かせない。書式の検査だけなら足せる。

## 壊してはいけないこと

- `.editorconfig` の、解析の重大度の節を `[*.cs]` に広げない。`TestProject/Library/PackageCache` のコードにも効いてしまう。
- `scripts/analysis.props` の、このパッケージかどうかの分かれ目を外さない。警告をエラーにする設定が、参照している UniTask などにも伝わって、直せないコードで落ちる。
- `scripts/analyze.sh` の `Configuration=Analysis` を外さない。既定の構成（Debug）でビルドすると、出力が Unity のビルド結果と同じ場所になる。
- `scripts/analyze.sh` の `SolutionPath` を外さない。外すと、直下を Unity で開いたことのない PC で、SDK が見つからない。
- 挙げた指摘の重大度を、error より弱くしない。警告より弱い物はビルドに出ず、警告は2回目から出なくなる。

## 先に確かめること

- [x] Unity 7 が作る `.gen.csproj` を、Unity の外から `dotnet` でビルドして、解析を回せる — 結果: 2026-12-31、Unity 7000.0.0b2 に付いている dotnet（SDK 10.0.303）で、`Runtime` の `.gen.csproj` を `-c Analysis` でビルドできた。初回は、参照している物も含めて 11 秒。わざと指摘の出るコードを置くと、CA1822、IDE0005、IDE0040、IDE0044、IDE0051、IDE0052、IDE0059、IDE0060 がエラーになり、0 以外で終わった。動かなかった物: IDE0001 と IDE0002 は、ビルドでは出なかった（`dotnet format style` では出た）。PC に入れた dotnet（10.0.103）は、Unity が作った `global.json` のあるフォルダでは動かなかった。`dotnet build -warnaserror` をコマンドに直接書くと、参照している物の警告もエラーになる（設定を差し込む形にした）。
- [x] 外からのビルドが、Unity の持ち物（`TestProject/Library/MSBuild`）を壊さない — 結果: 2026-12-31、外からビルドする前後で、`TestProject/Library/MSBuild` のファイルの更新時刻を比べた。増えたのは `Analysis` のフォルダの中だけで、前からあるファイルは変わらなかった。その後、Unity のテスト 148 本が通った。
- [x] CSharpier の整形で、しまった変更記録の壊し方（`breaks.json` の `from`）が合わなくならない — 結果: 2026-12-31、外れた。`from` は、幅 120 では合わなくならなかったが、テストの中身が変わるので、確かめた印が 48 か所で無効になった（指摘の直しを入れた後は 52 か所）。設定では避けられない（CSharpier は、幅と字下げのほかを選べない）。52 か所を、この変更記録の `breaks.json` に写して、確かめ直した。

## 別の AI のレビュー

## 確かめていないこと

- **テスト用のプロジェクトでコンパイルされないコード。** 解析が見るのは、`TestProject` の、エディタ向けの定義でコンパイルされる部分だけ。`#if` で外れている部分（Addressables が無いときの構成、プレイヤー向けのビルド）は、調べていない。外れたら、その部分の指摘が残る。使っていない using を消した結果、別の定義の組み合わせでコンパイルできなくなる所が無いかは、`#if` の中身を目で見て確かめただけ（`#else` は1つも無い）。
- **別の PC での手順。** 追跡しているファイルだけの写し（`TestProject/Library` も、直下の `global.json` も無い）から `scripts/analyze.sh` を動かして、通るのを見た（1分14秒）。ただし同じ PC の中なので、NuGet と UPM のキャッシュは残っていた。Windows と Linux では、Unity に付いている dotnet の場所が違う（`scripts/dotnet.sh` は macOS の場所を前提にしている。`scripts/unity.sh` も同じ前提）。外れたら、検査が始まらない。
- **Unity のエディタを開いたままの解析。** バッチモードの Unity と同時に動かさない前提で作った。エディタを開いたまま `scripts/analyze.sh` を動かしたときに、エディタのビルドとぶつかるかは、確かめていない。
- **名前がぶつかる名前空間が、同時に付いているとき。** たとえば、あるファイルに `UnityEngine.Object`、別のファイルに `System.Random` と書くと、両方の名前空間が候補になり、`Object` も `Random` もどちらか決められず、どちらにも指摘が出ない（試して見た）。片方だけなら出る。外れたら、その名前が長いまま残る。
- **Rider や Visual Studio の上での表示。** `.editorconfig` は IDE も読むが、IDE を開いて、同じ指摘が出るのを見てはいない。
- **Unity の版が上がったとき。** 解析用の構成（`Analysis`）と、設定を差し込む口は、Unity 7000.0.0b2 の SDK（1.0.143）の中身を読んで使っている。公開の文書で約束された物かは、確かめていない。変わったら、`scripts/analyze.sh` が動かなくなる。

## Capabilities

### New Capabilities

なし

### Modified Capabilities

なし
