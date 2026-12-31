#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;

namespace Lilja.ScreenManagement.Editor
{
    [InitializeOnLoad]
    internal static class SetupDependencies
    {
        private static AddRequest _activeRequest;
        private static string _activePackageName;

        // InstallUniTask は Unity がメニューから呼び、InstallPackage は UniTask が入っていると誰も呼ばないので、使っていないように見える。
#pragma warning disable IDE0051
#if !LILJA_DEPENDENCY_UNITASK_PRESENT
        [MenuItem("Lilja/Dependencies/ScreenManagement/Install UniTask")]
        private static void InstallUniTask()
        {
            InstallPackage(
                "https://github.com/Cysharp/UniTask.git?path=src/UniTask/Assets/Plugins/UniTask",
                "UniTask"
            );
        }
#endif

        private static void InstallPackage(string gitUrl, string packageName)
#pragma warning restore IDE0051
        {
            if (_activeRequest != null && !_activeRequest.IsCompleted)
            {
                Debug.LogWarning(
                    $"[Lilja.ScreenManagement] Package installation ({_activePackageName}) is already in progress."
                );
                return;
            }

            _activePackageName = packageName;
            Debug.Log($"[Lilja.ScreenManagement] Installing {packageName} from {gitUrl}...");
            _activeRequest = Client.Add(gitUrl);
            EditorApplication.update += MonitorRequest;
        }

        private static void MonitorRequest()
        {
            if (_activeRequest == null || !_activeRequest.IsCompleted)
            {
                return;
            }

            EditorApplication.update -= MonitorRequest;

            if (_activeRequest.Status == StatusCode.Success)
            {
                Debug.Log(
                    $"[Lilja.ScreenManagement] Successfully installed {_activePackageName} ({_activeRequest.Result.packageId})."
                );
                AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
            }
            else if (_activeRequest.Status >= StatusCode.Failure)
            {
                Debug.LogError(
                    $"[Lilja.ScreenManagement] Failed to install {_activePackageName}: {_activeRequest.Error.message}"
                );
            }

            _activeRequest = null;
            _activePackageName = null;
        }
    }
}
#endif
