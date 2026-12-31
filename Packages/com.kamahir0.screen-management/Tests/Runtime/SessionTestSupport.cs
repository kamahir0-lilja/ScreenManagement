using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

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
        public ProbeScreen(string name, EventLog log, string prefabKey = TestPrefabs.Probe)
        {
            Name = name;
            _log = log;
            _prefabKey = prefabKey;
        }

        /// <summary> プレハブを持たない Screen にするための指定 </summary>
        public const string NoPrefab = null;

        public string Name { get; }

        public string Args { get; private set; }

        /// <summary> プレハブのキー </summary>
        public string Key => _prefabKey;

        /// <summary> プレハブから生成した物のルート。無ければ null </summary>
        public GameObject Root => PrefabInstance;

        /// <summary> 生成した物の中の <see cref="TestView"/>。生成した物が無ければ null </summary>
        public TestView View => PrefabInstance != null ? Require<TestView>() : null;

        /// <summary> 生成した物の中の、名前で探した子 </summary>
        public GameObject Child(string childName)
        {
            return PrefabInstance.transform.Find(childName).gameObject;
        }

        /// <summary> 生成した物の中の Canvas。並び順どおり </summary>
        public Canvas[] Canvases => PrefabInstance.GetComponentsInChildren<Canvas>(true);

        /// <summary> 部品を型で受け取る（テストから呼べるようにしたもの） </summary>
        public T Part<T>()
            where T : class
        {
            return Require<T>();
        }

        public BelowMode AloneMode { get; set; } = BelowMode.Deactivate;

        public ITransition AloneTransition { get; set; }

        public Exception InitializeException { get; set; }

        /// <summary> プレハブから生成する段階で投げる例外（生成の直前のフックから投げる） </summary>
        public Exception LoadException { get; set; }

        public Exception PrefabLoadedException { get; set; }

        public Exception EnterException { get; set; }

        public Exception ExitException { get; set; }

        public Exception DisposeException { get; set; }

        /// <summary> これが入っていると、入場は、完了されるまで終わらない </summary>
        public UniTaskCompletionSource EnterGate { get; set; }

        public Func<UniTask> OnEnter { get; set; }

        /// <summary> プレハブから生成する直前のフックが返す物 </summary>
        public Func<IDisposable> PrefabLoading { get; set; }

        public bool IsDisposedProbe { get; private set; }

        public int DisposeThreadId { get; private set; }

        /// <summary> 破棄する直前のフックの時点で、生成した物がアクティブだったか </summary>
        public bool? ActiveAtUnload { get; private set; }

        /// <summary> 生成した直後のフックの時点で、生成した物がいたシーンの名前 </summary>
        public string SceneAtLoaded { get; private set; }

        public void Finish(string result)
        {
            Complete(result);
        }

        public void FailWith(Exception exception)
        {
            Fail(exception);
        }

        protected override string ResolvePrefabKey() => _prefabKey;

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

        protected override IDisposable OnPrefabLoading()
        {
            _log.Add($"{Name}:PrefabLoading");
            if (LoadException != null)
            {
                throw LoadException;
            }
            return PrefabLoading?.Invoke();
        }

        protected override void OnPrefabLoaded()
        {
            SceneAtLoaded = PrefabInstance.scene.name;
            _log.Add($"{Name}:PrefabLoaded");
            if (PrefabLoadedException != null)
            {
                throw PrefabLoadedException;
            }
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

        protected override void OnPrefabUnload()
        {
            if (PrefabInstance != null)
            {
                ActiveAtUnload = PrefabInstance.activeSelf;
            }
            _log.Add($"{Name}:PrefabUnload");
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

        private readonly EventLog _log;
        private readonly string _prefabKey;
    }

    /// <summary>
    /// 中身を、渡した関数で動かす Session。シーンの名前を渡すと、そのシーンを持つ。
    /// </summary>
    public sealed class ScriptSession : Session<string, string>
    {
        public ScriptSession(
            Func<ScriptSession, string, CancellationToken, UniTask<string>> run,
            BelowMode below = BelowMode.Deactivate,
            ITransition transition = null,
            string scene = null,
            EventLog log = null,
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

        /// <summary> シーンができる直前のフックが返す物 </summary>
        public Func<IDisposable> SceneLoading { get; set; }

        public Exception SceneLoadedException { get; set; }

        /// <summary> Layer を足す（テストから呼べるようにしたもの） </summary>
        public SessionLayer NewLayer()
        {
            return AddLayer();
        }

        /// <summary> まとめて出す（テストから呼べるようにしたもの） </summary>
        public UniTask ShowAll(params ScreenAssignment[] assignments)
        {
            return ShowAsync(assignments);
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

        /// <summary> シーンの中の部品を、型で受け取る（テストから呼べるようにしたもの） </summary>
        public T Part<T>()
            where T : class
        {
            return Require<T>();
        }

        /// <summary> キーを指定して先読みする（テストから呼べるようにしたもの） </summary>
        public IDisposable PreloadKey(string prefabKey)
        {
            return Preload(prefabKey);
        }

        /// <summary> Screen の型を指定して先読みする（テストから呼べるようにしたもの） </summary>
        public IDisposable PreloadOf<TScreen>()
            where TScreen : IPrefabScreen<TScreen>
        {
            return Preload<TScreen>();
        }

        /// <summary> Session の型を指定して先読みする（テストから呼べるようにしたもの） </summary>
        public IDisposable PreloadSessionOf<TSession>()
            where TSession : IPreloadableSession<TSession>
        {
            return PreloadSession<TSession>();
        }

        protected override BelowMode BelowMode => _below;

        protected override ITransition Transition => _transition;

        protected override string ResolveSceneName() => _scene;

        protected override IDisposable OnSceneLoading()
        {
            _log?.Add($"{Name}:SceneLoading");
            return SceneLoading?.Invoke();
        }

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

        protected override UniTask OnCoveredAsync()
        {
            _log?.Add($"{Name}:Covered");
            return UniTask.CompletedTask;
        }

        protected override UniTask OnUncoveredAsync(bool isSceneReloaded, CancellationToken cancellationToken)
        {
            _log?.Add(isSceneReloaded ? $"{Name}:Uncovered(reloaded)" : $"{Name}:Uncovered");
            return UniTask.CompletedTask;
        }

        protected override UniTask<string> RunAsync(string args, CancellationToken cancellationToken)
        {
            return _run(this, args, cancellationToken);
        }

        private readonly Func<ScriptSession, string, CancellationToken, UniTask<string>> _run;
        private readonly BelowMode _below;
        private readonly ITransition _transition;
        private readonly string _scene;
        private readonly EventLog _log;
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
