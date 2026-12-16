using Microsoft.CodeAnalysis;

using static Macaron.DependencyInjection.Testing.CompilationTestHelper;
using static Macaron.DependencyInjection.Unity.Tests.UnityCompilation;

namespace Macaron.DependencyInjection.Unity.Tests;

public class UnityDiagnosticTests
{
    [TestCase("resolver.Of<View>()", "MADI0019", "View")]
    [TestCase("resolver.Of<Asset>()", "MADI0019", "Asset")]
    [TestCase("registrar.RegisterTransient<View>()", "MADI0019", "View")]
    [TestCase("registrar.RegisterScoped<Asset>()", "MADI0019", "Asset")]
    [TestCase("registrar.RegisterSingleton<object, View>()", "MADI0019", "View")]
    [TestCase("resolver.On(asset)", "MADI0020", "On")]
    [TestCase("resolver.On<View>(view)", "MADI0020", "View")]
    [TestCase("resolver.From(view, parent)", "MADI0020", "From")]
    [TestCase("resolver.From<View>(view, parent)", "MADI0020", "View")]
    public void UnsupportedRequest_ShouldReportOnlyUnityDiagnostic(string call, string expectedId, string token)
    {
        var input = Consumer(
            $$"""
            using Macaron.DependencyInjection;
            using UnityEngine;

            public class View : MonoBehaviour
            {
                [Inject]
                public View() { }
            }

            public class Asset : ScriptableObject { }

            public static class Usage
            {
                public static void Run(
                    IDependencyRegistrar registrar,
                    IDependencyResolver resolver,
                    View view,
                    Asset asset,
                    Transform parent)
                {
                    {{call}};
                }
            }
            """
        );

        var (_, sources, diagnostics) = GenerateWithDiagnostics(input);
        var diagnostic = diagnostics.Single();
        var text = diagnostic.Location.SourceTree!.GetText().ToString(diagnostic.Location.SourceSpan);

        Assert.That(diagnostic.Id, Is.EqualTo(expectedId));
        Assert.That(text, Is.EqualTo(token));
        Assert.That(sources.Any(source => source.SourceText.ToString().Contains("new global::View(")), Is.False);
        Assert.That(sources.Any(source => source.HintName.StartsWith("InstantiationContextExtensions.")), Is.False);
    }

    [Test]
    public void FromUsingCloneMemberWithoutInject_ShouldReportOncePerInvalidCall()
    {
        var input = Consumer(
            """
            using Macaron.DependencyInjection;
            using UnityEngine;

            public sealed class View : MonoBehaviour
            {
                public Child Child;

                [Inject]
                public void Init() { }
            }

            public sealed class Child : MonoBehaviour { }

            public static class Usage
            {
                public static void Run(IDependencyResolver resolver, View original, Transform parent)
                {
                    resolver.From<Child>(original.Child, parent);
                    var view = resolver.From(original, parent).Instantiate();
                    resolver.From(view.Child, parent);
                }
            }
            """
        );

        var (_, _, diagnostics) = GenerateWithDiagnostics(input);
        var tokens = diagnostics.Select(diagnostic =>
        {
            var location = diagnostic.Location;
            return location.SourceTree!.GetText().ToString(location.SourceSpan);
        });

        Assert.That(diagnostics.Select(diagnostic => diagnostic.Id), Is.EqualTo(new[] { "MADI0020", "MADI0020" }));
        Assert.That(tokens, Is.EquivalentTo(new[] { "Child", "From" }));
    }

    [TestCase("[Inject] private void Init() { }", "MADI0018")]
    [TestCase("[Inject] public static void Init() { }", "MADI0015")]
    [TestCase("[Inject] public void Init() { } [Inject] public void Other() { }", "MADI0005")]
    public void InvalidDeclaration_ShouldTakePriorityOverUnityRules(string member, string expectedId)
    {
        var input = Consumer(
            $$"""
            using Macaron.DependencyInjection;
            using UnityEngine;

            public class View : MonoBehaviour
            {
                {{member}}
            }

            public class Usage
            {
                public void Run(IDependencyResolver resolver, View view, Transform parent)
                {
                    resolver.From(view, parent);
                }
            }
            """
        );

        var (_, _, diagnostics) = GenerateWithDiagnostics(input);

        Assert.That(diagnostics.Select(diagnostic => diagnostic.Id), Is.EqualTo(new[] { expectedId }));
    }

    [TestCase("registrar.RegisterTransient<View>()")]
    [TestCase("resolver.Of<View>()")]
    public void AbstractComponent_ShouldReportTargetErrorOnly(string call)
    {
        var input = Consumer(
            $$"""
            using Macaron.DependencyInjection;

            public abstract class View : UnityEngine.MonoBehaviour { }

            public class Usage
            {
                public void Run(IDependencyRegistrar registrar, IDependencyResolver resolver)
                {
                    {{call}};
                }
            }
            """
        );

        var (_, _, diagnostics) = GenerateWithDiagnostics(input);

        Assert.That(diagnostics.Select(diagnostic => diagnostic.Id), Is.EqualTo(new[] { "MADI0003" }));
    }

    [TestCase("registrar.RegisterTransient<View>()")]
    [TestCase("resolver.Of<View>()")]
    public void MethodInjectedComponent_ShouldReportUnityCreationErrorInsteadOfEntryPointMismatch(string call)
    {
        var input = Consumer(
            $$"""
            using Macaron.DependencyInjection;

            public class View : UnityEngine.MonoBehaviour
            {
                [Inject]
                public void Initialize() { }
            }

            public class Usage
            {
                public void Run(IDependencyRegistrar registrar, IDependencyResolver resolver)
                {
                    {{call}};
                }
            }
            """
        );

        var (_, _, diagnostics) = GenerateWithDiagnostics(input);

        Assert.That(diagnostics.Select(diagnostic => diagnostic.Id), Is.EqualTo(new[] { "MADI0019" }));
    }

    [TestCase("resolver.From(asset, parent)")]
    [TestCase("resolver.From(gameObject, parent)")]
    [TestCase("resolver.From(view)")]
    [TestCase("resolver.From(view, parent, position)")]
    public void InvalidFromCall_ShouldBeRejectedByCompilerWithoutGeneratingInstantiation(string call)
    {
        var input = Consumer(
            $$"""
            using Macaron.DependencyInjection;
            using UnityEngine;

            public class Usage
            {
                public void Run(
                    IDependencyResolver resolver,
                    ScriptableObject asset,
                    Component view,
                    GameObject gameObject,
                    Transform parent,
                    Vector3 position)
                {
                    {{call}};
                }
            }
            """
        );

        var (output, sources, diagnostics) = GenerateWithDiagnostics(input);
        var errors = output.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

        Assert.That(diagnostics, Is.Empty);
        Assert.That(errors, Is.Not.Empty);
        Assert.That(sources.Any(source => source.HintName.StartsWith("InstantiationContextExtensions.")), Is.False);
    }
}
