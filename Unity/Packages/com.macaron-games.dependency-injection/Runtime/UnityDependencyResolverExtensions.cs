#nullable enable

using UnityEngine;

namespace Macaron.DependencyInjection
{
    public static class UnityDependencyResolverExtensions
    {
        public static InstantiationContext<T> From<T>(this IDependencyResolver resolver, T original, Transform parent)
            where T : Component
        {
            return new InstantiationContext<T>(resolver, original, parent, worldPositionStays: false);
        }

        public static InstantiationContext<T> From<T>(
            this IDependencyResolver resolver,
            T original,
            Transform parent,
            bool worldPositionStays
        )
            where T : Component
        {
            return new InstantiationContext<T>(resolver, original, parent, worldPositionStays);
        }

        public static InstantiationContext<T> From<T>(
            this IDependencyResolver resolver,
            T original,
            Transform parent,
            Vector3 position,
            Quaternion rotation
        )
            where T : Component
        {
            return new InstantiationContext<T>(resolver, original, parent, worldPositionStays: false, position, rotation);
        }
    }
}
