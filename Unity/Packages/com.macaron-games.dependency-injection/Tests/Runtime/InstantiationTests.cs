using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Macaron.DependencyInjection.Unity.Tests
{
    public class InstantiationTests
    {
        private Transform _parent;
        private GameObject _original;
        private InjectionTarget _target;
        private IDependencyContainer _container;

        [SetUp]
        public void SetUp()
        {
            _parent = new GameObject("Parent").transform;
            _original = new GameObject("Original");
            _target = _original.AddComponent<InjectionTarget>();
            _container = DependencyContainerFactory.Create(registrar =>
            {
                registrar.RegisterInstance("resolved", tag: 3);
            });
        }

        [TearDown]
        public void TearDown()
        {
            _container.Dispose();
            Object.Destroy(_original);
            Object.Destroy(_parent.gameObject);
        }

        [Test]
        public void ActiveClone_InjectsOnlyMatchingComponentBeforeAwakeWithoutDisablingOriginal()
        {
            var second = _original.AddComponent<InjectionTarget>();
            var events = second.Calls;

            var clone = _container.From(second, _parent).Instantiate();

            Assert.That(second.Calls, Is.EqualTo(events));
            Assert.That(second.Service, Is.Null);
            Assert.That(clone.Calls, Is.EqualTo("Inject Awake Enable "));
            Assert.That(clone.Service, Is.EqualTo("resolved"));
            Assert.That(clone.ParentAtInjection, Is.EqualTo(_parent));
            Assert.That(clone.GetComponents<InjectionTarget>()[0].Service, Is.Null);
        }

        [Test]
        public void InactiveOriginal_RemainsInactiveAndReusesContext()
        {
            _original.SetActive(false);
            var context = _container.From(_target, _parent);

            var first = context.Instantiate();
            var second = context.Instantiate();

            Assert.That(first, Is.Not.EqualTo(second));
            Assert.That(first.gameObject.activeSelf, Is.False);
            Assert.That(second.Calls, Is.EqualTo("Inject "));
            Assert.That(_original.activeSelf, Is.False);
        }

        [Test]
        public void InactiveParent_DefersAwakeUntilParentActivation()
        {
            _parent.gameObject.SetActive(false);

            var clone = _container.From(_target, _parent).Instantiate();

            Assert.That(clone.gameObject.activeSelf, Is.True);
            Assert.That(clone.Calls, Is.EqualTo("Inject "));

            _parent.gameObject.SetActive(true);

            Assert.That(clone.Calls, Is.EqualTo("Inject Awake Enable "));
        }

        [Test]
        public void DefaultContext_RejectsUse()
        {
            var context = default(InstantiationContext<InjectionTarget>);

            Assert.Throws<InvalidOperationException>(() => context.Instantiate());
        }

        [Test]
        public void OriginalOrChildParent_IsRejectedBeforeResolution()
        {
            var calls = 0;
            using var container = DependencyContainerFactory.Create(registrar =>
            {
                registrar.RegisterTransient<string>(() =>
                {
                    calls++;
                    return "unexpected";
                }, tag: 3);
            });
            _parent.SetParent(_original.transform);

            Assert.Throws<ArgumentException>(() => container.From(_target, _parent).Instantiate());
            Assert.Throws<ArgumentException>(() => container.From(_target, _target.transform).Instantiate());
            Assert.That(calls, Is.Zero);
        }

        [Test]
        public void FactoryReparentsDestination_RechecksHierarchyBeforeCloning()
        {
            using var container = DependencyContainerFactory.Create(registrar =>
            {
                registrar.RegisterTransient<string>(() =>
                {
                    _parent.SetParent(_original.transform);
                    return "resolved";
                }, tag: 3);
            });

            var error = Assert.Throws<ArgumentException>(() => container.From(_target, _parent).Instantiate());

            Assert.That(error.ParamName, Is.EqualTo("parent"));
            Assert.That(_parent.childCount, Is.Zero);
        }

        [Test]
        public void FailedResolution_DoesNotClone()
        {
            var failure = new InvalidOperationException();
            using var container = DependencyContainerFactory.Create(registrar =>
            {
                registrar.RegisterTransient<string>((Func<string>)(() => throw failure), tag: 3);
            });

            var error = Assert.Throws<InvalidOperationException>(() => container.From(_target, _parent).Instantiate());

            Assert.That(error, Is.SameAs(failure));
            Assert.That(_parent.childCount, Is.Zero);
        }

        [UnityTest]
        public IEnumerator FailedInjection_DestroysWholeCloneWithoutActivation()
        {
            var failure = new InvalidOperationException();
            new GameObject("Child").transform.SetParent(_original.transform);

            var error = Assert.Throws<InvalidOperationException>(() => _container.From(_target, _parent).Instantiate(failure));

            Assert.That(error, Is.SameAs(failure));
            var clone = _parent.GetChild(0).GetComponent<InjectionTarget>();
            Assert.That(clone.Calls, Is.EqualTo("Inject "));
            Assert.That(clone.gameObject.activeInHierarchy, Is.False);

            yield return null;

            Assert.That(_parent.childCount, Is.Zero);
            Assert.That(_original.transform.childCount, Is.EqualTo(1));
        }

        [Test]
        public void LocalScopeDisposal_LeavesCloneWithCaller()
        {
            var scope = _container.CreateLocalScope();
            var clone = scope.From(_target, _parent).Instantiate();

            scope.Dispose();

            Assert.That(clone.gameObject.activeSelf, Is.True);
            Assert.That(_parent.childCount, Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Reparenting_MatchesUnityTransform(bool worldPositionStays)
        {
            _parent.SetPositionAndRotation(new Vector3(1, 2, 3), Quaternion.Euler(15, 30, 45));
            _parent.localScale = new Vector3(2, -3, 4);
            _target.transform.SetPositionAndRotation(new Vector3(-3, 4, 5), Quaternion.Euler(0, 90, 0));

            var expected = Object.Instantiate(_target, _parent, worldPositionStays);
            var actual = _container.From(_target, _parent, worldPositionStays).Instantiate();

            Assert.That(Vector3.Distance(actual.transform.localPosition, expected.transform.localPosition), Is.LessThan(0.001f));
            Assert.That(Vector3.Distance(actual.transform.localScale, expected.transform.localScale), Is.LessThan(0.001f));
            Assert.That(Quaternion.Angle(actual.transform.localRotation, expected.transform.localRotation), Is.LessThan(0.1f));
        }

        [Test]
        public void ExplicitPose_PreservesStretchedRectAndScale()
        {
            var rect = _original.AddComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.sizeDelta = new Vector2(45, 20);
            var destination = _parent.gameObject.AddComponent<RectTransform>();
            _parent = destination;
            destination.localScale = new Vector3(2, 3, 4);
            var position = new Vector3(1, 2, 3);
            var rotation = Quaternion.Euler(40, 50, 60);

            var expected = Object.Instantiate(_target, position, rotation, _parent);
            var actual = _container.From(_target, _parent, position, rotation).Instantiate();

            Assert.That(Vector3.Distance(actual.transform.position, position), Is.LessThan(0.001f));
            Assert.That(Quaternion.Angle(actual.transform.rotation, rotation), Is.LessThan(0.1f));
            Assert.That(actual.transform.localScale, Is.EqualTo(expected.transform.localScale));
            Assert.That(((RectTransform)actual.transform).sizeDelta, Is.EqualTo(((RectTransform)expected.transform).sizeDelta));
        }
    }
}
