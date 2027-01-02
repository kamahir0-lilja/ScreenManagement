#nullable enable
using System;
using System.Collections.Generic;
using System.Reflection;
using Cysharp.Threading.Tasks;
using NUnit.Framework;

namespace Lilja.ScreenManagement.Tests
{
    /// <summary> 公開の形のテスト </summary>
    public sealed class PublicApiTests
    {
        private const BindingFlags Declared =
            BindingFlags.Instance
            | BindingFlags.Static
            | BindingFlags.Public
            | BindingFlags.NonPublic
            | BindingFlags.DeclaredOnly;

        [Test]
        public void Public_types_are_only_the_listed_ones()
        {
            var names = new List<string>();
            foreach (var type in typeof(SessionBase).Assembly.GetExportedTypes())
            {
                names.Add(type.Name);
            }

            CollectionAssert.AreEquivalent(
                new[]
                {
                    // 継承して書く
                    "SessionBase",
                    "Session`1",
                    "Session`2",
                    "ScreenBase",
                    "Screen`1",
                    "Screen`2",
                    // 呼ぶ、並べる
                    "SessionRoot",
                    "SessionOptions",
                    "SessionLayer",
                    "ScreenAssignment",
                    "BelowMode",
                    // 読む
                    "SessionContext",
                    "ScreenEnterContext",
                    "ScreenEnterReason",
                    "ScreenExitContext",
                    "ScreenExitReason",
                    "ScreenOperationException",
                    // 差し替える
                    "ITransition",
                    "ISceneLoader",
                    "IPrefabLoader",
                    "PrefabHandle",
                    "AddressablePrefabLoader",
                },
                names
            );
        }

        [Test]
        public void Sessions_can_be_called_only_from_inside()
        {
            var calls = new Dictionary<Type, int>();
            foreach (var type in typeof(SessionBase).Assembly.GetExportedTypes())
            {
                foreach (var method in type.GetMethods(Declared))
                {
                    if (method.Name != "CallAsync")
                    {
                        continue;
                    }

                    Assert.IsTrue(method.IsFamily, $"{type.Name}.CallAsync は protected にする");
                    calls[type] = calls.GetValueOrDefault(type) + 1;
                }
            }

            CollectionAssert.AreEquivalent(
                new Dictionary<Type, int> { [typeof(SessionBase)] = 3, [typeof(ScreenBase)] = 3 },
                calls,
                "呼ぶ口は、Session と Screen の中に、3つずつだけ"
            );
        }

        [Test]
        public void Screens_can_be_operated_only_from_inside()
        {
            var operations = 0;
            foreach (var type in typeof(SessionBase).Assembly.GetExportedTypes())
            {
                // 入口と、差し替える物は、待つメソッドを公開する
                if (
                    type == typeof(SessionRoot)
                    || type.IsInterface
                    || typeof(IPrefabLoader).IsAssignableFrom(type)
                )
                {
                    continue;
                }

                foreach (var method in type.GetMethods(Declared))
                {
                    if (method.Name != "AddLayer" && !IsAsync(method))
                    {
                        continue;
                    }

                    operations += method.IsFamily ? 1 : 0;
                    Assert.IsTrue(
                        !method.IsPublic || method.Name == "WaitForResultAsync",
                        $"{type.Name}.{method.Name} は、中からだけ使えるようにする"
                    );
                }
            }

            Assert.Greater(operations, 5, "調べる対象が見つかっている");
        }

        private static bool IsAsync(MethodInfo method)
        {
            var type = method.ReturnType;
            return type == typeof(UniTask)
                || type.IsGenericType && type.GetGenericTypeDefinition() == typeof(UniTask<>);
        }
    }
}
