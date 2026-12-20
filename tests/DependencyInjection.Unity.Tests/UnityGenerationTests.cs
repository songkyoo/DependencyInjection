using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

using static Macaron.DependencyInjection.Testing.CompilationTestHelper;
using static Macaron.DependencyInjection.Unity.Tests.UnityCompilation;

namespace Macaron.DependencyInjection.Unity.Tests;

public class UnityGenerationTests
{
    [TestCase("Prepare")]
    [TestCase("BeginInstantiation")]
    public void InstantiationContext_ShouldRejectDirectCallsToInterfaceMethods(string method)
    {
        var input = Consumer(
            $$"""
            using Macaron.DependencyInjection;
            using UnityEngine;

            public class Usage
            {
                public void Run(InstantiationContext<Component> context)
                {
                    context.{{method}}();
                }
            }
            """
        );

        var errors = input.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var error = errors.Single();
        var member = error.Location.SourceTree!.GetText().ToString(error.Location.SourceSpan);

        Assert.That(error.Id, Is.EqualTo("CS1061"));
        Assert.That(member, Is.EqualTo(method));
    }

    [Test]
    public void Instantiate_ShouldUseLfForGeneratedSource()
    {
        var input = Consumer(
            """
            using Macaron.DependencyInjection;
            using UnityEngine;

            public sealed class View : MonoBehaviour
            {
                [Inject]
                public void Initialize([Tag(1)] string value) { }
            }

            public class Usage
            {
                public View Spawn(IDependencyResolver resolver, View view, Transform parent)
                {
                    return resolver.From(view, parent).Instantiate();
                }
            }
            """
        );

        var (output, sources) = Generate(input);
        var instantiation = sources.Single(source => source.HintName.StartsWith("InstantiationContextExtensions."));

        AssertCompiles(output);
        Assert.That(instantiation.SourceText.ToString(), Does.Not.Contain("\r").And.EndWith("\n"));
    }

    [Test]
    public void Instantiate_ShouldSeparateCloningInjectionAndControlFlow()
    {
        var input = Consumer(
            """
            using Macaron.DependencyInjection;
            using UnityEngine;

            public sealed class View : MonoBehaviour
            {
                [Inject]
                public void Initialize(string label, [Assisted] int id) { }
            }

            public class Usage
            {
                public View Spawn(IDependencyResolver resolver, View view, Transform parent)
                {
                    return resolver.From(view, parent).Instantiate(42);
                }
            }
            """
        );

        var (output, sources) = Generate(input);
        var instantiation = sources.Single(source => source.HintName.StartsWith("InstantiationContextExtensions."));
        var expected =
            """
                        string dependency0 = resolver.Resolve<string>();

                        var pending = ContextAccess<global::View>.BeginInstantiation(ref context);

                        try
                        {
                            pending.Instance.Initialize(
                                /* label */ dependency0,
                                id
                            );

                            return pending.Complete();
                        }
                        catch
                        {
                            pending.Abort();

                            throw;
                        }
            """.ReplaceLineEndings("\n");

        AssertCompiles(output);
        Assert.That(instantiation.SourceText.ToString(), Does.Contain(expected));
    }

    [Test]
    public void FromAndOnForSameType_ShouldGenerateSeparateExtensionsAndBindInferredClone()
    {
        var input = Consumer(
            """
            #nullable enable
            using Macaron.DependencyInjection;
            using UnityEngine;

            public sealed class View : MonoBehaviour
            {
                [Inject]
                public void @event(
                    [Tag(3)] string text,
                    [Assisted] in int pending,
                    [Assisted] string? resolver = null,
                    [Assisted] params int[] context)
                {
                }
            }

            public static class Usage
            {
                public static void Run(IDependencyResolver resolver, View original, Transform parent)
                {
                    var context = resolver.From(original, parent);
                    var clone = context.Instantiate(pending: 1);
                    resolver.On(clone).Inject(2, "provided", 3);
                    resolver.From(clone, parent, true).Instantiate(4);
                    resolver.From<View>(original, parent, default, default).Instantiate(5);
                    resolver.On(resolver.From(original, parent).Instantiate(6)).Inject(7);
                }
            }
            """
        );

        var (output, sources) = Generate(input);
        var instantiation = sources.Single(source => source.HintName.StartsWith("InstantiationContextExtensions."));
        var injection = sources.Single(source => source.HintName.StartsWith("InjectionContextExtensions."));
        var code = instantiation.SourceText.ToString();

        AssertCompiles(output);
        Assert.That(code, Does.Contain("private static readonly object"));
        Assert.That(injection.SourceText.ToString(), Does.Contain("private static readonly object"));

        var prepare = code.IndexOf(".Prepare(ref ", StringComparison.Ordinal);
        var resolve = code.IndexOf(".Resolve<", StringComparison.Ordinal);
        var clone = code.IndexOf(".BeginInstantiation(ref ", StringComparison.Ordinal);

        Assert.That(prepare, Is.GreaterThan(0));
        Assert.That(prepare, Is.LessThan(resolve));
        Assert.That(resolve, Is.LessThan(clone));
    }

    [Test]
    public void FromMethodGroup_ShouldBindExternalTarget()
    {
        var external = CreateCompilation(
            """
            public sealed class Widget : UnityEngine.MonoBehaviour
            {
                [Macaron.DependencyInjection.Inject]
                public void Init([Macaron.DependencyInjection.Assisted] int id) { }
            }
            """,
            "Widgets",
            Engine
        );
        var input = Consumer(
            """
            using System;
            using Macaron.DependencyInjection;
            using UnityEngine;

            public class Usage
            {
                public Widget Run(IDependencyResolver resolver, Widget view, Transform parent)
                {
                    Func<Widget, Transform, InstantiationContext<Widget>> spawn = resolver.From;
                    return spawn(view, parent).Instantiate(1);
                }
            }
            """,
            MetadataReference.CreateFromImage(EmitAssembly(external))
        );

        var (output, _) = Generate(input);

        AssertCompiles(output);
    }

    [Test]
    public void ExplicitFactoriesAndInstances_ShouldPermitUnityObjects()
    {
        var input = Consumer(
            """
            using Macaron.DependencyInjection;
            using UnityEngine;

            public sealed class Asset : ScriptableObject
            {
                [Inject]
                public void Initialize() { }
            }

            public sealed class View : MonoBehaviour { }

            public class Usage
            {
                public void Run(IDependencyResolver resolver, IDependencyRegistrar registrar, Asset asset, View view)
                {
                    registrar.RegisterInstance(view);
                    registrar.RegisterTransient<Asset>(() => asset);
                    resolver.On(asset).Inject();
                }
            }
            """
        );

        var (output, _) = Generate(input);

        AssertCompiles(output);
    }

    [Test]
    public void WithoutUnityReferences_ShouldSupportOrdinaryCreation()
    {
        var (output, sources) = Generate(
            """
            using Macaron.DependencyInjection;

            public class Item { }

            public class Usage
            {
                public Item Run(IDependencyResolver resolver) => resolver.Of<Item>().Create();
            }
            """
        );

        AssertCompiles(output);
        Assert.That(sources.Any(source => source.SourceText.ToString().Contains("UnityEngine")), Is.False);
    }

    [Test]
    public void UnrelatedFromMethod_ShouldNotRequestGeneration()
    {
        var input = Consumer(
            """
            using Macaron.DependencyInjection;
            using UnityEngine;

            public static class Other
            {
                public static T From<T>(this IDependencyResolver resolver, T item, int count) => item;

                public static Component Run(IDependencyResolver resolver, Component item) => resolver.From(item, 1);
            }
            """
        );

        var (output, sources) = Generate(input);

        AssertCompiles(output);
        Assert.That(sources.Any(source => source.HintName.StartsWith("InstantiationContextExtensions.")), Is.False);
    }

    [Test]
    public void ConditionalFromAndStaticCall_ShouldBindNullableAssistedValuesWithoutWarnings()
    {
        var input = Consumer(
            """
            using Macaron.DependencyInjection;
            using UnityEngine;

            public class View : MonoBehaviour
            {
                [Inject]
                public void Init([Assisted] string name = null) { }
            }

            public static class Usage
            {
                public static View Run(IDependencyResolver resolver, View view, Transform parent)
                {
                    resolver?.From(view, parent).Instantiate();
                    return UnityDependencyResolverExtensions.From(resolver, view, parent).Instantiate();
                }
            }
            """
        );

        var (output, _) = Generate(input);
        var warnings = output.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Warning);

        AssertCompiles(output);
        Assert.That(warnings, Is.Empty);
    }

    [Test]
    public void RemovingFrom_ShouldKeepOnAndRemoveOnlyInstantiation()
    {
        const string source = """
            using Macaron.DependencyInjection;
            using UnityEngine;

            public class View : MonoBehaviour
            {
                [Inject]
                public void Init() { }
            }

            public class Usage
            {
                public void Run(IDependencyResolver resolver, View view, Transform parent)
                {
                    resolver.From(view, parent).Instantiate();
                    resolver.On(view).Inject();
                }
            }
            """;
        var input = Consumer(source);
        var driver = CreateDriver(trackIncrementalSteps: true)
            .RunGeneratorsAndAnalyze(input, out var first, out var diagnostics);

        Assert.That(diagnostics, Is.Empty);
        AssertCompiles(first);

        var updated = CSharpSyntaxTree.ParseText(
            source.Replace("resolver.From(view, parent).Instantiate();", ""),
            InputParseOptions,
            "Input.cs"
        );
        driver = driver.RunGeneratorsAndAnalyze(
            input.ReplaceSyntaxTree(input.SyntaxTrees.Single(), updated),
            out var output,
            out diagnostics
        );
        var result = driver.GetRunResult().Results.Single();
        var injection = result.TrackedSteps["InjectionSource"].Single().Outputs.Single();

        Assert.That(diagnostics, Is.Empty);
        AssertCompiles(output);
        Assert.That(output.GetTypeByMetadataName("Macaron.DependencyInjection.InstantiationContextExtensions"), Is.Null);
        Assert.That(injection.Reason, Is.EqualTo(IncrementalStepRunReason.Cached));
    }

    [Test]
    public void FromUsingMembersOfSuccessiveClones_ShouldGenerateEachTypeOnceAndBindOn()
    {
        var input = Consumer(
            """
            using Macaron.DependencyInjection;
            using UnityEngine;

            public sealed class Panel : MonoBehaviour
            {
                public Button Button;

                [Inject]
                public void Init() { }
            }

            public sealed class Button : MonoBehaviour
            {
                public Label Label;

                [Inject]
                public void Init([Assisted] int index) { }
            }

            public sealed class Label : MonoBehaviour
            {
                [Inject]
                public void Init() { }
            }

            public static class Usage
            {
                public static void Run(IDependencyResolver resolver, Panel original, Transform parent)
                {
                    var panel = resolver.From(original, parent).Instantiate();
                    var button = resolver.From(panel.Button, parent).Instantiate(1);
                    var label = resolver.From(button.Label, parent).Instantiate();
                    resolver.From(resolver.From(panel.Button, parent).Instantiate(2).Label, parent).Instantiate();
                    resolver.On(label).Inject();
                }
            }
            """
        );

        var (output, sources) = Generate(input);
        var methods = sources.Where(source => source.HintName.StartsWith("InstantiationContextExtensions."));
        var helper = sources.Single(source => source.HintName.StartsWith("InstantiationContextAccess."));
        var code = helper.SourceText.ToString();

        AssertCompiles(output);
        Assert.That(methods.Count(), Is.EqualTo(3));
        Assert.That(code, Does.Contain("private static class ContextAccess<T>"));
        Assert.That(code, Does.Contain("where TContext : struct, global::Macaron.DependencyInjection.IInstantiationContext<T>"));
        Assert.That(code, Does.Not.Contain("\r").And.EndWith("\n"));
    }

    [Test]
    public void CreateInsideFromAndFromInsideFactory_ShouldBindAllStages()
    {
        var input = Consumer(
            """
            using Macaron.DependencyInjection;
            using UnityEngine;

            public sealed class View : MonoBehaviour
            {
                [Inject]
                public void Init() { }
            }

            public sealed class Source
            {
                public View Original { get; set; }
            }

            public class Usage
            {
                public void Run(IDependencyRegistrar registrar, IDependencyResolver resolver, Transform parent)
                {
                    registrar.RegisterTransient<View>(() =>
                        resolver.From(resolver.Of<Source>().Create().Original, parent).Instantiate());
                    var first = resolver.From(resolver.Of<Source>().Create().Original, parent).Instantiate();
                    resolver.On(resolver.From(first, parent).Instantiate()).Inject();
                }
            }
            """
        );

        var (output, _) = Generate(input);

        AssertCompiles(output);
    }
}
