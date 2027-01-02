# 全部の C# で nullable を有効にする

## お願いの原文

> ちなみにunity7以降ターゲットのつもりで作るなら、nullableはどれくらい活用する？

> ok

（AI の次の問いへの返事: 「この考え方を README に書き、2本のサンプルと README の例をそれに合わせて直し、残りの不具合3つを直し、続けて全体で nullable を有効にして、ScreenManagement の PR #2 に送ってよいですか。」。nullable のほかは、前の変更で済んでいる）

## 解釈

- Runtime、Editor、テスト、サンプル2本の全部で、nullable を有効にする。
- 一番の目的は、利用者の書く型に「答えが無いこともある」が出ること。「Social Game」のステージ選択は、「戻る」で null を返すので、`Screen<ValueTuple, Stage?>` にする。
- 「出ていなければ null」「null なら既定」のような説明を、型でも表す。
- 動きは変えない。注釈と、必要な最小の書き換えだけにする。

## 判断

- **採った案：ファイルごとに `#nullable enable` を書く。** 1行目に、空行を挟まずに書く。asmdef の単位で有効にする方法が Unity 7 で効くかは、確かめていないので使わない。
- **採った案：書き忘れは、パッケージの形を調べるテスト（`csharp_files_enable_nullable`）で止める。** 警告が残ったら落ちる検査（`scripts/analyze.sh`）は、前からある。足りないのは、書き忘れたファイルでは警告そのものが出ないことだけだった。サンプルは、Unity も `scripts/analyze.sh` もコンパイルしないので、このテストで1行目だけを見る。
- **採った案：公開の注釈は、今の動きをそのまま表す。** null になるのは、次のとき。

  | メンバー | null になるとき |
  | --- | --- |
  | `ScreenBase` の `Session`、`Context`、`Layer` | Layer に出る前と、閉じた後 |
  | `ScreenBase.PrefabInstance` | インスタンスが無い間。`HasPrefabInstance` が true なら、null ではないと、コンパイラにも伝わる |
  | `SessionLayer.Current` | 何も出ていないとき |
  | `SessionBase.Context` | 呼ばれる前 |
  | `GetSceneName`、`GetPrefabKey` の戻り値 | シーンのアセットや、プレハブを持たないとき |
  | `Transition`、`TransitionWhenCalledAlone`、`SessionOptions` の3つ、`SessionContext.Transition` | 既定に任せるとき、決めていないとき |
  | `SessionBase.ShowAsync` の `transition` | 演出を使わないとき。今も、null を渡すと演出なしになる。`Context?.Transition` を、そのまま渡せる |
  | `SessionRoot.RunAsync` の `options` | 既定に任せるとき |
  | `PrefabHandle.Prefab` | `Dispose` した後 |
  | `PrefabHandle` を作るときの `release` | 解放が要らないとき |

  `Require<T>()` と、`SessionContext` の `PrefabLoader`、`SceneLoader` は、null にならないので、`?` を付けない。
- **採った案：`SessionBase.Context` は `?` にする。** 呼ばれる前は null だから。中身（`RunAsync` など）から読むときは、いつもあるので、利用者には確かめが1つ増える。`if (Context.IsOperating)` は、`if (Context is not { IsOperating: false })` になる。サンプルの4か所と README の1か所がこれに当たる。Screen で「途中でなければ始める」と書く `Context is { IsOperating: false }` の、ちょうど逆になる。null のときは、どちらも始めない。`?` を付けないと、コンストラクタで読んだときの null を、型が隠すことになる。
- **採った案：`PrefabHandle` を作るときの `prefab` は、`?` を付けない。** ローダーは、読み込めなければ例外を投げる約束なので、null を渡すのは誤り。渡したときの動き（読み込めなかったとして扱う）は、そのまま残す。
- **採った案：省ける引数は、`TArgs args = default!` にする。** 引数の型が参照型のときに省くと、今までどおり null が渡る。nullable を有効にした利用者には、コンパイラが警告（CS8620）を出すことが分かった。引数を省くと、型の引数が `string?` と推論され、`Screen<string>` と合わなくなるため。型の引数を自分で書いたとき（`CallAsync<string, int>(screen)`）は、警告が出ない。
- **採った案：基盤の中では、`!` の代わりに、確かめた物を引数で渡す。** `SessionContext` と `SessionLayer` を引数で受け取る形にした手続きがある。渡す物は、今まで中で読んでいた物と同じ。`SessionCore` の「動いているか」を確かめるメソッドと `IsTop` には、`Context` が null ではないことを伝える属性を付けた。
- **採った案：画面が引数を覚えておくフィールドは、文字列なら `= ""`、ほかは `= null!` にする。** `InitializeAsync` は、インスタンスができる前に必ず呼ばれる。フックの引数で受け取り直せないので、フィールドに持つしかない。
- **却下：`SessionBase.Context` を `?` なしにして、呼ばれる前は例外にする。** 動きが変わる。
- **却下：引数の型が `ValueTuple` のときだけ省けるように、メソッドを分ける。** null が渡る穴を、有効にしていない利用者にもふさげる。ただし、公開のメソッドが増えるので、今回は行わない。

## 仮決め

- 【見える】`SessionBase.Context` に `?` を付けた。nullable を有効にした利用者は、Session の中で `Context` を使うときに、確かめを書くことになる。
- 【見える】「もう出ている Screen を、もう一度渡す」ときも、引数の型が参照型なら、引数を省くと警告が出る。引数は使われないので、何を渡してもよい。
- 【見える】README の nullable の説明は、「知っておくこと」に置いた。

## 壊してはいけないこと

- 今の動き全部。テストの確かめる中身も、変えない。
- nullable を有効にしていない利用者のコードに、警告もエラーも出ないこと。

## 先に確かめること

- [x] 注釈と小さな書き換えだけで、警告を0にできるか — 結果: できる。Runtime を有効にしただけのときは、エラー0、警告85件だった
- [x] サンプルを、`scripts/analyze.sh` が見ているか — 結果: 見ていない。Unity が `Samples~` をコンパイルせず、ソリューションにも入らないため。Editor の1ファイルも、UniTask があると中身が消えるので、見ていない。この2つは、Roslyn で直接コンパイルして、警告0を確かめた
- [x] ファイルごとの指定が、Unity 7 のコンパイラでも効くか — 結果: 効く。利用者の立場のコードを Unity 7000.0.0b2 でコンパイルすると、`#nullable enable` を書いたファイルにだけ警告が出た。取り込んだサンプルと、書いていない利用者のコードには、出なかった

## 作業の記録

- 残した `!` は、Runtime が14、Editor が0、サンプルが41、テストが77。
  - Runtime: 省ける引数の `default!` が12。読み込んだプレハブを使う所（`handle.Prefab!`）が1。例外が無かったときの結果（`result!`）が1。
  - サンプル: Unity が値を入れるフィールドが33。`InitializeAsync` か `RunAsync` の最初で入れるフィールドが8。
  - テスト: 出ているはずの物を読む所が49。省ける引数の `default!` が11。わざと null を渡す所が9。README の例の写しが7。例外が無かったときの結果が1。
- テストで、書き方が変わった所。確かめる中身は変えていない。
  - `Session_can_add_layers_up_to_the_total_limit` は、1枚目の Layer を、繰り返しの前に足す。枚数は、同じ 326。
  - `Shown_screen_survives_failed_batch` は、もう出ている枠を渡すときにも、引数を渡す。省くと警告が出るため。引数は使われない。
  - 例外の文を確かめる所は、`caught?.Message` にした。例外が無ければ、文が合わないので落ちる。
- 動きが変わっていないかは、変更の前後の Runtime を、最適化してコンパイルし、メソッドごとに命令を比べて見た。430個のうち395個は、命令が同じ。違うのは、`SessionContext` などを引数で渡す形にした手続きと、それを呼ぶ所、`RequireRunning`、`ScreenBase.Session`、`HasPrefabInstance`、`DestroyInstance`、`WaitForResultAsync`。
- サンプル2本を、新しいプロジェクトに取り込み、最初から最後まで動かすテスト11件が通った。取り込んだサンプルとパッケージに、警告は無い。
- 名指しされたテストの中身が変わると、壊して落ちるのを見た印が無効になる。無効になった39か所を、`breaks.json` に写して、確かめ直した。そのうち3つは、コードの書き方が変わって壊し方が合わなくなったので、同じ壊し方になるように書き直した。

## 別の AI のレビュー

重い指摘は無し。中が1件、軽いが7件。

- 直した：`Context is { IsOperating: true }` なら戻る、という書き方は、null のときに先へ進む。Screen に写すと、閉じた後に進んでしまう。`Context is not { IsOperating: false }` にした。README の説明も、同じ確かめ方にそろえた。
- 直した：`handle.Prefab!` の理由に、「ローダーは `PrefabHandle` を使い回さない約束」という前提を書いた。
- 直した：この記録の、`Context.Transition` をそのまま渡せる、という誤り。
- 直した：README に、CS8620 が出たら引数を渡すこと、もう出ている Screen なら何を渡しても同じことを足した。`Stage` が自分のクラスであることも書いた。
- 直した：`docs/coding-style.md` の、Unity のオブジェクトに `??` を使わない決まりから、型引数で受けた物を除いた。`SessionCore` の2つのプロパティに、いつ null かを書いた。
- 直した：`InstantiatePrefabAsync` に Screen も渡して、起きない null の分岐を消した。`Preload` の、要らないフィールドも消した。
- 見送り：`DestroyInstance` の `screen.Session?.` は残す。インスタンスのある Screen は、必ず Session に属している。コメントにそう書いた。例外にすると、片付けが途中で止まる。
- 見送り：サンプルの警告を、`npm run verify` では見ていない。見るには、新しい検査の仕組みが要る。下の「確かめていないこと」に書いた。
- 見送り：`#pragma warning disable` などで警告を消すと、検査をすり抜ける。今は1つも無く、書き忘れでは起きない。
- 報告で伝える：`SessionBase.Context` の `?` は、利用者の書くコードが変わる。送る前に、書き方の例を人間に見せる。

## 確かめていないこと

- サンプル2本と、`Editor` の1ファイルの警告は、`npm run verify` では見つからない。今は0だと、手で確かめた。サンプルは、次に直すときも、プロジェクトに取り込んで警告を見る必要がある。
- asmdef の単位で nullable を有効にする方法が、Unity 7 で効くか。
- ローダーが、約束に反して同じ `PrefabHandle` を使い回し、読み込んだ後に `Dispose` されたときの動き。前と同じく `Instantiate` が例外を投げる見込み。
- 実機と、ビルドしたプレイヤーでの動き。
