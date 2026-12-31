using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace Lilja.ScreenManagement
{
    internal enum SessionState
    {
        Created,
        Opening,
        Running,
        Closing,
        Closed,
    }
}
