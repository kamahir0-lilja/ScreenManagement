#nullable enable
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
        public static async UniTask<Exception?> TryLoadPrefabAsync(
            SessionContext context,
            SessionCore session,
            ScreenCore screen
        )
        {
            try
            {
                if (screen.PrefabKey != null)
                {
                    await LoadPrefabAsync(context, session, screen, screen.PrefabKey);
                }

                return null;
            }
            catch (Exception exception)
            {
                return exception;
            }
        }

        /// <returns> この Screen が読み込んだプレハブ。もう読み込んであれば、それを返す </returns>
        private static async UniTask<PrefabHandle> LoadPrefabAsync(
            SessionContext context,
            SessionCore session,
            ScreenCore screen,
            string key
        )
        {
            if (screen.PrefabHandle == null)
            {
                screen.PrefabHandle = await PrefabProcedures.LoadAsync(
                    context.PrefabLoader,
                    key,
                    session.LifetimeToken
                );
            }

            return screen.PrefabHandle;
        }

        /// <summary> Layer に載せた Screen のインスタンスを生成する。プレハブを持たない Screen なら、何もしない </summary>
        public static async UniTask InstantiatePrefabAsync(
            SessionContext context,
            SessionCore session,
            SessionLayer layer,
            ScreenCore screen
        )
        {
            if (screen.PrefabKey == null)
            {
                return;
            }

            var handle = await LoadPrefabAsync(context, session, screen, screen.PrefabKey);
            try
            {
                // 生成してから移すと、Awake の時点では、別のシーンにいることになる
                // 経緯: session-scene / テスト: Prefab_is_instantiated_into_session_scene
                screen.Instance = Object.Instantiate(
                    // 読み込んだときに、null でないことを確かめてある。ローダーは PrefabHandle を使い回さない約束なので、
                    // この Screen が手放すまで、Dispose されない
                    handle.Prefab!,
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
                // インスタンスのある Screen は、必ず Session に属している
                screen.Session?.AddDyingInstance(screen.Instance);
                Object.Destroy(screen.Instance);
            }

            screen.Instance = null;
            // 生成する前に失敗した Screen も、先に読み込んだ PrefabHandle を持っている
            // 経緯: session-screen-layer / テスト: Initialize_failure_releases_preloaded_assets
            screen.ReleasePrefabHandle();
        }
    }
}
