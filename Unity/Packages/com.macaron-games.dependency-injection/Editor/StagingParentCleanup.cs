using UnityEditor;
using UnityEngine;

namespace Macaron.DependencyInjection.Unity.Editor
{
    internal static class StagingParentCleanup
    {
        [InitializeOnLoadMethod]
        private static void Initialize()
        {
            AssemblyReloadEvents.beforeAssemblyReload += Release;
        }

        private static void Release()
        {
            // 어셈블리가 교체되면 정적 참조만 사라지므로 기존 루트를 먼저 제거한다.
            var root = StagingParent.Detach();

            if (root != null)
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}
