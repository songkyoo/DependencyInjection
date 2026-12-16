#nullable enable

using System;
using System.ComponentModel;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Macaron.DependencyInjection
{
    public readonly struct InstantiationContext<T> where T : UnityEngine.Component
    {
        private readonly IDependencyResolver _resolver;
        private readonly T _original;
        private readonly Transform _parent;
        private readonly bool _worldPositionStays;
        private readonly Vector3? _position;
        private readonly Quaternion _rotation;

        internal InstantiationContext(
            IDependencyResolver resolver,
            T original,
            Transform parent,
            bool worldPositionStays,
            Vector3? position = null,
            Quaternion rotation = default
        )
        {
            _resolver = resolver;
            _original = original;
            _parent = parent;
            _worldPositionStays = worldPositionStays;
            _position = position;
            _rotation = rotation;
        }

        [EditorBrowsable(EditorBrowsableState.Never)]
        public IDependencyResolver Prepare()
        {
            ValidateParent();
            return _resolver;
        }

        [EditorBrowsable(EditorBrowsableState.Never)]
        public PendingInstantiation<T> BeginInstantiation()
        {
            // 의존성을 조회하는 동안 사용자 팩토리가 원본이나 부모의 상태를 바꿀 수 있다.
            ValidateParent();

            var needsStaging = _original.gameObject.activeSelf && _parent.gameObject.activeInHierarchy;

            if (!needsStaging)
            {
                var instance = _position is { } position
                    ? Object.Instantiate(_original, position, _rotation, _parent)
                    : Object.Instantiate(_original, _parent, _worldPositionStays);

                return new PendingInstantiation<T>(instance, activate: false);
            }

            var clone = Object.Instantiate(_original, StagingParent.Get(), _worldPositionStays);
            var pending = new PendingInstantiation<T>(clone, activate: true);

            try
            {
                clone.gameObject.SetActive(false);
                clone.transform.SetParent(_parent, _worldPositionStays);

                // 로컬 스케일과 RectTransform의 크기를 유지한 뒤 월드 좌표만 적용한다.
                if (_position is { } worldPosition)
                {
                    clone.transform.SetPositionAndRotation(worldPosition, _rotation);
                }

                return pending;
            }
            catch
            {
                pending.Abort();
                throw;
            }
        }

        private void ValidateParent()
        {
            if (_resolver is null)
            {
                throw new InvalidOperationException("The instantiation context has not been initialized.");
            }

            if (!_parent.gameObject.scene.IsValid())
            {
                throw new ArgumentException("The parent must belong to a scene.", "parent");
            }

            if (_parent.IsChildOf(_original.transform))
            {
                throw new ArgumentException("The parent must be outside the original hierarchy.", "parent");
            }
        }
    }
}
