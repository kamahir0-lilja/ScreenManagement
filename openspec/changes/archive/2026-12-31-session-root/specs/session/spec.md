## ADDED Requirements

### Requirement: 一番下の Session は、専用の入口で呼ぶ

一番下の Session（ルート）は、専用の入口（`SessionRoot.RunAsync`）で呼ばなければならない（MUST）。入口は、呼ぶたびに、Session を積む場所（コンテキスト）を新しく作る。コンテキストは、外から作れず、Session を呼ぶ側として渡すこともできない。積まれている Session の上に呼べるのは、先頭の Session と、その Screen だけ。設定は、呼んだ時点で写し取り、動いている間は外から変えられない。Screen を単独で、ルートとして呼ぶこともできる。（要件: C1）

#### Scenario: ルートを呼び、閉じた後に、もう一度呼ぶ

- **WHEN** 設定を渡して Session をルートとして呼び、その中で Screen を出して、結果を返す。途中で、渡した設定を書き換える。閉じた後に、別の Session を、同じ設定でルートとして呼ぶ
- **THEN** 引数と結果が届く。書き換えた設定は、動いているコンテキストには届かない。ルートが閉じると、何も積まれていない。2回目は、新しいコンテキストで動く
- **検証**: 自動 Root_session_runs_with_its_own_context

#### Scenario: Screen を単独で、ルートとして呼ぶ

- **WHEN** Screen をルートとして呼び、Screen が結果を出す
- **THEN** Screen が出て、結果が届く
- **検証**: 自動 Root_screen_runs_alone

#### Scenario: Session が積まれているコンテキストで、ルートを呼ぶ

- **WHEN** Session が積まれているコンテキストで、もう1つルートを呼ぼうとする
- **THEN** 例外になる。積まれている Session には、何も届かない
- **検証**: 自動 Root_cannot_be_run_on_context_with_sessions

#### Scenario: コンテキストの公開の形

- **WHEN** コンテキストの型を調べる
- **THEN** Session を呼ぶ側の型ではない。公開のコンストラクタも、作る公開のメソッドも無い。公開の、書き込めるプロパティも無い
- **検証**: 自動 Context_is_not_a_caller_and_cannot_be_created_from_outside
