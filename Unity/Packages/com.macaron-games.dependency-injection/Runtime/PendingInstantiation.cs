#nullable enable

using System.ComponentModel;
using UnityEngine;

namespace Macaron.DependencyInjection
{
    [EditorBrowsable(EditorBrowsableState.Never)]
    public readonly struct PendingInstantiation<T> where T : UnityEngine.Component
    {
        private readonly bool _activate;
        private readonly GameObject _gameObject;

        internal PendingInstantiation(T instance, bool activate)
        {
            Instance = instance;
            _gameObject = instance.gameObject;
            _activate = activate;
        }

        public T Instance { get; }

        public T Complete()
        {
            if (_activate)
            {
                _gameObject.SetActive(true);
            }

            return Instance;
        }

        public void Abort()
        {
            // 주입 메서드가 컴포넌트를 제거해도 복제한 계층 전체를 정리한다.
            if (_gameObject != null)
            {
                Object.Destroy(_gameObject);
            }
        }
    }
}
