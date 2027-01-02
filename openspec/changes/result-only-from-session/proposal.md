# 結果を返すのは Session だけにし、Screen から結果を外す

## お願いの原文

> Screenってrun asyncで結果を持つままでいいのかな
> ほとんどの場合Screenってlayerを割り当てることになるが、これってメニューsessionのヘッダーとか探索sessionのhudとか少なくない例が、layerを割り当てたら論理上sessionにピッタリくっついて寿命を共にするのが直感的
> これって、Screenの寿命はrun asyncに等しくなるというモデルの崩壊だと思う

> やはりScreenに結果は不要だと思う
> イベント駆動なりpub/subなりプロジェクトごとの選定でScreenのインタラクションをsessionに伝えて動かす仕組みを用意すればいいものであり、結果を持てるscreenの型がある時点で設計自体がそこに引っ張られる、resultをvalue tuppleで埋めればいいってもんじゃない。結果を持つScreenというつくりを基板が強制していいのか？と思った

> ところで、今serialってワードはまだコードに残してる？

> 結果だけ

（最後の「結果だけ」は、AI の次の問いへの返事: 「Screen から結果と引数の両方を外して `ScreenBase` を継承する形にし、serial という名前も無くし、サンプルと README も書き直して、ScreenManagement の PR #2 に送ってよいですか。引数を残したければ「結果だけ」と返してください。」。つまり、結果は外し、引数は残す）

連打について:

> 連打対策はただでさえいつもの開発でも考えなきゃいけないうえ、プロジェクトごとにアプローチが違いすぎてな
> r3使ってるならsubscribe awaitで比較的楽ちんだったりするし、あんまり基盤システムからやれることって無いのかなって思ってた

## 解釈

了承された形は、次のとおり。

- 結果を返すのは Session だけ。Session は引数で呼ばれ、`RunAsync` が終わると結果を返して消える。Screen は、Session が出している間だけそこにあり、起きたことを知らせるだけ。知らせ方（イベント、pub/sub、`await`）は、プロジェクトが選ぶ。
- 継承する型は `Screen<TArgs>` の1つ。引数（`GetPrefabKey(args)`、`InitializeAsync(args, token)`）は、今のまま。
- 消す物: `Screen<TArgs, TResult>`、`Complete`、`Fail`、`Cancel`、`WaitForResultAsync`、`ShowAndWaitAsync`、Screen を単独で呼ぶ `CallAsync` と `SessionRoot.RunAsync`、`BelowModeWhenCalledAlone`、`TransitionWhenCalledAlone`。
- 残す物: Screen の中から Session を呼ぶ `CallAsync(session, args, token)`。
- serial という名前を無くす。`経緯: layer-serial-order` は、変更記録の名前なので、そのまま。
- 基盤の側での連打対策は入れない。

要件は変えない。C1 と C9 の「呼んで待つもの」は、Session のこと。

## 判断

- **Screen の `Session` は、Layer に出てから閉じるまでだけ入る。** 前は、結果を待つ側が、閉じる操作の終わりまで待てるように、内部では閉じた後も残していた。待つ物が無くなったので、Layer と一緒に入れて、一緒に外す。公開の `Session` の見え方は変わらない。
- **操作の通し番号（`OperationSerial`、`RunningOperationSerial`）は消した。** 使っていたのは、`WaitForResultAsync` が操作の終わりを待つ所だけだった。
- **serial という名前は、`_lastSceneNumber`（Runtime）と `_lastNumber`（テスト）にした。** どちらも「最後に使った番号」を持つ。
- **サンプルの画面からの知らせは、全部 C# の `event`。** 共通の基底クラスは作っていない。
- **確認のポップアップだけは、答えを待つ小さなメソッドを、自分の Screen に書いた**（`WaitForAnswerAsync`）。答えの後に続きがある（購入する、強化する、あきらめる）ので、イベントで受けるより、その場で待つ方が短い。1つのプロジェクトの中で共通にする物は作っていない。サンプルごとに `ConfirmScreen` が1つずつあるだけ。
  - 待つために要る物は、`ConfirmScreen` に4行（答えを持つフィールド、待つメソッド2行、閉じたらキャンセルにする1行）。出す側は、段を読む、作る、出す、待つ、ほかの操作が終わるのを待つ（4行）、閉じる、の9行。前は、`ShowAndWaitAsync` の1つの呼び出し（6行）だった。
  - **閉じる前に、ほかの操作が終わるのを待つ。** 消した `ShowAndWaitAsync` が、中でしていたこと。待たないと、別の画面を出している途中に答えが来たとき、閉じる操作が断られて、答えが捨てられ、確認が出たまま残る。
  - 待つときに渡すのは、Session の `LifetimeToken`。Session が閉じ始めた後に答えが来ても、閉じる操作を始めて例外をログに出さないようにするため。
  - 確認の答えと「ホームへ戻る」が同じフレームに来たときは、どちらが先でも「ホームへ戻る」が勝ち、答えの続き（購入、強化、ログアウト）は走らない。答えが1フレームでも先なら、走る。前は、同じフレームなら、答えの続きが走っていた。
- **単独で呼んでいた3か所（2本のタイトル、ステージ選択）は、どれも Session にした**（`TitleSession`、`StageSelectSession`）。呼ぶ側（`AppSession`、`QuestSession`）が自分の Layer に出すと、次に呼んだ Session が閉じるたびに、その画面が一瞬見える。呼ぶ側が何も出さなければ、画面は隠れたままで、次の画面へ移る。
- **「Social Game」のアウトゲームは、イベントから直接、次の画面を出す形にした。** 前は、`RunAsync` が、タブごとのトークンと入れ子の `while` で、今の画面の結果を待っていた。今は、`RunAsync` が待つのはログアウトだけで、タブをやめさせるトークンは無くなった。
- **前の操作を待つ書き方は、`IsTop` も見る形にした。** 人間に見せた例（`WaitWhile` で `IsOperating` だけを見る）は、2つの流れが同時に待っていても動く。ただし、上に Session が呼ばれている間に条件を満たして、背後から出そうとして断られる。`WaitUntil(() => IsTop && Context is { IsOperating: false })` なら、上が閉じるまで待つ。
- **消したテスト**（13件）。どれも、Screen が結果を返す動作と、Screen を単独で呼ぶ動作だけを見ていた。その動作を消すと決めたので、消した。
  - 結果の届き方: `Layer_call_returns_screen_result_and_disposes_screen`、`Only_the_first_result_is_returned`、`Screen_failure_reaches_the_waiter`、`Screen_without_result_can_be_completed`
  - 操作の途中に結果が出たとき: `Result_set_inside_hook_resumes_waiter_after_operation`、`Waiter_can_show_next_screen_after_screen_fails_inside_hook`、`Waiting_for_result_inside_hook_does_not_hang`、`Wait_started_in_hook_resumes_after_later_operation`、`Wait_started_before_show_resumes_after_operation_when_disposed`、`Wait_started_before_show_resumes_after_operation_when_show_fails`
  - 待つのをやめたとき: `Waiter_resumes_on_main_thread_when_canceled_from_another_thread`
  - 単独で呼ぶ: `Screen_called_alone_returns_its_result`、`Root_screen_runs_alone`
- **書き直したテスト**: Screen を単独で呼んで、別のこと（ライフサイクル、背後の扱い、入力、キャンセルなど）を確かめていたテストは、テスト用の「Screen を1つ出して待つ Session」（`SoloSession`）で包み、確かめている中身は変えていない。`Load_failure_of_screen_called_alone_restores_lower_views` は、`Load_failure_of_first_screen_ends_session_and_restores_lower_views` に名前を変えた。書き直したテストが守っている `経緯:` の所は、壊すと落ちることを、もう一度確かめた（`breaks.json`）。
- **仕様の5つのシナリオの題名を、`openspec/specs` で直接直した。** 「Screen を単独で呼ぶ」などの言葉を替えただけで、変更記録の差分では、題名だけを替えられないため。

## 仮決め

- 【見える】「Social Game」で、確認が出ている間は、タブも中身も替わらない。前は、キーの決定などで奥のタブに届くと、確認を閉じてタブが替わった。
- 【見える】「Social Game」と「Basic」で、画面の切り替えに失敗したときは、ログに出るだけで、Session は続く。前は、`RunAsync` が失敗して、Session ごと閉じた。前の中身を閉じた後に失敗すると、中身の段は空になり、枠だけが残る（プレハブを読み込めなかったときだけは、前の中身が残る）。
- 【見える】「Social Game」のクエストは、ホーム画面ではなく、アウトゲームの Session が呼ぶ。Screen の中から Session を呼ぶ例は、README に残した。
- 【見える】README の連打の説明は、捨てる（`IsOperating` を見る）、演出で遮る、プロジェクトの仕組みに任せる（R3 など）、待ってから始める、の4つを並べた。R3 と組み合わせた動作は、確かめていないと書いた。

## 壊してはいけないこと

- 引数の届き方と、Screen のライフサイクルの順。
- Screen の中から Session を呼べること。

## 先に確かめること

- [x] サンプルの画面の流れを、結果の無い Screen と `event` だけで書けるか — 確かめ方: 一番入り組んだ `OutGameSession`（タブ、一覧から強化まで、確認のポップアップ）を書き直し、前と同じ押し方の組み合わせで動かす。結果: 書けた。画面が切り替わる途中に決定を送る28通りは、前と同じ結果。確認を出したまま「ホームへ戻る」20通りは、どれも止まらず、例外も出ない（前は、20通りのうち2通りで、強化の画面が例外をログに出していた）
- [x] 前の操作が終わるのを `UniTask.WaitWhile` で待つ書き方が、2つの流れが同時に待っていても動くか — 確かめ方: PlayMode のテストで、同時に待たせる。結果: 同時に待つだけなら動く。上に Session がいる間は断られるので、`IsTop` も見る形に直した

## 別の AI のレビュー

差分、要件、仕様、この記録だけを渡して、1回見てもらった。直した物:

- 確認の答えが、別の操作の途中に来ると、閉じる操作が断られて、答えが捨てられ、確認が出たまま残る。サンプルだけでは起きないが、README の知らせの例と組み合わせると起きる。README とサンプルの3か所で、閉じる前に待つようにした。テスト `Popup_answered_during_another_operation_closes_after_it` を足した。
- 待っている Screen が先に閉じると、待つ側が止まったままになる。README に、`screen.LifetimeToken` を付けると書いた。
- フックの中で出した知らせの続きは、操作の途中に走る。README に書いた。
- `CancelAfter` のトークンを渡すと、続きが別のスレッドで走る。README に、`CancelAfterSlim` を使うと書いた。
- README の「画面はそのまま使えます」が、切り替えの失敗では正しくなかった。直して、仮決めにも書いた。
- README の、待つメソッドを画面に書く形の勧め方を、「答えが1つ決まったら閉じる小さな画面」に絞った。
- 一度も出なかった Screen のテストで、もう片方の Screen も見るようにした。古い言葉（`AloneMode`、仕様の「Screen を呼んで」）と、伝わりにくい見出しを直した。「先に確かめること」に結果を書いた。

直さなかった物:

- `ConfirmScreen` は、消した「結果を持つ Screen」の小さな作り直しに近い、という指摘。共通の基底クラスではなく、その画面だけの物なので残した。人間にも、答えを待つ小さなメソッドは見せてある。
- 仕様の「Session に起きたことは、決まった順で…」は、ほかの Requirement と重なる。README の表と同じ並びで、全体を1つのテストで見るために残し、重なっていることを書いた。
- テストの名前 `Lower_stays_hidden_between_screens_called_by_session_without_views`。意味は通るので、変えていない。

## 確かめていないこと

- `RunAsync` が、別の操作の途中に終わったとき、「前の操作を待ってから出す」流れには、キャンセルではなく `ScreenOperationException` が届くことがある（1回だけ試して、3通りの時期のうち1つで起きた）。Session が閉じ始めたことを、公開の物からは見分けられないため。起きても、何も出ず、例外がログに出るだけ。
- R3 と組み合わせた動作。README にも、確かめていないと書いた。
- 実機での動作と、本物の指やパッドの入力。サンプルは、エディタで、押下と決定のイベントを送って確かめた。
- 連打などの押し方の、全部の組み合わせ（168通り）。次の変更（Session から `RunAsync` を無くす）の後に、まとめて確かめる。

## Capabilities

### New Capabilities

### Modified Capabilities

- `layer`: Screen の結果に関わる動作を消す
- `session`: Screen を単独で呼ぶ動作を消し、前の操作を待つ書き方を足す
