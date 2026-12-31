using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Lilja.ScreenManagement
{
    /// <summary>
    /// Session を積む場所と、共通の設定（既定の演出、アセットの読み込み方）をまとめたもの。
    /// ルートの Session を呼ぶたび（<see cref="SessionRoot"/>）に、基盤が1つ作る。外からは作れず、ここから Session を呼ぶこともできない。
    /// Session と Screen の <c>Context</c> から、今の状態を読める。
    /// </summary>
    public sealed class SessionContext
    {
        private SessionContext()
        {
            PrefabCache = new PrefabCache(() => _prefabProvider);
        }

        /// <summary>
        /// 新しいコンテキストを作る。設定は、ここで写し取る。後から設定を書き換えても、動いているコンテキストには届かない。
        /// </summary>
        internal static SessionContext Create(SessionOptions options)
        {
            return new SessionContext
            {
                Transition = options?.Transition,
                _prefabProvider = options?.PrefabProvider ?? new ResourcesPrefabProvider(),
                _sceneLoader = options?.SceneLoader ?? new DefaultSceneLoader(),
                AlwaysUnloadBelow = options?.AlwaysUnloadBelow ?? false,
            };
        }

        /// <summary>
        /// Session を呼ぶとき・閉じるときに画面を覆う、既定の演出。null なら覆わない。
        /// </summary>
        public ITransition Transition { get; internal set; }

        /// <summary> プレハブの読み込み口 </summary>
        public IPrefabProvider PrefabProvider
        {
            get => _prefabProvider;
            internal set => _prefabProvider = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary> シーンの読み込み口 </summary>
        public ISceneLoader SceneLoader
        {
            get => _sceneLoader;
            internal set => _sceneLoader = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>
        /// 呼ばれている Session。下から上の順。
        /// </summary>
        public IReadOnlyList<ISession> Sessions => _sessions ??= _stack.AsReadOnly();

        /// <summary>
        /// 操作（Session を呼ぶ・閉じる、Screen を出す・閉じる）の途中かどうか。
        /// 途中に別の操作をすると <see cref="ScreenOperationException"/> になる。
        /// </summary>
        public bool IsOperating => _operation != null;

        /// <summary>
        /// 開発用。true にすると、どの Session を呼んだときも、下のビューを降ろす。
        /// 作り直せないビューを、どの呼び出しでも見つけるために使う。
        /// </summary>
        public bool AlwaysUnloadBelow { get; internal set; }

        internal List<SessionBase> Stack => _stack;

        internal SessionBase Top => _stack.Count > 0 ? _stack[^1] : null;

        /// <summary> 覆いを外している途中なら、その終わりを知らせる合図。途中でなければ null </summary>
        internal UniTaskCompletionSource Uncovering { get; set; }

        /// <summary> 基盤がアクティブなシーンを変える前に、アクティブだったシーン。シーンを持つ Session が無くなったら、ここへ戻す </summary>
        internal Scene OriginalActiveScene { get; set; }

        internal bool HasOriginalActiveScene { get; set; }

        /// <summary> 読み込んだプレハブのアセットのキャッシュ </summary>
        internal PrefabCache PrefabCache { get; }

        /// <summary> 基盤が作るシーンの名前。同じ名前では作れないので、通し番号を付ける </summary>
        internal static string NextSceneName(SessionBase session)
        {
            // 通し番号は、コンテキストをまたいで数える。コンテキストごとに数えると、コンテキストを2つ使ったときに、同じ名前になって作れない。
            // static だが、増えるだけの番号で、Play をまたいで残っても困らない
            // 経緯: session-scene / テスト: Two_contexts_can_hold_sessions_at_the_same_time
            var serial = Interlocked.Increment(ref _sceneSerial);
            return $"{session.SceneLabel}#{serial}";
        }

        /// <summary> 選択の見張りが動いているか </summary>
        internal bool IsGuardingSelection { get; set; }

        /// <summary> 見張りが最後に見た、覆われていない物への選択。覆われた物に選択が移ったときに、ここへ戻す </summary>
        internal GameObject LastAllowedSelection { get; set; }

        /// <summary> 始まった操作の通し番号。同じ操作の途中かどうかを見分けるために使う </summary>
        internal int OperationSerial { get; private set; }

        /// <summary> 今、画面を覆っている演出。覆っていなければ null </summary>
        internal ITransition Cover { get; set; }

        /// <summary>
        /// 操作を始める。別の操作の途中なら例外にする。返り値を破棄すると、操作が終わる。
        /// </summary>
        internal OperationScope BeginOperation(string name)
        {
            // 待たせずに拒む。待たせると、フックの中から操作したときに、互いに待ち合って止まる
            // 経緯: session-screen-layer / テスト: Operation_during_operation_is_rejected, Operation_from_hook_is_rejected_instead_of_hanging
            if (_operation != null)
            {
                throw new ScreenOperationException(
                    $"別の操作（{_operation}）の途中です。「{name}」は、前の操作が終わってから行ってください。ライフサイクルのフックの中からは、操作できません。"
                );
            }
            _operation = name;
            OperationSerial++;
            return new OperationScope(this);
        }

        internal readonly struct OperationScope : IDisposable
        {
            internal OperationScope(SessionContext context)
            {
                _context = context;
            }

            public void Dispose()
            {
                if (_context != null)
                {
                    _context._operation = null;
                }
            }

            private readonly SessionContext _context;
        }

        private readonly List<SessionBase> _stack = new();

        // 中のリストを、そのまま外に渡さない（書き込める型に戻せてしまう）
        private ReadOnlyCollection<SessionBase> _sessions;
        private string _operation;
        private static int _sceneSerial;
        private IPrefabProvider _prefabProvider;
        private ISceneLoader _sceneLoader;
    }
}
