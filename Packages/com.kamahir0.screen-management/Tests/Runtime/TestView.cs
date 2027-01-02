#nullable enable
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

        private void Start()
        {
            IsStarted = true;
        }
    }
}
