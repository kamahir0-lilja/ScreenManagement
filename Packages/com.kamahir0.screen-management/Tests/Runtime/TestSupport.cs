using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Lilja.ScreenManagement.Tests
{
    /// <summary>
    /// テストクラスの共通基底。テストごとの後始末を行う。
    /// </summary>
    public abstract class ScreenManagementTestBase
    {
        [UnityTearDown]
        public System.Collections.IEnumerator TearDown()
        {
            // 観測されなかった例外の報告が、後続のテストに紛れ込まないよう、ここで吐き出させる
            GC.Collect();
            GC.WaitForPendingFinalizers();
            yield return null;

            LogAssert.ignoreFailingMessages = false;
            TestViewHandle.DestroyLeftovers();
            CanvasViewHandle.DestroyLeftovers();
            RaycastViewHandle.DestroyLeftovers();

            // 途中で失敗したテストが残した、入力を遮る板を片付ける
            foreach (
                var canvas in UnityEngine.Object.FindObjectsByType<Canvas>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None
                )
            )
            {
                if (canvas.name == "SessionInputBlocker")
                {
                    UnityEngine.Object.Destroy(canvas.gameObject);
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
    /// テスト用のビューハンドル。アセットを使わず、GameObject を1つ作るだけ。
    /// </summary>
    public sealed class TestViewHandle : IViewHandle
    {
        /// <summary> 設定すると、LoadAsync がこの例外で失敗する </summary>
        public Exception LoadException { get; set; }

        public int LoadCount { get; private set; }

        public int UnloadCount { get; private set; }

        #region IViewHandle

        public GameObject[] RootObjects => _rootObjects;

        public bool IsLoaded => _root != null;

        public void Initialize(Type ownerType) { }

        public UniTask PreloadAsync(IViewLoadContext context, CancellationToken cancellationToken)
        {
            return UniTask.CompletedTask;
        }

        public UniTask LoadAsync(IViewLoadContext context, CancellationToken cancellationToken)
        {
            if (_root != null)
            {
                return UniTask.CompletedTask;
            }

            if (LoadException != null)
            {
                return UniTask.FromException(LoadException);
            }

            _root = new GameObject("TestView");
            _root.AddComponent<TestView>();
            _rootObjects = new[] { _root };
            _createdRoots.Add(_root);
            LoadCount++;
            return UniTask.CompletedTask;
        }

        public UniTask UnloadAsync(CancellationToken cancellationToken)
        {
            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root);
                _root = null;
                UnloadCount++;
            }
            _rootObjects = Array.Empty<GameObject>();
            return UniTask.CompletedTask;
        }

        #endregion

        /// <summary>
        /// テストが途中で失敗しても次のテストに影響しないよう、残っているビューをすべて破棄する。
        /// </summary>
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

        private GameObject _root;
        private GameObject[] _rootObjects = Array.Empty<GameObject>();
    }

    /// <summary>
    /// ロードと解放の回数を数えるだけのプレハブプロバイダー。どのキーにも同じひな形を返す。
    /// </summary>
    public sealed class CountingPrefabProvider : IPrefabProvider
    {
        public CountingPrefabProvider(GameObject template)
        {
            _template = template;
        }

        /// <summary> 全キー合計のロード回数 </summary>
        public int LoadCount { get; private set; }

        /// <summary> 全キー合計の解放回数 </summary>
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

        public UniTask<GameObject> LoadAsync(string key, CancellationToken cancellationToken)
        {
            LoadCount++;
            _loadCounts[key] = LoadCountOf(key) + 1;
            return UniTask.FromResult(_template);
        }

        public void Unload(string key)
        {
            UnloadCount++;
            _unloadCounts[key] = UnloadCountOf(key) + 1;
        }

        #endregion

        private readonly GameObject _template;
        private readonly Dictionary<string, int> _loadCounts = new();
        private readonly Dictionary<string, int> _unloadCounts = new();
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
