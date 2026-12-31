using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace Lilja.ScreenManagement.Tests
{
    /// <summary>
    /// 呼ばれたフックを記録する Screen。引数も結果も文字列。
    /// </summary>
    public sealed class ProbeScreen : Screen<string, string>
    {
        /// <param name="name">ログに出す名前</param>
        /// <param name="log">フックを記録する先</param>
        /// <param name="handle">ビュー。省くとテスト用のビューを作る。<see cref="NoView"/> を渡すとビューなし</param>
        public ProbeScreen(string name, EventLog log, IViewHandle handle = null)
        {
            Name = name;
            _log = log;
            _handle = ReferenceEquals(handle, NoView) ? null : handle ?? new TestViewHandle();
        }

        /// <summary> ビューを持たない Screen を作るための印 </summary>
        public static readonly IViewHandle NoView = new TestViewHandle();

        public string Name { get; }

        public string Args { get; private set; }

        public TestView View => _view;

        /// <summary> テスト用のビューを使っているときの、そのハンドル </summary>
        public TestViewHandle Handle => _handle as TestViewHandle;

        public BelowMode AloneMode { get; set; } = BelowMode.Deactivate;

        public ITransition AloneTransition { get; set; }

        public Exception InitializeException { get; set; }

        public Exception ViewLoadedException { get; set; }

        public Exception EnterException { get; set; }

        public Exception ExitException { get; set; }

        public Exception DisposeException { get; set; }

        /// <summary> 設定すると、入場がこれを待つ </summary>
        public UniTaskCompletionSource EnterGate { get; set; }

        /// <summary> 設定すると、入場の中で呼ばれる </summary>
        public Func<UniTask> OnEnter { get; set; }

        /// <summary> 設定すると、ビューを読み込む直前に呼ばれ、返した物が読み込みの後に破棄される </summary>
        public Func<IDisposable> ViewLoading { get; set; }

        public bool IsDisposedProbe { get; private set; }

        /// <summary> 破棄のフックが呼ばれたスレッド </summary>
        public int DisposeThreadId { get; private set; }

        /// <summary> ビューを降ろす直前のフックが呼ばれたときに、ビューのルートがアクティブだったか </summary>
        public bool? ViewActiveAtUnload { get; private set; }

        public void Finish(string result)
        {
            Complete(result);
        }

        public void FailWith(Exception exception)
        {
            Fail(exception);
        }

        protected override IViewHandle ViewHandle => _handle;

        protected override BelowMode BelowModeWhenCalledAlone => AloneMode;

        protected override ITransition TransitionWhenCalledAlone => AloneTransition;

        protected override UniTask InitializeAsync(string args, CancellationToken cancellationToken)
        {
            Args = args;
            _log.Add($"{Name}:Initialize({args})");
            return InitializeException != null
                ? UniTask.FromException(InitializeException)
                : UniTask.CompletedTask;
        }

        protected override IDisposable OnViewLoading()
        {
            _log.Add($"{Name}:ViewLoading");
            return ViewLoading?.Invoke();
        }

        protected override void OnViewLoaded()
        {
            _log.Add($"{Name}:ViewLoaded");
            if (ViewLoadedException != null)
            {
                throw ViewLoadedException;
            }
        }

        protected override async UniTask EnterAsync(
            ScreenEnterContext context,
            CancellationToken cancellationToken
        )
        {
            _log.Add(
                context.IsViewReloaded
                    ? $"{Name}:Enter({context.Reason},reloaded)"
                    : $"{Name}:Enter({context.Reason})"
            );
            if (EnterGate != null)
            {
                await EnterGate.Task;
            }
            if (OnEnter != null)
            {
                await OnEnter();
            }
            if (EnterException != null)
            {
                throw EnterException;
            }
        }

        protected override UniTask ExitAsync(
            ScreenExitContext context,
            CancellationToken cancellationToken
        )
        {
            _log.Add($"{Name}:Exit({context.Reason})");
            return ExitException != null
                ? UniTask.FromException(ExitException)
                : UniTask.CompletedTask;
        }

        protected override void OnViewUnload()
        {
            var roots = _handle?.RootObjects;
            if (roots != null && roots.Length > 0 && roots[0] != null)
            {
                ViewActiveAtUnload = roots[0].activeSelf;
            }
            _log.Add($"{Name}:ViewUnload");
        }

        protected override void DisposeCore()
        {
            IsDisposedProbe = true;
            DisposeThreadId = Thread.CurrentThread.ManagedThreadId;
            _log.Add($"{Name}:Dispose");
            if (DisposeException != null)
            {
                throw DisposeException;
            }
        }

        [View]
        private TestView _view;

        private readonly EventLog _log;
        private readonly IViewHandle _handle;
    }

    /// <summary>
    /// 中身を関数で渡す Session。引数も結果も文字列。
    /// </summary>
    public sealed class ScriptSession : Session<string, string>
    {
        public ScriptSession(
            Func<ScriptSession, string, CancellationToken, UniTask<string>> run,
            BelowMode below = BelowMode.Deactivate,
            ITransition transition = null
        )
        {
            _run = run;
            _below = below;
            _transition = transition;
        }

        /// <summary> Layer を足す（テストから呼べるようにしたもの） </summary>
        public SessionLayer NewLayer()
        {
            return AddLayer();
        }

        /// <summary> 演出を渡して出す（テストから呼べるようにしたもの）。演出が null なら、覆わない </summary>
        public UniTask ShowWith(ITransition transition, params ScreenAssignment[] assignments)
        {
            return ShowAsync(transition, assignments);
        }

        /// <summary> 出して、結果を待って、閉じる（テストから呼べるようにしたもの） </summary>
        public UniTask<TResult> ShowAndWait<TArgs, TResult>(
            SessionLayer layer,
            Screen<TArgs, TResult> screen,
            TArgs args = default,
            CancellationToken cancellationToken = default
        )
        {
            return ShowAndWaitAsync(layer, screen, args, cancellationToken);
        }

        /// <summary> Layer の Screen を閉じる（テストから呼べるようにしたもの） </summary>
        public UniTask Close(SessionLayer layer, bool dispose = true)
        {
            return CloseAsync(layer, dispose);
        }

        /// <summary> まとめて出す（テストから呼べるようにしたもの） </summary>
        public UniTask ShowAll(params ScreenAssignment[] assignments)
        {
            return ShowAsync(assignments);
        }

        protected override BelowMode BelowMode => _below;

        protected override ITransition Transition => _transition;

        protected override UniTask<string> RunAsync(string args, CancellationToken cancellationToken)
        {
            return _run(this, args, cancellationToken);
        }

        private readonly Func<ScriptSession, string, CancellationToken, UniTask<string>> _run;
        private readonly BelowMode _below;
        private readonly ITransition _transition;
    }

    /// <summary>
    /// テストの中で、Session の操作を、Layer を主語にして書くための補助。
    /// 操作そのものは、Layer の持ち主の <see cref="ScriptSession"/> が、自分のメソッドで行う。
    /// </summary>
    public static class SessionLayerTestExtensions
    {
        public static UniTask ShowAsync<TArgs, TResult>(
            this SessionLayer layer,
            Screen<TArgs, TResult> screen,
            TArgs args = default,
            ITransition transition = null,
            bool disposePrevious = true
        )
        {
            return Owner(layer).ShowWith(transition, layer.With(screen, args, disposePrevious));
        }

        public static UniTask<TResult> CallAsync<TArgs, TResult>(
            this SessionLayer layer,
            Screen<TArgs, TResult> screen,
            TArgs args = default,
            CancellationToken cancellationToken = default
        )
        {
            return Owner(layer).ShowAndWait(layer, screen, args, cancellationToken);
        }

        public static UniTask CloseAsync(this SessionLayer layer, bool dispose = true)
        {
            return Owner(layer).Close(layer, dispose);
        }

        private static ScriptSession Owner(SessionLayer layer)
        {
            return (ScriptSession)layer.Session;
        }
    }

    /// <summary>
    /// 覆う・外すを記録する演出。
    /// </summary>
    public sealed class RecordingTransition : ITransition
    {
        public RecordingTransition(EventLog log, string name = "Transition")
        {
            _log = log;
            _name = name;
        }

        /// <summary> 今、覆っているか </summary>
        public bool IsCovering { get; private set; }

        public UniTask OutAsync(CancellationToken cancellationToken)
        {
            IsCovering = true;
            _log.Add($"{_name}:Out");
            return UniTask.CompletedTask;
        }

        public UniTask InAsync(CancellationToken cancellationToken)
        {
            IsCovering = false;
            _log.Add($"{_name}:In");
            return UniTask.CompletedTask;
        }

        private readonly EventLog _log;
        private readonly string _name;
    }

    /// <summary>
    /// Canvas を持つビューを作るハンドル。描画の順のテストに使う。
    /// </summary>
    public sealed class CanvasViewHandle : IViewHandle
    {
        public CanvasViewHandle(int canvasCount = 1)
        {
            _canvasCount = canvasCount;
        }

        public IReadOnlyList<Canvas> Canvases => _canvases;

        public GameObject[] RootObjects => _rootObjects;

        public bool IsLoaded => _root != null;

        public void Initialize(Type ownerType) { }

        public UniTask PreloadAsync(IViewLoadContext context, CancellationToken cancellationToken)
        {
            return UniTask.CompletedTask;
        }

        public UniTask LoadAsync(IViewLoadContext context, CancellationToken cancellationToken)
        {
            _root = new GameObject("CanvasView");
            _root.AddComponent<TestView>();
            _canvases.Clear();
            for (var i = 0; i < _canvasCount; i++)
            {
                var child = new GameObject($"Canvas{i}", typeof(RectTransform));
                child.transform.SetParent(_root.transform, false);
                var canvas = child.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = i;
                _canvases.Add(canvas);
            }
            _rootObjects = new[] { _root };
            _createdRoots.Add(_root);
            return UniTask.CompletedTask;
        }

        public UniTask UnloadAsync(CancellationToken cancellationToken)
        {
            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root);
                _root = null;
            }
            _canvases.Clear();
            _rootObjects = Array.Empty<GameObject>();
            return UniTask.CompletedTask;
        }

        public static void DestroyLeftovers()
        {
            foreach (var root in _createdRoots)
            {
                if (root != null)
                {
                    UnityEngine.Object.Destroy(root);
                }
            }
            _createdRoots.Clear();
        }

        private static readonly List<GameObject> _createdRoots = new();

        private readonly int _canvasCount;
        private readonly List<Canvas> _canvases = new();
        private GameObject _root;
        private GameObject[] _rootObjects = Array.Empty<GameObject>();
    }

    /// <summary>
    /// 画面いっぱいの、入力の当たり判定を持つビューを作るハンドル。入力がどこに届くかのテストに使う。
    /// </summary>
    public sealed class RaycastViewHandle : IViewHandle
    {
        /// <param name="name">当たり判定を持つ物の名前</param>
        /// <param name="raycastTarget">当たり判定を有効にするか</param>
        /// <param name="camera">渡すと、このカメラに描く Canvas にする。省くと、画面に直接描く Canvas</param>
        public RaycastViewHandle(string name, bool raycastTarget = true, Camera camera = null)
        {
            _name = name;
            _raycastTarget = raycastTarget;
            _camera = camera;
        }

        /// <summary> 当たり判定を持つ物 </summary>
        public GameObject Target { get; private set; }

        public GameObject[] RootObjects => _rootObjects;

        public bool IsLoaded => _root != null;

        public void Initialize(Type ownerType) { }

        public UniTask PreloadAsync(IViewLoadContext context, CancellationToken cancellationToken)
        {
            return UniTask.CompletedTask;
        }

        public UniTask LoadAsync(IViewLoadContext context, CancellationToken cancellationToken)
        {
            _root = new GameObject(_name + "Canvas", typeof(RectTransform));
            _root.AddComponent<TestView>();
            var canvas = _root.AddComponent<Canvas>();
            if (_camera != null)
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = _camera;
                canvas.planeDistance = 1f;
            }
            else
            {
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            }
            _root.AddComponent<GraphicRaycaster>();

            var target = new GameObject(_name, typeof(RectTransform));
            Target = target;
            target.transform.SetParent(_root.transform, false);
            var rect = (RectTransform)target.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.sizeDelta = Vector2.zero;
            var image = target.AddComponent<Image>();
            image.raycastTarget = _raycastTarget;

            _rootObjects = new[] { _root };
            _createdRoots.Add(_root);
            return UniTask.CompletedTask;
        }

        public UniTask UnloadAsync(CancellationToken cancellationToken)
        {
            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root);
                _root = null;
            }
            _rootObjects = Array.Empty<GameObject>();
            return UniTask.CompletedTask;
        }

        public static void DestroyLeftovers()
        {
            foreach (var root in _createdRoots)
            {
                if (root != null)
                {
                    UnityEngine.Object.Destroy(root);
                }
            }
            _createdRoots.Clear();
        }

        private static readonly List<GameObject> _createdRoots = new();

        private readonly string _name;
        private readonly bool _raycastTarget;
        private readonly Camera _camera;
        private GameObject _root;
        private GameObject[] _rootObjects = Array.Empty<GameObject>();
    }

    /// <summary>
    /// 読み込んでも、ルートの GameObject を1つも作らないビューのハンドル。
    /// </summary>
    public sealed class RootlessViewHandle : IViewHandle
    {
        public GameObject[] RootObjects => Array.Empty<GameObject>();

        public bool IsLoaded { get; private set; }

        public void Initialize(Type ownerType) { }

        public UniTask PreloadAsync(IViewLoadContext context, CancellationToken cancellationToken)
        {
            return UniTask.CompletedTask;
        }

        public UniTask LoadAsync(IViewLoadContext context, CancellationToken cancellationToken)
        {
            IsLoaded = true;
            return UniTask.CompletedTask;
        }

        public UniTask UnloadAsync(CancellationToken cancellationToken)
        {
            IsLoaded = false;
            return UniTask.CompletedTask;
        }
    }

    /// <summary>
    /// 先読みで失敗するビューのハンドル。
    /// </summary>
    public sealed class PreloadFailingViewHandle : IViewHandle
    {
        public PreloadFailingViewHandle(Exception exception)
        {
            _exception = exception;
        }

        public GameObject[] RootObjects => Array.Empty<GameObject>();

        public bool IsLoaded => false;

        public void Initialize(Type ownerType) { }

        public UniTask PreloadAsync(IViewLoadContext context, CancellationToken cancellationToken)
        {
            return UniTask.FromException(_exception);
        }

        public UniTask LoadAsync(IViewLoadContext context, CancellationToken cancellationToken)
        {
            return UniTask.FromException(_exception);
        }

        public UniTask UnloadAsync(CancellationToken cancellationToken)
        {
            return UniTask.CompletedTask;
        }

        private readonly Exception _exception;
    }

    /// <summary>
    /// ルートを2つ持つビューを作るハンドル。片方は、最初から非アクティブにしてある。
    /// </summary>
    public sealed class TwoRootViewHandle : IViewHandle
    {
        public GameObject Main { get; private set; }

        public GameObject Hidden { get; private set; }

        public GameObject[] RootObjects => _rootObjects;

        public bool IsLoaded => Main != null;

        public void Initialize(Type ownerType) { }

        public UniTask PreloadAsync(IViewLoadContext context, CancellationToken cancellationToken)
        {
            return UniTask.CompletedTask;
        }

        public UniTask LoadAsync(IViewLoadContext context, CancellationToken cancellationToken)
        {
            Main = new GameObject("Main");
            Main.AddComponent<TestView>();
            Hidden = new GameObject("Hidden");
            Hidden.SetActive(false);
            _rootObjects = new[] { Main, Hidden };
            return UniTask.CompletedTask;
        }

        public UniTask UnloadAsync(CancellationToken cancellationToken)
        {
            if (Main != null)
            {
                UnityEngine.Object.Destroy(Main);
                UnityEngine.Object.Destroy(Hidden);
                Main = null;
                Hidden = null;
            }
            _rootObjects = Array.Empty<GameObject>();
            return UniTask.CompletedTask;
        }

        private GameObject[] _rootObjects = Array.Empty<GameObject>();
    }

    /// <summary>
    /// 記録した順を確かめる補助。
    /// </summary>
    public static class EventLogExtensions
    {
        /// <summary> 最初に出てくる位置。無ければ -1 </summary>
        public static int IndexOf(this EventLog log, string entry)
        {
            for (var i = 0; i < log.Entries.Count; i++)
            {
                if (log.Entries[i] == entry)
                {
                    return i;
                }
            }
            return -1;
        }

        /// <summary> 最後に出てくる位置。無ければ -1 </summary>
        public static int LastIndexOf(this EventLog log, string entry)
        {
            for (var i = log.Entries.Count - 1; i >= 0; i--)
            {
                if (log.Entries[i] == entry)
                {
                    return i;
                }
            }
            return -1;
        }

        /// <summary>
        /// 渡した項目が、この順で（間に別の項目があってもよい）出てくることを確かめる。
        /// </summary>
        public static void AssertOrder(this EventLog log, params string[] entries)
        {
            var position = -1;
            foreach (var entry in entries)
            {
                var found = -1;
                for (var i = position + 1; i < log.Entries.Count; i++)
                {
                    if (log.Entries[i] == entry)
                    {
                        found = i;
                        break;
                    }
                }
                if (found < 0)
                {
                    NUnit.Framework.Assert.Fail(
                        $"「{entry}」が、期待した順で出てきません。期待: {string.Join(", ", entries)}\n実際: {log}"
                    );
                }
                position = found;
            }
        }
    }
}
