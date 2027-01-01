using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Lilja.ScreenManagement
{
    /// <summary> ルートの Session を呼ぶたびに1つできる、Session のスタックと、共通の設定 </summary>
    public sealed class SessionContext
    {
        /// <summary> 画面を隠す、既定の演出。null なら隠さない </summary>
        public ITransition Transition { get; }

        /// <summary> プレハブのローダー </summary>
        public IPrefabLoader PrefabLoader { get; }

        /// <summary> シーンのローダー </summary>
        public ISceneLoader SceneLoader { get; }

        /// <summary> スタックにある Session。奥から手前の順 </summary>
        public IReadOnlyList<SessionBase> Sessions { get; }

        /// <summary> 操作（Session を呼ぶ・閉じる、Screen を出す・閉じる）の途中か </summary>
        public bool IsOperating => _operation != null;

        private readonly List<SessionCore> _stack = new();
        private readonly List<SessionBase> _sessions = new();
        private string _operation;
        private static int _sceneSerial;

        internal IReadOnlyList<SessionCore> Stack => _stack;

        internal SessionCore Top => _stack.Count > 0 ? _stack[^1] : null;

        internal PrefabCache PrefabCache { get; }

        /// <summary> 始まった操作の通し番号 </summary>
        internal int OperationSerial { get; private set; }

        /// <summary> 今の操作の通し番号。操作の途中でなければ 0 </summary>
        internal int RunningOperationSerial => IsOperating ? OperationSerial : 0;

        /// <summary> 今、画面を隠している演出。隠していなければ null </summary>
        internal ITransition HidingTransition { get; set; }

        /// <summary> 隠した画面を見せる演出の途中なら、その終わりの合図。途中でなければ null </summary>
        internal UniTaskCompletionSource TransitioningIn { get; set; }

        /// <summary> 基盤が変える前に、アクティブだったシーン。変えていなければ null </summary>
        internal Scene? OriginalActiveScene { get; set; }

        internal bool IsGuardingSelection { get; set; }

        /// <summary> 最後に見た、最前面の Session での選択 </summary>
        internal GameObject LastAllowedSelection { get; set; }

        internal SessionContext(SessionOptions options)
        {
            Transition = options?.Transition;
            PrefabLoader = options?.PrefabLoader ?? new ResourcesPrefabLoader();
            SceneLoader = options?.SceneLoader ?? new DefaultSceneLoader();
            PrefabCache = new PrefabCache(PrefabLoader);
            // 書き込める型に戻せないように、包んで見せる
            Sessions = new ReadOnlyCollection<SessionBase>(_sessions);
        }

        internal void Push(SessionCore session)
        {
            _stack.Add(session);
            _sessions.Add(session.Owner);
        }

        internal void Remove(SessionCore session)
        {
            _stack.Remove(session);
            _sessions.Remove(session.Owner);
        }

        /// <summary> スタックの一番手前に重ねる Layer を作る。シーンにも、足す Layer にも使う。Session に持たせるのは、呼んだ側 </summary>
        internal SessionLayer CreateFrontLayer(SessionBase session)
        {
            // 経緯: unify-session-layer / テスト: Canvas_order_follows_layer_number_across_sessions
            var number = Top == null ? 0 : Top.FrontLayer.Number + 1;
            // 経緯: unify-session-layer / テスト: Session_can_add_layers_up_to_the_total_limit, Session_cannot_be_called_when_no_layer_number_is_left
            if (number > CanvasOrder.MaxLayerNumber)
            {
                throw new ScreenOperationException(
                    $"Layer を使い切りました。スタックにある Session のシーンと、足した Layer は、合わせて {CanvasOrder.MaxLayerNumber + 1} までです。"
                );
            }

            return new SessionLayer(session, number);
        }

        /// <summary> 操作を始める。別の操作の途中なら例外。戻り値の Dispose で終わる </summary>
        // 待たせずに拒む。待たせると、フックの中から操作したときに、互いに待ち合って止まる
        // 経緯: session-screen-layer / テスト: Operation_from_hook_is_rejected_instead_of_hanging
        internal OperationScope BeginOperation(string name)
        {
            if (_operation != null)
            {
                throw new ScreenOperationException(
                    $"別の操作（{_operation}）の途中です。「{name}」は、前の操作が終わってから行ってください。フックの中からは、操作できません。"
                );
            }

            _operation = name;
            OperationSerial++;
            return new OperationScope(this);
        }

        // コンテキストをまたいで数える。同じ名前のシーンは、作れないため
        // 経緯: session-scene / テスト: Two_contexts_can_hold_sessions_at_the_same_time
        internal static string NextSceneName(string label) =>
            $"{label}#{Interlocked.Increment(ref _sceneSerial)}";

        internal readonly struct OperationScope : IDisposable
        {
            private readonly SessionContext _context;

            public OperationScope(SessionContext context)
            {
                _context = context;
            }

            public void Dispose() => _context._operation = null;
        }
    }
}
