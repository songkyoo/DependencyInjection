using Microsoft.CodeAnalysis;

using static Macaron.DependencyInjection.Testing.CompilationTestHelper;

namespace Macaron.DependencyInjection.Generator.Tests;

public class MethodInjectionDiagnosticTests
{
    [TestCase("resolver.Of<Service>().Create();")]
    [TestCase("var context = resolver.Of<Service>(); context.Create();")]
    [TestCase("System.Func<CreationContext<Service>> of = resolver.Of<Service>;")]
    public void OfOnMethodInjectedType_ShouldDiagnoseCallWithoutGeneratingAnExtension(string call)
    {
        var (_, sources, diagnostics) = GenerateWithDiagnostics(
            $$"""
            using Macaron.DependencyInjection;

            public class Service
            {
                [Inject] public void Initialize() { }
            }

            public class Configuration
            {
                public void Configure(IDependencyResolver resolver) { {{call}} }
            }
            """
        );
        var diagnostic = diagnostics.Single();
        var locationText = diagnostic.Location.SourceTree!.GetText().ToString(diagnostic.Location.SourceSpan);

        Assert.That(diagnostic.Id, Is.EqualTo("MADI0017"));
        Assert.That(locationText, Is.EqualTo("Of"));
        Assert.That(sources.Any(source => source.HintName.StartsWith("InjectionContextExtensions.")), Is.False);
    }

    [TestCase("resolver.On(service).Inject();")]
    [TestCase("var context = resolver.On(service); context.Inject();")]
    public void OnWithoutInjectionMethod_ShouldDiagnoseCallWithoutSelectingConstructor(string call)
    {
        var (_, sources, diagnostics) = GenerateWithDiagnostics(
            $$"""
            using Macaron.DependencyInjection;

            public class Service
            {
                public Service() { }

                public Service(int value) { }
            }

            public class Configuration
            {
                public void Configure(IDependencyResolver resolver, Service service) { {{call}} }
            }
            """
        );
        var diagnostic = diagnostics.Single();
        var locationText = diagnostic.Location.SourceTree!.GetText().ToString(diagnostic.Location.SourceSpan);

        Assert.That(diagnostic.Id, Is.EqualTo("MADI0017"));
        Assert.That(locationText, Is.EqualTo("On"));
        Assert.That(sources.Any(source => source.HintName.StartsWith("InjectionContextExtensions.")), Is.False);
    }

    [TestCase("private")]
    [TestCase("protected")]
    [TestCase("private protected")]
    public void InaccessibleMethod_ShouldBlockTargetWithoutAffectingOtherTargets(string accessibility)
    {
        var (compilation, sources, diagnostics) = GenerateWithDiagnostics(
            $$"""
            using Macaron.DependencyInjection;

            public class Service
            {
                [Inject] {{accessibility}} void Initialize() { }
            }

            public class Valid
            {
                [Inject] public void Initialize() { }
            }

            public class Configuration
            {
                public void Configure(IDependencyResolver resolver, Service service, Valid valid)
                {
                    resolver.On(service);
                    resolver.On(service);
                    resolver.On(valid);
                }
            }
            """
        );

        Assert.That(diagnostics.Select(diagnostic => diagnostic.Id), Is.EqualTo(["MADI0018"]));
        Assert.That(sources.Count(source => source.HintName.StartsWith("InjectionContextExtensions.")), Is.EqualTo(1));
        AssertCompiles(compilation);
    }

    [TestCase("container.On(service).Inject();", "CS7036")]
    [TestCase("container.On(service).Inject(1, 2);", "CS1501")]
    [TestCase("container.On(service).Inject(\"wrong\");", "CS1503")]
    [TestCase("container.On(service).Inject(unknown: 1);", "CS1739")]
    public void IncorrectAssistedArguments_ShouldRemainCompilerErrors(string call, string expectedId)
    {
        var (compilation, _, diagnostics) = GenerateWithDiagnostics(
            $$"""
            using Macaron.DependencyInjection;

            public class Service
            {
                [Inject] public void Initialize([Assisted] int value) { }
            }

            public class Configuration
            {
                public void Configure(IDependencyResolver container, Service service) { {{call}} }
            }
            """
        );

        Assert.That(diagnostics, Is.Empty);
        Assert.That(
            compilation
                .GetDiagnostics()
                .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
                .Select(diagnostic => diagnostic.Id),
            Does.Contain(expectedId)
        );
    }

    [TestCase("struct")]
    [TestCase("readonly struct")]
    public void StructOnCall_ShouldFailTheClassConstraint(string declaration)
    {
        var (compilation, sources, diagnostics) = GenerateWithDiagnostics(
            $$"""
            using Macaron.DependencyInjection;

            public {{declaration}} State { }

            public class Configuration
            {
                public void Configure(IDependencyResolver resolver, State state)
                {
                    resolver.On(state);
                }
            }
            """
        );
        var compilerErrors = compilation.GetDiagnostics()
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .Select(diagnostic => diagnostic.Id);

        Assert.That(diagnostics, Is.Empty);
        Assert.That(compilerErrors, Is.EqualTo(["CS0452"]));
        Assert.That(sources.Any(source => source.HintName.StartsWith("InjectionContextExtensions.")), Is.False);
    }

    [Test]
    public void ExternalPrivateMethod_WithInjectCall_ShouldReportAccessibilityWithoutFallback()
    {
        var external = EmitAssembly(CreateCompilation(
            """
            using Macaron.DependencyInjection;

            public class Service
            {
                [Inject] private void Initialize() { }
            }
            """,
            assemblyName: "ExternalServices"
        ));
        var (_, _, diagnostics) = GenerateWithDiagnostics(
            """
            using Macaron.DependencyInjection;

            public class Configuration
            {
                public void Configure(IDependencyResolver resolver) { resolver.On(new Service()).Inject(); }
            }
            """,
            additionalReferences: MetadataReference.CreateFromImage(external)
        );

        Assert.That(diagnostics.Select(diagnostic => diagnostic.Id), Is.EqualTo(["MADI0018"]));
    }

    [Test]
    public void UserExtensionWithSameName_ShouldRemainOutsideLibraryEntryPointDiagnostics()
    {
        var (compilation, _, diagnostics) = GenerateWithDiagnostics(
            """
            using Macaron.DependencyInjection;
            public class Service
            {
                [Inject] public void Initialize() { }
            }
            public static class UserExtensions
            {
                public static int Create(this InjectionContext<Service> context) => 42;
            }
            public class Configuration
            {
                public int Configure(IDependencyResolver resolver, Service service) => resolver.On(service).Create();
            }
            """
        );

        Assert.That(diagnostics, Is.Empty);
        AssertCompiles(compilation);
    }

}
