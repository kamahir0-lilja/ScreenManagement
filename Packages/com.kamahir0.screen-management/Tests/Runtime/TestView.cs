using UnityEngine;

namespace Lilja.ScreenManagement.Tests
{
    /// <summary>
    /// テスト用のコンポーネント。雛形のルートに付け、型で受け取れることを確かめるのに使う。
    /// </summary>
    public sealed class TestView : MonoBehaviour
    {
        /// <summary> Start が走ったか </summary>
        public bool IsStarted { get; private set; }

        // Unity が、名前で呼ぶ
#pragma warning disable IDE0051
        private void Start()
#pragma warning restore IDE0051
        {
            IsStarted = true;
        }
    }
}
