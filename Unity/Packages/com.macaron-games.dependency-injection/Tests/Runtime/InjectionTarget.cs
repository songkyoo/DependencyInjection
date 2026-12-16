using System;
using UnityEngine;

namespace Macaron.DependencyInjection.Unity.Tests
{
    public sealed class InjectionTarget : MonoBehaviour
    {
        public string Calls { get; private set; } = "";
        public string Service { get; private set; }
        public Transform ParentAtInjection { get; private set; }

        [Inject]
        public void Initialize([Tag(3)] string service, [Assisted] Exception failure = null)
        {
            Calls += "Inject ";
            ParentAtInjection = transform.parent;
            Service = service;

            if (failure != null)
            {
                throw failure;
            }
        }

        private void Awake() => Calls += "Awake ";
        private void OnEnable() => Calls += "Enable ";
        private void OnDisable() => Calls += "Disable ";
    }
}
