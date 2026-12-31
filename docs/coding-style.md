# 書き方の規約

パッケージ（`Packages/com.kamahir0.screen-management`）の C# の書き方。書式と、縛れる規則は、CSharpier と `.editorconfig` が調べる。ここには、道具で縛れない物を書く。

## フォルダ

`Runtime/` は、公開の型を `Session/`、`Screen/`、`Loaders/` に分け、internal の型を全部 `Internal/` に置く。Session の操作で使う型（`ScreenAssignment`、`ITransition` など）は `Session/` に置く。名前空間は、どれも `Lilja.ScreenManagement`。

## メンバーの並び

迷ったら、次の2つの意図に、この順で合わせる。

1. 利用者に見せたい物を、上に置く
2. その型がどんな状態を持つかを、先に見せる

| 型 | 並び |
| --- | --- |
| 利用者が触る型 | 見える状態（public と protected のプロパティ）、コンストラクタ、public メソッド、protected メソッド、private フィールド、internal、private メソッド、明示的な実装 |
| 利用者が触らない型（internal、入れ子、実装の詳細） | フィールド、プロパティ、コンストラクタ、メソッド |

利用者が触らない型には1が当てはまらないので、2を優先する。

## 名前

- **主体・動詞・目的語・対になる操作** がそろうかを、主体から読み下して確かめる。`session.ShowAsync(layer, screen)` は「Session が、Layer に、Screen を出す」と読める。
- 主体（メソッドを持つ型）は、その操作を許される者にする。Screen を並べる操作は、Session が持つ。
- 目的語が引数に無いなら、名前に書く。引数が場所やキーのときが、それに当たる（`CloseScreenAsync(layer)`、`PreloadPrefabs(keys)`）。引数にあるなら、名前に重ねない（`ShowAsync(layer, screen)`）。
- フックは、過去形が「直後。もう使える」、原形が「直前。まだ使える」。`OnSceneLoaded` と `OnSceneUnload`。

## 型

- 利用者が継承するベースクラスを、内部のコードはそのまま使う。同じ物を読むためだけのインターフェースは作らない。インターフェースにするのは、実装が2つ以上ありうる物（`ITransition`、`ISceneLoader`、`IPrefabLoader`）だけ。
- 基盤の内部の状態は、利用者が継承する型に置かず、内部の sealed クラス（`SessionCore`、`ScreenCore`）に置く。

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
