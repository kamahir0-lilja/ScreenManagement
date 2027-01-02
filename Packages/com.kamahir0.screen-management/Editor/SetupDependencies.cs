#nullable enable
// UniTask を入れるためのメニュー。入った後は要らないので、丸ごと外す。
// UniTask があるとコンパイルもされないので、変えたら、UniTask の無いプロジェクトで確かめる
#if !LILJA_DEPENDENCY_UNITASK_PRESENT
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;

namespace Lilja.ScreenManagement.Editor
{
    internal static class SetupDependencies
    {
        private static AddRequest? _activeRequest;
        private static string? _activePackageName;

        [MenuItem("Lilja/Dependencies/ScreenManagement/Install UniTask")]
        internal static void InstallUniTask()
        {
            InstallPackage(
                "https://github.com/Cysharp/UniTask.git?path=src/UniTask/Assets/Plugins/UniTask",
                "UniTask"
            );
        }

        private static void InstallPackage(string gitUrl, string packageName)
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
