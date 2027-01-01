using System;
using Cysharp.Threading.Tasks;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Lilja.ScreenManagement
{
    /// <summary> Screen のプレハブの読み込みと、インスタンスの生成と破棄 </summary>
    internal static class ScreenInstances
    {
        /// <returns> 読み込みに失敗したときの例外。成功なら null </returns>
        public static async UniTask<Exception> TryLoadPrefabAsync(
            SessionCore session,
            ScreenCore screen
        )
        {
            try
            {
                await LoadPrefabAsync(session, screen);
                return null;
            }
            catch (Exception exception)
            {
                return exception;
            }
        }

        private static async UniTask LoadPrefabAsync(SessionCore session, ScreenCore screen)
        {
            if (screen.PrefabKey != null && screen.PrefabHandle == null)
            {
                screen.PrefabHandle = await PrefabProcedures.LoadAsync(
                    session.Context.PrefabLoader,
                    screen.PrefabKey,
                    session.LifetimeToken
                );
            }
        }

        public static async UniTask InstantiatePrefabAsync(ScreenCore screen)
        {
            if (screen.PrefabKey == null)
            {
                return;
            }

            var layer = screen.Layer;
            var session = layer.Session.Core;
            await LoadPrefabAsync(session, screen);
            try
            {
                // 生成してから移すと、Awake の時点では、別のシーンにいることになる
                // 経緯: session-scene / テスト: Prefab_is_instantiated_into_session_scene
                screen.Instance = Object.Instantiate(
                    screen.PrefabHandle.Prefab,
                    new InstantiateParameters { scene = session.Scene }
                );
                // 元の順に戻っているので、生成し直すたびに付ける
                // 経緯: unify-session-layer / テスト: Canvas_order_follows_layer_number_before_and_after_reload
                CanvasOrder.Apply(
                    $"{screen.Label} のプレハブ",
                    new[] { screen.Instance },
                    layer.Number
                );
                await screen.NotifyInstantiatedAsync(session.LifetimeToken);
            }
            catch
            {
                DestroyInstance(screen);
                throw;
            }
        }

        public static void DestroyInstance(ScreenCore screen)
        {
            screen.NotifyInstanceDestroy();
            if (screen.Instance != null)
            {
                screen.Layer.Session.Core.AddDyingInstance(screen.Instance);
                Object.Destroy(screen.Instance);
            }

            screen.Instance = null;
            // 生成する前に失敗した Screen も、先に読み込んだ PrefabHandle を持っている
            // 経緯: session-screen-layer / テスト: Initialize_failure_releases_preloaded_assets
            screen.ReleasePrefabHandle();
        }
    }
}
