#nullable enable

using UnityEngine;

namespace Macaron.DependencyInjection
{
    // 소비자 어셈블리와 컴포넌트 타입에 관계없이 하나의 비활성 루트를 공유한다.
    internal static class StagingParent
    {
        private static Transform? _parent;

        internal static Transform Get()
        {
            if (_parent == null)
            {
                var root = new GameObject("Macaron.DependencyInjection.Staging");
                root.SetActive(false);
                root.hideFlags = HideFlags.HideAndDontSave;
                Object.DontDestroyOnLoad(root);
                _parent = root.transform;

                // 외부에서 루트를 파괴한 뒤 다시 만들어도 종료 콜백은 한 번만 등록한다.
                Application.quitting -= Release;
                Application.quitting += Release;
            }

            return _parent;
        }

        internal static GameObject? Detach()
        {
            Application.quitting -= Release;
            var parent = _parent;
            _parent = null;

            return parent == null ? null : parent.gameObject;
        }

        private static void Release()
        {
            var root = Detach();

            if (root != null)
            {
                Object.Destroy(root);
            }
        }
    }
}
