# 書き方の規約

パッケージ（`Packages/com.kamahir0.screen-management`）の C# の書き方。書式と、縛れる規則は、CSharpier と `.editorconfig` が調べる。ここには、道具で縛れない物を書く。

## フォルダ

`Runtime/` は、役割で分ける。一緒に読む物を近くに置くため、公開かどうかでは分けない。公開かどうかは、コードの `internal` で分かる。

| フォルダ | 置く物 |
| --- | --- |
| `Session/` | Session を呼ぶ・閉じる。Session のシーン、背後の Session の扱い |
| `Screen/` | Screen を出す・閉じる。Screen のプレハブのインスタンス、受け付けられない操作の例外 |
| `Layer/` | 重なりの位置（`Layer`）と、描画の順 |
| `Loaders/` | シーンとプレハブの読み込み |
| `Transition/` | 画面を隠す・見せる演出 |

直下に置く型は、複数のフォルダで使う物だけ（Session と Screen の両方のフックが受け取る `EnterContext`、`ExitContext` と、補助の `ExceptionGuard`）。名前空間は、どれも `Lilja.ScreenManagement`。

## メンバーの並び

迷ったら、次の2つの意図に合わせる。

1. 利用者に見せたい物を、状態の中でも、メソッドの中でも、上に置く
2. その型がどんな状態を持つかを、コンストラクタやメソッドより先に見せる

| 型 | 並び |
| --- | --- |
| 利用者が触る型 | 見えるプロパティ（public と protected）、internal と private の状態（プロパティとフィールド）、コンストラクタ、public メソッド、protected メソッド、internal メソッド、private メソッド、明示的な実装 |
| 利用者が触らない型（internal、入れ子、実装の詳細） | フィールド、プロパティ、コンストラクタ、メソッド |

どちらの型でも、状態の定義の間に、コンストラクタやメソッドを挟まない。internal と private の状態の中の順は、決めない。利用者が触らない型には1が当てはまらないので、2だけに合わせる。

## 名前

- **主体・動詞・目的語・対になる操作** がそろうかを、主体から読み下して確かめる。`session.ShowAsync(layer, screen)` は「Session が、Layer に、Screen を出す」と読める。
- 主体（メソッドを持つ型）は、その操作を許される者にする。Screen を並べる操作は、Session が持つ。
- 目的語が引数に無いなら、名前に書く。引数が場所やキーのときが、それに当たる（`CloseScreenAsync(layer)`、`PreloadPrefabs(keys)`）。引数にあるなら、名前に重ねない（`ShowAsync(layer, screen)`）。
- フックは、過去形が「直後。もう使える」、原形が「直前。まだ使える」。`OnSceneLoaded` と `OnSceneUnload`。

## 型

- 利用者が継承するベースクラスを、内部のコードはそのまま使う。同じ物を読むためだけのインターフェースは作らない。インターフェースにするのは、実装が2つ以上ありうる物（`ITransition`、`ISceneLoader`、`IPrefabLoader`）だけ。
- 基盤の内部の状態は、利用者が継承する型に置かず、内部の sealed クラス（`SessionCore`、`ScreenCore`）に置く。

## null の扱い

- どの .cs も、1行目に `#nullable enable` と書く。null になりうる物には、型に `?` を付ける。いつ null になるかは、説明に書く。
- `!` は、最後の手段にする。先に、null にならない形（引数で渡す、確かめた値をローカル変数に取る、`[MemberNotNull]` などの属性を付ける）を考える。
- `!` を使ってよいのは、次の物だけ。本当は null になりうる所を、`!` で隠さない。
  - Unity が値を入れるフィールド（`[SerializeField]` と、Inspector で割り当てる public フィールド）の `= null!`。
  - 省ける引数の `TArgs args = default!`。
  - 使う前に必ず値を入れると分かっていて、型では表せない所。理由をコメントに書く。
  - テストで、null なら、その行で落ちてよい所と、わざと null を渡す所。
- Unity のオブジェクト（`GameObject`、コンポーネントなど）は、`== null` と `!= null` で見る。`?.` と `??` は使わない。破棄された物は、型の上では null ではないため。型引数の `T` で受けた物は、インターフェースのこともあるので、除く。

## 説明とコメント

- 公開の型とメンバーの説明は、1行の体言止めを基本にする。
- コメントは、コードから読み取れない理由だけに書く。
- 言葉は、README の用語に合わせる。

## 使わない書き方

- LINQ
- ローカル関数（パッケージの実行時のコード）
- `is null`。`== null` と書く

## 書式

- 行の幅は100（`.editorconfig` の `max_line_length`）。
