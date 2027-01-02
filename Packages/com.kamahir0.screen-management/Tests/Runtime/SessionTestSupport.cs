#nullable enable
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

namespace Lilja.ScreenManagement.Tests
{
    /// <summary>
    /// 起きたことを記録する Screen。プレハブは、<see cref="TestPrefabs"/> のキーで指定する。
    /// </summary>
    public sealed class ProbeScreen : Screen<string, string>
    {
        /// <param name="name">記録に出す名前</param>
        /// <param name="log">記録先</param>
        /// <param name="prefabKey">プレハブのキー。<see cref="NoPrefab"/> を渡すと、プレハブを持たない</param>
        public ProbeScreen(string name, EventLog log, string? prefabKey = TestPrefabs.Probe)
        {
            Name = name;
            _log = log;
            _prefabKey = prefabKey;
        }

        /// <summary> プレハブを持たない Screen にするための指定 </summary>
        public const string? NoPrefab = null;

        public string Name { get; }

        public string? Args { get; private set; }

        /// <summary> プレハブのキー。プレハブを持たない Screen なら例外 </summary>
        public string Key =>
            _prefabKey ?? throw new InvalidOperationException("プレハブを持たない Screen です。");

        /// <summary> プレハブのインスタンスのルート。無ければ null </summary>
        public GameObject? Root => PrefabInstance;

        /// <summary> インスタンスの中の <see cref="TestView"/>。インスタンスが無ければ null </summary>
        public TestView? View => PrefabInstance != null ? Require<TestView>() : null;

        /// <summary> インスタンスの中の、名前で探した子 </summary>
        public GameObject Child(string childName)
        {
            return Require<Transform>().Find(childName).gameObject;
        }

        /// <summary> インスタンスの中の Canvas。並び順どおり </summary>
        public Canvas[] Canvases => Require<Transform>().GetComponentsInChildren<Canvas>(true);

        /// <summary> コンポーネントを型で受け取る（テストから呼べるようにしたもの） </summary>
        public T Part<T>()
            where T : class
        {
            return Require<T>();
        }

        public BelowMode AloneMode { get; set; } = BelowMode.Deactivate;

        public ITransition? AloneTransition { get; set; }

        public Exception? InitializeException { get; set; }

        /// <summary> 生成した直後のフックで投げる例外 </summary>
        public Exception? InstantiatedException { get; set; }

        public Exception? EnterException { get; set; }

        public Exception? ExitException { get; set; }

        public Exception? DisposeException { get; set; }

        /// <summary> これが入っていると、入場は、完了されるまで終わらない </summary>
        public UniTaskCompletionSource? EnterGate { get; set; }

        public Func<UniTask>? OnEnter { get; set; }

        /// <summary> 生成した直後のフックで呼ぶ処理 </summary>
        public Action? OnInstantiated { get; set; }

        public bool IsDisposedProbe { get; private set; }

        public int DisposeThreadId { get; private set; }

        /// <summary> 破棄する直前のフックの時点で、インスタンスがアクティブだったか </summary>
        public bool? ActiveAtUnload { get; private set; }

        /// <summary> 生成した直後のフックの時点で、インスタンスがいたシーンの名前 </summary>
        public string? SceneAtLoaded { get; private set; }

        public void Finish(string result)
        {
            Complete(result);
        }

        public void FailWith(Exception exception)
        {
            Fail(exception);
        }

        protected override string? GetPrefabKey(string args) => _prefabKey;

        protected override BelowMode BelowModeWhenCalledAlone => AloneMode;

        protected override ITransition? TransitionWhenCalledAlone => AloneTransition;

        protected override UniTask InitializeAsync(string args, CancellationToken cancellationToken)
        {
            Args = args;
            _log.Add($"{Name}:Initialize({args})");
            return InitializeException != null
                ? UniTask.FromException(InitializeException)
                : UniTask.CompletedTask;
        }

        protected override void OnPrefabInstantiated()
        {
            SceneAtLoaded = Require<Transform>().gameObject.scene.name;
            OnInstantiated?.Invoke();
            if (InstantiatedException != null)
            {
                throw InstantiatedException;
            }
            _log.Add($"{Name}:Instantiated");
        }

        protected override async UniTask EnterAsync(
            ScreenEnterContext context,
            CancellationToken cancellationToken
        )
        {
            _log.Add(
                context.IsReloaded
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

        protected override void OnPrefabInstanceDestroy()
        {
            if (PrefabInstance != null)
            {
                ActiveAtUnload = PrefabInstance.activeSelf;
            }
            _log.Add($"{Name}:InstanceDestroy");
        }

        protected override void DisposeCore()
        {
            IsDisposedProbe = true;
            DisposeThreadId = Environment.CurrentManagedThreadId;
            _log.Add($"{Name}:Dispose");
            if (DisposeException != null)
            {
                throw DisposeException;
            }
        }

        private readonly EventLog _log;
        private readonly string? _prefabKey;
    }

    /// <summary>
    /// 中身を、渡した関数で動かす Session。シーンの名前を渡すと、そのシーンを持つ。
    /// </summary>
    public sealed class ScriptSession : Session<string, string>
    {
        public ScriptSession(
            Func<ScriptSession, string, CancellationToken, UniTask<string>> run,
            BelowMode below = BelowMode.Deactivate,
            ITransition? transition = null,
            string? scene = null,
            EventLog? log = null,
            string name = "Session"
        )
        {
            _run = run;
            _below = below;
            _transition = transition;
            _scene = scene;
            _log = log;
            Name = name;
        }

        public string Name { get; }

        public Exception? SceneLoadedException { get; set; }

        /// <summary> 次の段を読む（テストから呼べるようにしたもの） </summary>
        public Layer ReadNextLayer() => NextLayer;

        /// <summary> 呼ぶたびに、1つずつ手前の段を返す。前に返した段に、まだ何も出していなくても、重ならない </summary>
        public TestLayer NewLayer()
        {
            var next = NextLayer;
            if (_lastLayer is { } last && last.Number >= next.Number)
            {
                next = last.Next;
            }

            _lastLayer = next;
            return new TestLayer(this, next);
        }

        /// <summary> 1つの Layer に出す（テストから呼べるようにしたもの） </summary>
        public UniTask Show<TArgs, TResult>(
            Layer layer,
            Screen<TArgs, TResult> screen,
            TArgs args = default!
        )
        {
            return ShowAsync(layer, screen, args);
        }

        /// <summary> まとめて出す（テストから呼べるようにしたもの） </summary>
        public UniTask ShowAll(params ScreenAssignment[] assignments)
        {
            return ShowAsync(assignments);
        }

        /// <summary> 演出を渡して出す（テストから呼べるようにしたもの）。演出が null なら、隠さない </summary>
        public UniTask ShowWith(ITransition? transition, params ScreenAssignment[] assignments)
        {
            return ShowAsync(transition, assignments);
        }

        /// <summary> 出して、結果を待って、閉じる（テストから呼べるようにしたもの） </summary>
        public UniTask<TResult> ShowAndWait<TArgs, TResult>(
            Layer layer,
            Screen<TArgs, TResult> screen,
            TArgs args = default!,
            CancellationToken cancellationToken = default
        )
        {
            return ShowAndWaitAsync(layer, screen, args, cancellationToken);
        }

        /// <summary> Layer の Screen を閉じる（テストから呼べるようにしたもの） </summary>
        public UniTask Close(Layer layer)
        {
            return CloseScreenAsync(layer);
        }

        /// <summary> シーンの中のコンポーネントを、型で受け取る（テストから呼べるようにしたもの） </summary>
        public T Part<T>()
            where T : class
        {
            return Require<T>();
        }

        /// <summary> キーを指定して先読みする（テストから呼べるようにしたもの） </summary>
        public IDisposable PreloadKey(params string[] prefabKeys)
        {
            return PreloadPrefabs(prefabKeys);
        }

        protected override BelowMode BelowMode => _below;

        protected override ITransition? Transition => _transition;

        protected override string? GetSceneName(string args) => _scene;

        protected override void OnSceneLoaded()
        {
            _log?.Add($"{Name}:SceneLoaded");
            if (SceneLoadedException != null)
            {
                throw SceneLoadedException;
            }
        }

        protected override void OnSceneUnload()
        {
            _log?.Add($"{Name}:SceneUnload");
        }

        protected override UniTask OnPausedAsync()
        {
            _log?.Add($"{Name}:Paused");
            return UniTask.CompletedTask;
        }

        protected override UniTask OnResumedAsync(
            bool isSceneReloaded,
            CancellationToken cancellationToken
        )
        {
            _log?.Add(isSceneReloaded ? $"{Name}:Resumed(reloaded)" : $"{Name}:Resumed");
            return UniTask.CompletedTask;
        }

        protected override UniTask<string> RunAsync(
            string args,
            CancellationToken cancellationToken
        )
        {
            return _run(this, args, cancellationToken);
        }

        private Layer? _lastLayer;

        private readonly Func<ScriptSession, string, CancellationToken, UniTask<string>> _run;
        private readonly BelowMode _below;
        private readonly ITransition? _transition;
        private readonly string? _scene;
        private readonly EventLog? _log;
    }

    /// <summary>
    /// テストの中で、Session の操作を、Layer を主語にして書くための補助。Layer は位置だけの値なので、Session と組にして持つ。
    /// 操作そのものは、<see cref="ScriptSession"/> が、自分のメソッドで行う。
    /// </summary>
    public sealed class TestLayer
    {
        private readonly ScriptSession _session;
        private readonly Layer _layer;

        public TestLayer(ScriptSession session, Layer layer)
        {
            _session = session;
            _layer = layer;
        }

        /// <summary> Session が、この Layer に出している Screen。無ければ null </summary>
        public ScreenBase? Current
        {
            get
            {
                foreach (var screen in _session.Screens)
                {
                    if (screen.Layer == _layer)
                    {
                        return screen;
                    }
                }

                return null;
            }
        }

        public static implicit operator Layer(TestLayer layer) => layer._layer;

        public ScreenAssignment With<TArgs, TResult>(
            Screen<TArgs, TResult> screen,
            TArgs args = default!
        )
        {
            return _layer.With(screen, args);
        }

        public UniTask ShowAsync<TArgs, TResult>(
            Screen<TArgs, TResult> screen,
            TArgs args = default!,
            ITransition? transition = null
        )
        {
            return _session.ShowWith(transition, With(screen, args));
        }

        public UniTask<TResult> CallAsync<TArgs, TResult>(
            Screen<TArgs, TResult> screen,
            TArgs args = default!,
            CancellationToken cancellationToken = default
        )
        {
            return _session.ShowAndWait(_layer, screen, args, cancellationToken);
        }

        public UniTask CloseAsync()
        {
            return _session.Close(_layer);
        }
    }

    /// <summary>
    /// 隠す・見せるを記録する演出。
    /// </summary>
    public sealed class RecordingTransition : ITransition
    {
        public RecordingTransition(EventLog log, string name = "Transition")
        {
            _log = log;
            _name = name;
        }

        /// <summary> 今、画面を隠しているか </summary>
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
                    Assert.Fail(
                        $"「{entry}」が、期待した順で出てきません。期待: {string.Join(", ", entries)}\n実際: {log}"
                    );
                }
                position = found;
            }
        }
    }
}
