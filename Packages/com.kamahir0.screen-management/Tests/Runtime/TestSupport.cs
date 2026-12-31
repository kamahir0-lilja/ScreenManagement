using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Lilja.ScreenManagement.Tests
{
    /// <summary>
    /// テストクラスの共通基底。テストごとの後始末を行う。
    /// </summary>
    public abstract class ScreenManagementTestBase
    {
        // テストの枠組みが、テストクラスの実体を通して呼ぶ。static にしない。
#pragma warning disable CA1822
        [UnityTearDown]
        public IEnumerator TearDown()
#pragma warning restore CA1822
        {
            // 観測されなかった例外の報告が、後続のテストに紛れ込まないよう、ここで吐き出させる
            GC.Collect();
            GC.WaitForPendingFinalizers();
            yield return null;

            LogAssert.ignoreFailingMessages = false;
            TestPrefabs.DestroyAll();
            TestLeftovers.Clean();
        }
    }

    /// <summary>
    /// テストが残したシーンをアンロードする。途中で落ちたテストの Session のシーンが、後のテストに残らないようにする。
    /// </summary>
    public static class TestLeftovers
    {
        public static void Clean()
        {
            var active = SceneManager.GetActiveScene();
            for (var i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var scene = SceneManager.GetSceneAt(i);
                // テストの土台のシーンは残す
                if (
                    scene.name.StartsWith("InitTestScene", StringComparison.Ordinal)
                    || scene == active && SceneManager.sceneCount == 1
                )
                {
                    continue;
                }
                if (scene.isLoaded && SceneManager.sceneCount > 1)
                {
                    SceneManager.UnloadSceneAsync(scene);
                }
            }
        }
    }

    /// <summary>
    /// ライフサイクルの呼び出しを、呼ばれた順に記録するログ。
    /// </summary>
    public sealed class EventLog
    {
        /// <summary> 記録された呼び出し（古い順） </summary>
        public IReadOnlyList<string> Entries => _entries;

        public void Add(string entry)
        {
            _entries.Add(entry);
        }

        public bool Contains(string entry)
        {
            return _entries.Contains(entry);
        }

        public int CountOf(string entry)
        {
            var count = 0;
            foreach (var e in _entries)
            {
                if (e == entry)
                {
                    count++;
                }
            }
            return count;
        }

        public override string ToString()
        {
            return string.Join(", ", _entries);
        }

        private readonly List<string> _entries = new();
    }

    /// <summary>
    /// テスト用の雛形（プレハブの代わり）の置き場。
    /// 雛形は、非アクティブな親の下に置く。雛形そのものは動かず（Awake も走らない）、インスタンスはアクティブになる。
    /// </summary>
    public static class TestPrefabs
    {
        /// <summary> <see cref="TestView"/> だけを持つ雛形のキー </summary>
        public const string Probe = "Probe";

        /// <summary> Canvas を指定の数だけ持つ雛形。元の描画の順は、並び順どおり </summary>
        public static string Canvases(int count)
        {
            var key = $"Canvases{count}";
            if (!_templates.ContainsKey(key))
            {
                var root = NewTemplate(key, "CanvasView");
                root.AddComponent<TestView>();
                for (var i = 0; i < count; i++)
                {
                    var child = new GameObject($"Canvas{i}", typeof(RectTransform));
                    child.transform.SetParent(root.transform, false);
                    var canvas = child.AddComponent<Canvas>();
                    canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                    canvas.sortingOrder = i;
                }
            }
            return key;
        }

        /// <summary>
        /// 画面全体でレイキャストを受ける雛形。当たる物（子）の名前が name になる。
        /// camera を渡すと、カメラに描く Canvas になる。
        /// </summary>
        public static string Raycast(string name, bool raycastTarget = true, Camera camera = null)
        {
            _serial++;
            var key = $"Raycast:{name}:{_serial}";
            var root = NewTemplate(key, name + "Canvas");
            root.AddComponent<TestView>();
            var canvas = root.AddComponent<Canvas>();
            if (camera != null)
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 1f;
            }
            else
            {
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            }
            root.AddComponent<GraphicRaycaster>();

            var target = new GameObject(name, typeof(RectTransform));
            target.transform.SetParent(root.transform, false);
            var rect = (RectTransform)target.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.sizeDelta = Vector2.zero;
            target.AddComponent<Image>().raycastTarget = raycastTarget;
            return key;
        }

        /// <summary> 中身を自分で組み立てる雛形。キーは、呼ぶたびに別の物になる </summary>
        public static string Custom(string name, Action<GameObject> build = null)
        {
            _serial++;
            var key = $"{name}:{_serial}";
            var root = NewTemplate(key, name);
            root.AddComponent<TestView>();
            build?.Invoke(root);
            return key;
        }

        /// <summary> 決まったキーで、雛形を登録する。Screen が返すキーに合わせるときに使う </summary>
        public static void Register(string key, Action<GameObject> build = null)
        {
            var root = NewTemplate(key, key.Replace('/', '_'));
            root.AddComponent<TestView>();
            build?.Invoke(root);
        }

        /// <summary> 読み込みに失敗するキー </summary>
        public static string Failing(Exception exception)
        {
            _serial++;
            var key = $"Failing:{_serial}";
            _failures[key] = exception;
            return key;
        }

        /// <summary> 読み込みが、渡した合図まで終わらないキー。中身は <see cref="Probe"/> と同じ </summary>
        public static string Gated(UniTaskCompletionSource gate)
        {
            _serial++;
            var key = $"Gated:{_serial}";
            var root = NewTemplate(key, "GatedView");
            root.AddComponent<TestView>();
            _gates[key] = gate;
            return key;
        }

        /// <summary> 読み込みが、渡した合図まで待ってから、失敗するキー </summary>
        public static string FailingAfter(UniTaskCompletionSource gate, Exception exception)
        {
            _serial++;
            var key = $"FailingAfter:{_serial}";
            _gates[key] = gate;
            _failures[key] = exception;
            return key;
        }

        internal static bool TryGetFailure(string key, out Exception exception)
        {
            return _failures.TryGetValue(key, out exception);
        }

        internal static bool TryGetGate(string key, out UniTaskCompletionSource gate)
        {
            return _gates.TryGetValue(key, out gate);
        }

        internal static GameObject Get(string key)
        {
            if (_templates.TryGetValue(key, out var template))
            {
                return template;
            }
            if (key != Probe)
            {
                return null;
            }

            var probe = NewTemplate(Probe, "TestView");
            probe.AddComponent<TestView>();
            return probe;
        }

        public static void DestroyAll()
        {
            if (_holder != null)
            {
                Object.Destroy(_holder);
                _holder = null;
            }
            _templates.Clear();
            _failures.Clear();
            _gates.Clear();
        }

        private static GameObject NewTemplate(string key, string name)
        {
            if (_holder == null)
            {
                _holder = new GameObject("TestPrefabTemplates");
                _holder.SetActive(false);
                Object.DontDestroyOnLoad(_holder);
            }

            var root = new GameObject(name, typeof(RectTransform));
            root.transform.SetParent(_holder.transform, false);
            _templates[key] = root;
            return root;
        }

        private static GameObject _holder;
        private static int _serial;
        private static readonly Dictionary<string, GameObject> _templates = new();
        private static readonly Dictionary<string, Exception> _failures = new();
        private static readonly Dictionary<string, UniTaskCompletionSource> _gates = new();
    }

    /// <summary>
    /// <see cref="TestPrefabs"/> の雛形を返す、プレハブの読み込み口。読み込みと解放の回数を、キーごとに数える。
    /// </summary>
    public sealed class TestPrefabProvider : IPrefabProvider
    {
        public int LoadCount { get; private set; }

        public int UnloadCount { get; private set; }

        public int LoadCountOf(string key)
        {
            return _loadCounts.TryGetValue(key, out var count) ? count : 0;
        }

        public int UnloadCountOf(string key)
        {
            return _unloadCounts.TryGetValue(key, out var count) ? count : 0;
        }

        #region IPrefabProvider

        public async UniTask<LoadedPrefab> LoadAsync(
            string key,
            CancellationToken cancellationToken
        )
        {
            LoadCount++;
            _loadCounts[key] = LoadCountOf(key) + 1;
            if (TestPrefabs.TryGetGate(key, out var gate))
            {
                await gate.Task;
            }
            if (TestPrefabs.TryGetFailure(key, out var exception))
            {
                throw exception;
            }
            return ReturnsRelease
                ? new LoadedPrefab(TestPrefabs.Get(key), new Release(this, key))
                : new LoadedPrefab(TestPrefabs.Get(key));
        }

        #endregion

        /// <summary> false にすると、解放する物を返さない（Resources の読み込み口と同じ形） </summary>
        public bool ReturnsRelease { get; set; } = true;

        /// <summary>
        /// 破棄された回数を、そのまま数える。2回破棄されたら、2と数える（基盤が1回だけ破棄することを、確かめるため）。
        /// </summary>
        private sealed class Release : IDisposable
        {
            public Release(TestPrefabProvider owner, string key)
            {
                _owner = owner;
                _key = key;
            }

            public void Dispose()
            {
                _owner.UnloadCount++;
                _owner._unloadCounts[_key] = _owner.UnloadCountOf(_key) + 1;
            }

            private readonly TestPrefabProvider _owner;
            private readonly string _key;
        }

        private readonly Dictionary<string, int> _loadCounts = new();
        private readonly Dictionary<string, int> _unloadCounts = new();
    }

    /// <summary>
    /// 実行時にシーンを作って返す、シーンの読み込み口。本物のシーンなので、アンロードすると中の物が破棄される。
    /// </summary>
    public sealed class TestSceneLoader : ISceneLoader
    {
        /// <summary> シーンの中身の作り方を登録する。登録していない名前は、空のシーンになる </summary>
        public void Register(string sceneName, Action<Scene> build)
        {
            _builders[sceneName] = build;
        }

        public Dictionary<string, Exception> Failures { get; } = new();

        /// <summary> 入れておくと、その名前のシーンの読み込みは、合図が完了されるまで終わらない </summary>
        public Dictionary<string, UniTaskCompletionSource> Gates { get; } = new();

        public int LoadCountOf(string sceneName)
        {
            return _loadCounts.TryGetValue(sceneName, out var count) ? count : 0;
        }

        public int UnloadCount { get; private set; }

        /// <summary>
        /// true にすると、アンロードを待たずに返る（アンロード自体は、行う）。
        /// アンロードの終わりを待たない読み込み口を使った場合の動作を、確かめるために使う。
        /// </summary>
        public bool InstantUnload { get; set; }

        /// <summary> シーンに、ルートの GameObject を足す </summary>
        public static GameObject AddRoot(Scene scene, string name, params Type[] components)
        {
            var root = new GameObject(name, components);
            SceneManager.MoveGameObjectToScene(root, scene);
            return root;
        }

        #region ISceneLoader

        public async UniTask<Scene> LoadSceneAsync(
            string sceneName,
            CancellationToken cancellationToken
        )
        {
            // 呼ばれた回数は、キャンセルで投げる場合も数える。数えないと、「読み込もうとしなかった」ことを確かめられない
            _loadCounts[sceneName] = LoadCountOf(sceneName) + 1;
            // 既定の読み込み口と同じく、読み込む前にも、キャンセルを見る
            cancellationToken.ThrowIfCancellationRequested();
            if (Gates.TryGetValue(sceneName, out var gate))
            {
                await gate.Task;
            }
            if (Failures.TryGetValue(sceneName, out var exception))
            {
                throw exception;
            }

            _serial++;
            var scene = SceneManager.CreateScene($"{sceneName}@{_serial}");
            _created.Add(scene);
            if (_builders.TryGetValue(sceneName, out var build))
            {
                build(scene);
            }

            // 既定の読み込み口と同じく、読み込みは途中で止めず、キャンセルされていたら、読み込んだシーンをアンロードしてから投げる
            if (cancellationToken.IsCancellationRequested)
            {
                await SceneManager.UnloadSceneAsync(scene);
                cancellationToken.ThrowIfCancellationRequested();
            }
            return scene;
        }

        public async UniTask UnloadSceneAsync(Scene scene, CancellationToken cancellationToken)
        {
            UnloadCount++;
            if (scene.IsValid() && scene.isLoaded)
            {
                var unload = SceneManager.UnloadSceneAsync(scene);
                if (!InstantUnload)
                {
                    await unload;
                }
            }
        }

        #endregion

        private static int _serial;
        private readonly List<Scene> _created = new();
        private readonly Dictionary<string, Action<Scene>> _builders = new();
        private readonly Dictionary<string, int> _loadCounts = new();
    }

    /// <summary>
    /// 画面を隠す演出が、例外を投げる。
    /// </summary>
    public sealed class ThrowingTransition : ITransition
    {
        public ThrowingTransition(Exception exception)
        {
            _exception = exception;
        }

        public UniTask OutAsync(CancellationToken cancellationToken)
        {
            return UniTask.FromException(_exception);
        }

        public UniTask InAsync(CancellationToken cancellationToken)
        {
            return UniTask.CompletedTask;
        }

        private readonly Exception _exception;
    }

    /// <summary>
    /// 最初の「見せる」が、合図まで終わらない演出。見せている途中に「隠す」が呼ばれたら、覚えておく。
    /// </summary>
    public sealed class SlowInTransition : ITransition
    {
        /// <summary> 完了すると、最初の「見せる」が終わる </summary>
        public UniTaskCompletionSource Gate { get; } = new();

        public int OutCount { get; private set; }

        public int InCount { get; private set; }

        /// <summary> 画面を見せる演出の途中か </summary>
        public bool IsUncovering { get; private set; }

        /// <summary> 画面を見せる演出の途中に、画面を隠す演出が呼ばれたか </summary>
        public bool OutCalledDuringIn { get; private set; }

        public UniTask OutAsync(CancellationToken cancellationToken)
        {
            OutCount++;
            if (IsUncovering)
            {
                OutCalledDuringIn = true;
            }
            return UniTask.CompletedTask;
        }

        public async UniTask InAsync(CancellationToken cancellationToken)
        {
            InCount++;
            IsUncovering = true;
            await Gate.Task;
            IsUncovering = false;
        }
    }

    /// <summary>
    /// テスト用のコンテキストを作る。プレハブは <see cref="TestPrefabs"/> の雛形から、シーンは実行時に作る。
    /// </summary>
    public static class TestContext
    {
        public static SessionContext Create(ITransition transition = null)
        {
            return new SessionContext(
                new SessionOptions
                {
                    Transition = transition,
                    PrefabProvider = new TestPrefabProvider(),
                    SceneLoader = new TestSceneLoader(),
                }
            );
        }

        // テストは、コンテキストの状態（スタックにある Session、操作の途中か）を外から読みたいので、
        // コンテキストを先に作って、そこでルートを呼ぶ。利用者が使う入口（SessionRoot.RunAsync）は、中でコンテキストを作る

        /// <summary> 用意したコンテキストで、Session をルートとして呼ぶ </summary>
        public static UniTask<TResult> CallAsync<TArgs, TResult>(
            this Session<TArgs, TResult> session,
            SessionContext context,
            TArgs args = default,
            CancellationToken cancellationToken = default
        ) => SessionRoot.RunAsync(context, session.Bind(args), cancellationToken);

        /// <summary> 用意したコンテキストで、結果を返さない Session をルートとして呼ぶ </summary>
        public static UniTask CallAsync<TArgs>(
            this Session<TArgs> session,
            SessionContext context,
            TArgs args = default,
            CancellationToken cancellationToken = default
        ) => SessionRoot.RunAsync(context, session.Bind(args), cancellationToken).AsUniTask();

        /// <summary> 用意したコンテキストで、Screen を単独で、ルートとして呼ぶ </summary>
        public static UniTask<TResult> CallAsync<TArgs, TResult>(
            this Screen<TArgs, TResult> screen,
            SessionContext context,
            TArgs args = default,
            CancellationToken cancellationToken = default
        ) => SessionRoot.RunAsync(context, screen.Bind(args), cancellationToken);

        // 利用者は、Session と Screen の中からだけ呼べる。テストは、呼ぶ側を渡して、外から呼ぶ

        /// <summary> caller の中から、Session を呼ぶ </summary>
        public static UniTask<TResult> CallAsync<TArgs, TResult>(
            this Session<TArgs, TResult> session,
            SessionBase caller,
            TArgs args = default,
            CancellationToken cancellationToken = default
        ) => SessionProcedures.CallAsync(caller.Core, session.Bind(args), cancellationToken);

        /// <summary> caller の中から、Screen を単独で呼ぶ </summary>
        public static UniTask<TResult> CallAsync<TArgs, TResult>(
            this Screen<TArgs, TResult> screen,
            SessionBase caller,
            TArgs args = default,
            CancellationToken cancellationToken = default
        ) => SessionProcedures.CallAsync(caller.Core, screen.Bind(args), cancellationToken);

        /// <summary> caller が出ている Session の中から、Session を呼ぶ </summary>
        public static UniTask<TResult> CallAsync<TArgs, TResult>(
            this Session<TArgs, TResult> session,
            ScreenBase caller,
            TArgs args = default,
            CancellationToken cancellationToken = default
        ) =>
            SessionProcedures.CallAsync(
                caller.Core.Layer?.Session,
                session.Bind(args),
                cancellationToken
            );

        /// <summary> caller が出ている Session の中から、Screen を単独で呼ぶ </summary>
        public static UniTask<TResult> CallAsync<TArgs, TResult>(
            this Screen<TArgs, TResult> screen,
            ScreenBase caller,
            TArgs args = default,
            CancellationToken cancellationToken = default
        ) =>
            SessionProcedures.CallAsync(
                caller.Core.Layer?.Session,
                screen.Bind(args),
                cancellationToken
            );

        public static TestPrefabProvider Prefabs(this SessionContext context)
        {
            return (TestPrefabProvider)context.PrefabProvider;
        }

        public static TestSceneLoader Scenes(this SessionContext context)
        {
            return (TestSceneLoader)context.SceneLoader;
        }
    }

    /// <summary>
    /// 非同期テストの補助。
    /// </summary>
    public static class TestAsync
    {
        private const float TimeoutSeconds = 3f;

        /// <summary>
        /// 条件を満たすまで待つ。時間内に満たさなければテストを失敗させる。
        /// </summary>
        public static async UniTask Until(Func<bool> condition, string what)
        {
            var start = Time.realtimeSinceStartup;
            while (!condition())
            {
                if (Time.realtimeSinceStartup - start > TimeoutSeconds)
                {
                    Assert.Fail($"時間内に条件を満たしませんでした: {what}");
                }
                await UniTask.Yield();
            }
        }

        /// <summary>
        /// タスクの完了を待ち、投げられた例外を返す（例外が無ければ null）。
        /// 時間内に終わらなければテストを失敗させる。
        /// </summary>
        public static async UniTask<Exception> Settle(UniTask task, string what)
        {
            Exception caught = null;
            var finished = false;

            async UniTaskVoid Observe()
            {
                try
                {
                    await task;
                }
                catch (Exception exception)
                {
                    caught = exception;
                }
                finally
                {
                    finished = true;
                }
            }

            Observe().Forget();
            await Until(() => finished, what);
            return caught;
        }

        /// <inheritdoc cref="Settle(UniTask, string)"/>
        public static UniTask<Exception> Settle<T>(UniTask<T> task, string what)
        {
            return Settle(task.AsUniTask(), what);
        }

        /// <summary>
        /// タスクの結果を待つ。時間内に終わらなければテストを失敗させる。例外はそのまま投げる。
        /// </summary>
        public static async UniTask<T> Result<T>(UniTask<T> task, string what)
        {
            var result = default(T);
            Exception caught = null;
            var finished = false;

            async UniTaskVoid Observe()
            {
                try
                {
                    result = await task;
                }
                catch (Exception exception)
                {
                    caught = exception;
                }
                finally
                {
                    finished = true;
                }
            }

            Observe().Forget();
            await Until(() => finished, what);
            if (caught != null)
            {
                throw new Exception($"例外で終了しました: {what}", caught);
            }
            return result;
        }

        /// <summary>
        /// タスクが例外なく終わるのを待つ。時間内に終わらなければテストを失敗させる。
        /// </summary>
        public static async UniTask Done(UniTask task, string what)
        {
            var caught = await Settle(task, what);
            if (caught != null)
            {
                throw new Exception($"例外で終了しました: {what}", caught);
            }
        }
    }
}
