# 継承のまま、呼ぶ側を渡さない形に作り直す

## お願いの原文

> ユーザーに継承させるpublicベースクラスに依存するような内部ロジックを作るなら、わざわざインターフェースを作るのは洒落臭い、無駄、という考え方は妥当なのか？

> ok

（2026-12-31。`ISession` と `IScreen` を消し、継承とインターフェースの2つの形を書き比べる案への返事。書き比べた結果は、継承のまま）

> VContainerのawakeって切れなかったっけ？
> 切れたとして、数あるdiコンテナの中でもVContainerという特定のライブラリの仕様を意識するためだけに、またその中でも特にawake切らずに使う人のことをサポートするために、ライフサイクルメソッドを追加する価値がある？

> ok

（2027-01-01。「『継承のまま作り直す』に、この2つの削除（`OnPrefabLoading` と `OnSceneLoading`）を含めて進めてよいですか」への返事。フックの名前の案も、このときまでに見せてある）

> 引数にlayerを受けるなら、メソッドに目的語を追加して長くするのが適切か

> ok

（2027-01-01。「`ShowAsync(layer, screen, args)` を足す、`CloseAsync(layer)` を `CloseScreenAsync(layer)` に変える、`Preload(keys)` を `PreloadPrefabs(keys)` に変える、の3つに決めてよいですか」への返事）

> 常識的にはこんなものランタイムコードに入れるなってやつ？

> ok

（2026-12-31。`AlwaysUnloadBelow` を基盤から消し、利用者のベースクラスで切り替える例を README に載せる案への返事。「そのまま」（`KeepActive`）を消す案にも、同じ日に「ok」があった）

> ユーザーが触るものはユーザーに見せたいメンバを上に寄せるというのはあるが、次いで、コンストラクタやメソッドなどよりはまずその型がどんな状態を持つのかを早い段階で把握できるようにする的な事も考えていたような気がするがどうか

> 未だにScreenのpublicなcall asyncは残ってるる

## 解釈

- 呼ぶ口（`CallAsync`）は、Session と Screen の中の protected だけにする。外から呼べるのは、ルートの入口（`SessionRoot.RunAsync`）だけ。
- 公開の型と概念を減らす（C10）。形の見本は、会話で見せた `Usage.cs` と `LayerUsage.cs`。
- 書き方の規約は `docs/coding-style.md` に置き、実行時のコード全部に当てる。

## 判断

- **内部の状態は `SessionCore` と `ScreenCore` に置いた。** 利用者が継承する型に残したのは、読める状態、上書きする物、操作と、基盤が protected のフックを呼ぶための internal の橋渡しだけ。
  - 採らなかった案: `protected internal` にして橋渡しを無くす。テストのアセンブリ（`InternalsVisibleTo`）でだけ `protected override` と書けなくなり、README の例をテストに置けない。
- **引数を結び付けた1回分の呼び出しを、内部の `SessionCall` にした。** 結果の有り無しと、Screen の単独呼び出しの違いを、ここで吸収する。公開の中間の型 `SessionBase<TArgs, TResult>` は無くなった。
- **`OnSceneLoading` は消した。** 既定の読み込み方では、`OnSceneLoaded` が、シーンのコンポーネントの `Start` より前に呼ばれると確かめたため。下の「先に確かめること」にある。
- **コンテキストの設定は、作った後は変えられない形にした。** 読み込み方を途中で差し替える口は、内部にしか無く、テストだけが使っていた。その守りとシナリオも消した。
- **背後の扱い（`BelowMode`）は、呼んだときに1回だけ読む。** 途中で値が変わると、背後を戻すときに食い違うため。
- 解析用の型 `IsExternalInit` は、Unity 7 では要らないので消した。
- レイキャスターなどを探すための使い回しの入れ物（static）は、消した。操作のたびに1回使うだけで、速さに効かない。

## 仮決め

- 【見える】結果を持たない Screen をルートとして呼ぶ専用の入口は、消した。見本の形に合わせた。`RunAsync(screen)` はそのまま書け、戻り値が `UniTask<ValueTuple>` になる。
- 【見える】`Layer` を足せる数を超えたときなど、例外の文面を直した。用語をそろえる作業は、次に行う。
- レビューが挙げた、公開の形の候補は、変えていない。見本のとおりにした。次に名前を見直すときに決める。
  - `ISceneLoader` と `IPrefabProvider`（Loader と Provider が混ざっている）、`LoadedPrefab.Release`、`SessionLayer.Current`、`IsReloaded` と `isSceneReloaded`、`ScreenEnterContext` の名前
  - `ScreenExitContext` を無くして、理由だけを渡す
  - `SessionContext.PrefabProvider` と `SceneLoader` を、公開しない
  - いつもキャンセルされないトークンを渡している引数（演出、プレハブの読み込み、シーンのアンロード、`ExitAsync`）を消す。今は、キャンセルされないと説明に書いた

## 壊してはいけないこと

- public の `CallAsync` を足さない。背後の Session から呼べてしまう。`Sessions_can_be_called_only_from_inside` が見ている。
- 公開の型を足すときは、`Public_types_are_only_the_listed_ones` の一覧に足し、理由を変更記録に書く。
- 既定のシーンの読み込みで、読み込みの完了から `OnSceneLoaded` までの間に、フレームをまたぐ待ちを入れない。`Start` が先に走る。

## 先に確かめること

- [x] `OnSceneLoaded` より前に、シーンの部品の `Start` が走らない — 結果: 2027-01-01、Unity 7000.0.0b2 の Editor の PlayMode で、テスト用のシーンを既定の読み込み方で3回読み込んだ。3回とも、同じフレームの中で `Awake`、`OnEnable`、`OnSceneLoaded`、`Start` の順だった。`Scene_loaded_hook_runs_before_start_of_scene_components` として残した
- [x] 見本の `Usage.cs` と `LayerUsage.cs` が、本物の基盤でコンパイルできる — 結果: 2027-01-01、`InternalsVisibleTo` の付かない別のアセンブリに写して、コンパイルできた。動かしてはいない

## 別の AI のレビュー

1回。コードを読むだけのサブエージェント。重い指摘は無し、中3件、軽い7件、未確認2件。

- 中: 自作の `ISceneLoader`（Addressables など）では、`Start` が `OnSceneLoaded` より先に走る見込み。`ISceneLoader` の説明、README、仕様に、既定の読み込み方での話だと書いた。
- 中: 仕様の差分の直し漏れが2か所。直した。
- 中: キャンセルされないトークンの引数が5つ。公開の形なので変えず、説明に書いた（仮決め）。
- 軽い: `BelowMode` を読む回数が変わったことを、説明と判断に書いた。名前と、消せる公開の物の候補は、仮決めに書いた。
- 未確認: 再生を止めたときに、シーンのアンロードが null を返すと、例外がログに出る。前と同じく、null なら黙って進む形に戻した。
- 未確認: 再生成を待つ間に Layer を足すと、例外になる。番号で回す形に直した。
- 重い指摘が無かったので、2回目のレビューはしていない。

## 確かめていないこと

- IL2CPP とプレイヤーのビルド。外れたら、`OnSceneLoaded` と `Start` の順が変わり、DI の組み立てが間に合わない場合がある。
- Addressables などでシーンを読み込む `ISceneLoader` での、`OnSceneLoaded` と `Start` の順。外れたら、`Start` の時点で注入が済んでいない。
- 見本のコードと README の DI の例を、実際の画面で動かすこと。外れたら、書き方の説明を直す。
