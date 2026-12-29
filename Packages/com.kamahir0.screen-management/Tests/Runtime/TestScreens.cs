using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Lilja.ScreenManagement.Tests
{
    /// <summary>
    /// テスト用の画面が共通で持つ記録係。呼ばれたライフサイクルを記録し、指定された例外を投げる。
    /// </summary>
    public sealed class ScreenProbe
    {
        public ScreenProbe(string name, EventLog log, bool unloadsAncestors)
        {
            Name = name;
            Log = log;
            Handle = new TestViewHandle(unloadsAncestors);
        }

        public string Name { get; }

        public EventLog Log { get; }

        public TestViewHandle Handle { get; }

        /// <summary> InitializeAsync で受け取った引数 </summary>
        public string Args { get; private set; }

        public int ViewLoadedCount { get; private set; }

        public int ViewUnloadCount { get; private set; }

        public bool IsDisposed { get; private set; }

        /// <summary> 設定すると、InitializeAsync がこの例外を投げる </summary>
        public Exception InitializeException { get; set; }

        /// <summary> 設定すると、EnterAsync がこの例外を投げる </summary>
        public Exception EnterException { get; set; }

        /// <summary> 設定すると、ExitAsync がこの例外を投げる </summary>
        public Exception ExitException { get; set; }

        public UniTask Initialize(string args)
        {
            Args = args;
            Log.Add($"{Name}.Initialize");
            if (InitializeException != null)
            {
                throw InitializeException;
            }
            return UniTask.CompletedTask;
        }

        public UniTask Enter(EnterContext context)
        {
            Log.Add($"{Name}.Enter({context.EnterType})");
            if (EnterException != null)
            {
                throw EnterException;
            }
            return UniTask.CompletedTask;
        }

        public UniTask Exit(ExitContext context)
        {
            Log.Add($"{Name}.Exit({context.ExitType})");
            if (ExitException != null)
            {
                throw ExitException;
            }
            return UniTask.CompletedTask;
        }

        public void ViewLoaded(TestView view)
        {
            ViewLoadedCount++;
            Log.Add($"{Name}.ViewLoaded");
            // 実際の画面でよくある書き方（ビューのイベントを購読する）を模す
            view.enabled = true;
        }

        public void ViewUnload(TestView view)
        {
            ViewUnloadCount++;
            Log.Add($"{Name}.ViewUnload");
            // 実際の画面でよくある書き方（ビューのイベント購読を外す）を模す。
            // ビューが無い状態で呼ばれると NullReferenceException になる。
            view.enabled = false;
        }

        public void Dispose()
        {
            IsDisposed = true;
            Log.Add($"{Name}.Dispose");
        }
    }

    /// <summary>
    /// テスト用の「呼んで結果を待つ」画面。
    /// </summary>
    public sealed class TestScreen : AwaitableGameScreen<string, string>
    {
        public TestScreen(string name, EventLog log, bool unloadsAncestors = false)
        {
            Probe = new ScreenProbe(name, log, unloadsAncestors);
        }

        public ScreenProbe Probe { get; }

        public TestViewHandle Handle => Probe.Handle;

        public TestView View => _view;

        /// <summary> 結果を返して画面を閉じる </summary>
        public void Finish(string result)
        {
            Complete(result);
        }

        protected override IViewHandle ViewHandle => Probe.Handle;

        protected override UniTask InitializeAsync(string args, CancellationToken cancellationToken)
        {
            return Probe.Initialize(args);
        }

        protected override UniTask EnterAsync(
            EnterContext context,
            CancellationToken cancellationToken
        )
        {
            return Probe.Enter(context);
        }

        protected override UniTask ExitAsync(
            ExitContext context,
            CancellationToken cancellationToken
        )
        {
            return Probe.Exit(context);
        }

        protected override void OnViewLoaded()
        {
            Probe.ViewLoaded(_view);
        }

        protected override void OnViewUnload()
        {
            Probe.ViewUnload(_view);
        }

        protected override void DisposeCore()
        {
            Probe.Dispose();
        }

        [View]
        private TestView _view;
    }

    /// <summary>
    /// テスト用の、グループ内で切り替える画面。
    /// </summary>
    public sealed class TestGroupScreen : GameScreen<string>
    {
        public TestGroupScreen(string name, EventLog log, bool unloadsAncestors = false)
        {
            Probe = new ScreenProbe(name, log, unloadsAncestors);
        }

        public ScreenProbe Probe { get; }

        public TestView View => _view;

        protected override IViewHandle ViewHandle => Probe.Handle;

        protected override UniTask InitializeAsync(string args, CancellationToken cancellationToken)
        {
            return Probe.Initialize(args);
        }

        protected override UniTask EnterAsync(
            EnterContext context,
            CancellationToken cancellationToken
        )
        {
            return Probe.Enter(context);
        }

        protected override UniTask ExitAsync(
            ExitContext context,
            CancellationToken cancellationToken
        )
        {
            return Probe.Exit(context);
        }

        protected override void OnViewLoaded()
        {
            Probe.ViewLoaded(_view);
        }

        protected override void OnViewUnload()
        {
            Probe.ViewUnload(_view);
        }

        protected override void DisposeCore()
        {
            Probe.Dispose();
        }

        [View]
        private TestView _view;
    }

    /// <summary>
    /// テスト用のグループ。キーごとに <see cref="TestGroupScreen"/> を作り、作った画面を覚えておく。
    /// </summary>
    public sealed class TestGroup
    {
        public TestGroup(EventLog log, params string[] keys)
        {
            Group = GameScreenGroup.Create(builder =>
            {
                foreach (var key in keys)
                {
                    var capturedKey = key;
                    builder.Register<TestGroupScreen, string>(
                        capturedKey,
                        () =>
                        {
                            var screen = new TestGroupScreen(capturedKey, log);
                            if (_setups.TryGetValue(capturedKey, out var setup))
                            {
                                setup.Invoke(screen);
                            }
                            _created.Add(screen);
                            return screen;
                        }
                    );
                }
            });
        }

        public GameScreenGroup Group { get; }

        /// <summary> これまでに作られた画面（古い順） </summary>
        public IReadOnlyList<TestGroupScreen> Created => _created;

        /// <summary> 指定キーの画面が作られた直後に行う設定を登録する </summary>
        public void Setup(string key, Action<TestGroupScreen> setup)
        {
            _setups[key] = setup;
        }

        /// <summary> 指定キーで最後に作られた画面を返す </summary>
        public TestGroupScreen Latest(string key)
        {
            for (var i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i].Probe.Name == key)
                {
                    return _created[i];
                }
            }
            return null;
        }

        private readonly List<TestGroupScreen> _created = new();
        private readonly Dictionary<string, Action<TestGroupScreen>> _setups = new();
    }

    /// <summary>
    /// テスト用のフロー。ビューのロード・アンロードの通知回数を数える。
    /// </summary>
    public sealed class CountingFlow : GameFlow<string, string>
    {
        public CountingFlow(
            Func<GameScreenContext, string, CancellationToken, UniTask<string>> runAsync
        )
        {
            _runAsync = runAsync;
        }

        public int ViewLoadedCount { get; private set; }

        public int ViewUnloadCount { get; private set; }

        protected override UniTask<string> RunAsync(
            GameScreenContext context,
            string args,
            CancellationToken cancellationToken
        )
        {
            return _runAsync(context, args, cancellationToken);
        }

        protected override void OnViewLoaded()
        {
            ViewLoadedCount++;
        }

        protected override void OnViewUnload()
        {
            ViewUnloadCount++;
        }

        private readonly Func<
            GameScreenContext,
            string,
            CancellationToken,
            UniTask<string>
        > _runAsync;
    }
}
