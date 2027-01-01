using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine.SceneManagement;

namespace Lilja.ScreenManagement
{
    /// <summary> Session のシーンの読み込みとアンロード。アクティブなシーンも決める </summary>
    internal static class SceneProcedures
    {
        private const string PlaceholderSceneName = "ScreenManagementPlaceholder";

        public static async UniTask OpenSceneAsync(SessionCore session)
        {
            var context = session.Context;
            if (string.IsNullOrEmpty(session.SceneName))
            {
                var name = SessionContext.NextSceneName(session.Owner.Label);
                session.SetScene(SceneManager.CreateScene(name), null);
            }
            else
            {
                var scene = await context.SceneLoader.LoadSceneAsync(
                    session.SceneName,
                    session.LifetimeToken
                );
                if (!scene.IsValid() || !scene.isLoaded)
                {
                    throw new InvalidOperationException(
                        $"[Lilja.ScreenManagement] シーン '{session.SceneName}' を読み込めませんでした。"
                    );
                }

                session.SetScene(scene, context.SceneLoader);
            }

            try
            {
                if (session.HasSceneAsset)
                {
                    // 経緯: unify-session-layer / テスト: Canvas_order_follows_layer_number_before_and_after_reload
                    CanvasOrder.Apply(
                        $"{session.Owner.Label} のシーン",
                        session.Scene.GetRootGameObjects(),
                        session.SceneLayer.Number
                    );
                }

                await session.NotifySceneLoadedAsync(session.LifetimeToken);
            }
            catch
            {
                await CloseSceneAsync(session);
                throw;
            }

            ActivateTopScene(context);
            ReleasePlaceholderScene();
        }

        public static async UniTask CloseSceneAsync(SessionCore session)
        {
            if (!session.HasScene)
            {
                session.ClearScene();
                return;
            }

            session.NotifySceneUnload();
            var scene = session.Scene;
            var loader = session.SceneLoader;
            session.ClearScene();
            await ExceptionGuard.RunSafelyAsync(
                async () =>
                {
                    AddPlaceholderSceneIfLast();
                    if (loader != null)
                    {
                        // 途中で止めると、半端にアンロードされたシーンが残る
                        await loader.UnloadSceneAsync(scene, CancellationToken.None);
                    }
                    else if (SceneManager.UnloadSceneAsync(scene) is { } operation)
                    {
                        await operation.ToUniTask();
                    }
                },
                $"{session.Owner.Label} のシーンのアンロード"
            );
        }

        /// <summary> 一番手前の、アセットから読み込んだシーンをアクティブにする。無ければ元に戻す </summary>
        // 基盤が作った空のシーンは、アクティブにしない。照明の設定が、既定値に変わる
        // 経緯: session-scene / テスト: Created_scene_is_not_made_active
        public static void ActivateTopScene(SessionContext context)
        {
            var active = SceneManager.GetActiveScene();
            for (var i = context.Stack.Count - 1; i >= 0; i--)
            {
                var session = context.Stack[i];
                if (session.HasSceneAsset)
                {
                    if (active != session.Scene)
                    {
                        context.OriginalActiveScene ??= active;
                        SceneManager.SetActiveScene(session.Scene);
                    }

                    return;
                }
            }

            // 戻さないと、Unity が選んだシーンがアクティブになり、照明の設定が、呼ぶ前と変わる
            // 経緯: session-scene / テスト: Active_scene_returns_to_original_when_scene_sessions_close
            if (context.OriginalActiveScene is { isLoaded: true } original && active != original)
            {
                SceneManager.SetActiveScene(original);
            }

            context.OriginalActiveScene = null;
        }

        // Unity は、最後の1つのシーンをアンロードできない
        private static void AddPlaceholderSceneIfLast()
        {
            if (SceneManager.sceneCount == 1)
            {
                SceneManager.CreateScene(PlaceholderSceneName);
            }
        }

        public static void ReleasePlaceholderScene()
        {
            var placeholder = SceneManager.GetSceneByName(PlaceholderSceneName);
            if (!placeholder.isLoaded)
            {
                return;
            }

            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var other = SceneManager.GetSceneAt(i);
                if (other != placeholder && other.isLoaded)
                {
                    if (SceneManager.GetActiveScene() == placeholder)
                    {
                        SceneManager.SetActiveScene(other);
                    }

                    SceneManager.UnloadSceneAsync(placeholder);
                    return;
                }
            }
        }
    }
}
