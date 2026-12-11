using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

using static Macaron.DependencyInjection.Testing.CompilationTestHelper;

namespace Macaron.DependencyInjection.Generator.Tests;

public class CreationGenerationTests
{
    private const string ClosedTypes =
        """
        namespace A
        {
            public class Service<T> { }
        }
        namespace B
        {
            public class Service<T> { }
        }

        public class Outer<T>
        {
            public struct Inner { }
        }

        public struct Empty { }
        """;

    private const string ClosedTypeConsumer =
        """
        using Macaron.DependencyInjection;

        public static class Probe
        {
            public static bool Run()
            {
                using var container = DependencyContainerFactory.Create(_ => { });

                return container.Of<A.Service<int>>().Create() != null
                    && container.Of<A.Service<string>>().Create() != null
                    && container.Of<B.Service<int>>().Create() != null
                    && container.Of<Outer<string>.Inner>().Create().Equals(new Outer<string>.Inner())
                    && container.Of<Empty>().Create().Equals(new Empty());
            }
        }
        """;

    [TestCase("resolver.Of<Service>()")]
    [TestCase("IDependencyResolverExtensions.Of<Service>(resolver)")]
    [TestCase("resolver?.Of<Service>()")]
    public void OfInvocation_ShouldGenerateCreateAndShareRegisteredFactory(string expression)
    {
        var (compilation, sources) = Generate(
            $$"""
            using System;
            using Macaron.DependencyInjection;

            public class Service { }

            public static class Probe
            {
                public static bool Run()
                {
                    using var container = DependencyContainerFactory.Create(r => r.RegisterTransient<Service>());
                    IDependencyResolver resolver = container;
                    return {{expression}}.Create() is Service;
                }
            }
            """
        );

        Assert.That(Execute<bool>(compilation), Is.True);
        Assert.That(sources.Count(source => source.HintName.StartsWith("InjectionContextExtensions.")), Is.EqualTo(1));

        var factories = sources.Single(source => source.HintName.StartsWith("Factories.")).SourceText.ToString();

        Assert.That(factories.Split("factories.Add(").Length - 1, Is.EqualTo(1));

        var creation = sources.Single(source => source.HintName.StartsWith("InjectionContextExtensions."));

        Assert.That(creation.HintName, Does.Match(@"^InjectionContextExtensions.Service_0\.[0-9a-f]{8}\.g\.cs$"));
        Assert.That(creation.SourceText.ToString(), Does.Contain("var resolver = context.Resolver;"));
        Assert.That(creation.SourceText.ToString(), Does.Contain("return new global::Service();"));
    }

    [Test]
    public void OfMethodGroup_ShouldDiscoverUnregisteredTarget()
    {
        var (compilation, sources) = Generate(
            """
            using System;
            using Macaron.DependencyInjection;

            public class Service { }

            public static class Probe
            {
                public static bool Run()
                {
                    using var container = DependencyContainerFactory.Create(_ => { });
                    IDependencyResolver resolver = container;
                    Func<CreationContext<Service>> getContext = resolver.Of<Service>;

                    return getContext().Create() is Service;
                }
            }
            """
        );

        Assert.That(Execute<bool>(compilation), Is.True);
        Assert.That(sources.Count(source => source.HintName.StartsWith("InjectionContextExtensions.")), Is.EqualTo(1));
    }

    [Test]
    public void UnregisteredClosedTypes_ShouldGenerateDistinctCreationFiles()
    {
        var input = CreateCompilation(ClosedTypeConsumer)
            .AddSyntaxTrees(CSharpSyntaxTree.ParseText(ClosedTypes, InputParseOptions, "Types.cs"));
        var (compilation, sources) = Generate(input);

        Assert.That(Execute<bool>(compilation), Is.True);
        Assert.That(sources.Count(source => source.HintName.StartsWith("InjectionContextExtensions.")), Is.EqualTo(5));
        Assert.That(sources.Select(source => source.HintName).Distinct().Count(), Is.EqualTo(sources.Length));
    }

    [Test]
    public void ExternalClosedTypes_ShouldGenerateAndExecuteInConsumerAssembly()
    {
        var external = EmitAssembly(CreateCompilation(ClosedTypes, "ExternalServices"));
        var (compilation, sources) = Generate(ClosedTypeConsumer, additionalReferences: MetadataReference.CreateFromImage(external));

        Assert.That(Execute<bool>(compilation, external), Is.True);
        Assert.That(sources.Count(source => source.HintName.StartsWith("InjectionContextExtensions.")), Is.EqualTo(5));
        Assert.That(sources.Select(source => source.HintName).Distinct().Count(), Is.EqualTo(sources.Length));
    }

    [Test]
    public void OptionalAndParamsParameters_ShouldResolveRegisteredValues()
    {
        var (compilation, _) = Generate(
            """
            using Macaron.DependencyInjection;

            public class Service
            {
                public string Value { get; }

                public Service(string value = "fallback", params int[] values)
                {
                    Value = value + values.Length;
                }
            }

            public static class Probe
            {
                public static string Run()
                {
                    using var container = DependencyContainerFactory.Create(registrar =>
                    {
                        registrar.RegisterInstance(instance: "resolved");
                        registrar.RegisterInstance(instance: new[] { 1, 2 });
                    });

                    return container.Of<Service>().Create().Value;
                }
            }
            """
        );

        Assert.That(Execute<string>(compilation), Is.EqualTo("resolved2"));
    }

    [Test]
    public void MissingOptionalDependency_ShouldUseDeclaredDefaultValue()
    {
        var (compilation, _) = Generate(
            """
            using Macaron.DependencyInjection;

            public class Service
            {
                public string Value { get; }

                public Service(string value = "fallback") { Value = value; }
            }

            public static class Probe
            {
                public static bool Run()
                {
                    using var container = DependencyContainerFactory.Create(_ => { });

                    return container.Of<Service>().Create().Value == "fallback";
                }
            }
            """
        );

        Assert.That(Execute<bool>(compilation), Is.True);
    }

    [Test]
    public void MissingParamsArray_ShouldFailInsteadOfCreatingEmptyArray()
    {
        var (compilation, _) = Generate(
            """
            using System;
            using Macaron.DependencyInjection;

            public class Service
            {
                public Service(params int[] values) { }
            }

            public static class Probe
            {
                public static bool Run()
                {
                    using var container = DependencyContainerFactory.Create(_ => { });

                    try { container.Of<Service>().Create(); }
                    catch (InvalidOperationException) { return true; }

                    return false;
                }
            }
            """
        );

        Assert.That(Execute<bool>(compilation), Is.True);
    }

    [TestCase("struct")]
    [TestCase("readonly struct")]
    public void OfStruct_ShouldUseTheMarkedConstructor(string type)
    {
        var (compilation, _) = Generate(
            $$"""
            using Macaron.DependencyInjection;

            public {{type}} State
            {
                public int Value { get; }

                [Inject]
                public State(int dependency, [Assisted] int increment)
                {
                    Value = dependency + increment;
                }
            }

            public static class Probe
            {
                public static int Run()
                {
                    using var container = DependencyContainerFactory.Create(registrar => registrar.RegisterInstance(40));
                    return container.Of<State>().Create(increment: 2).Value;
                }
            }
            """
        );

        Assert.That(Execute<int>(compilation), Is.EqualTo(42));
    }

    [Test]
    public void DefaultContext_ShouldFailEvenWithoutDependencies()
    {
        var (compilation, _) = Generate(
            """
            using System;
            using Macaron.DependencyInjection;

            public class Service { }

            public static class Probe
            {
                public static bool Run()
                {
                    Func<IDependencyResolver, CreationContext<Service>> forService = IDependencyResolverExtensions.Of<Service>;

                    try { default(CreationContext<Service>).Create(); return false; }
                    catch (InvalidOperationException) { return true; }
                }
            }
            """
        );

        Assert.That(Execute<bool>(compilation), Is.True);
    }

    [Test]
    public void UnrelatedOfMethod_ShouldNotDiscoverTarget()
    {
        var (compilation, sources) = Generate(
            """
            public class Fake
            {
                public static void Of<T>() { }
            }
            public class Probe
            {
                public void Run() { Fake.Of<object>(); }
            }
            """
        );

        Assert.That(sources, Has.Length.EqualTo(2));
        AssertCompiles(compilation);
    }
    [Test]
    public void PrimaryRecordConstructor_ShouldSupportCreateCallsInsideItsDeclaringType()
    {
        var (compilation, _) = Generate(
            """
            using Macaron.DependencyInjection;

            public sealed record Service(string Value)
            {
                public static Service From(IDependencyResolver resolver)
                {
                    return resolver.Of<Service>().Create();
                }
            }

            public static class Probe
            {
                public static string Run()
                {
                    using var container = DependencyContainerFactory.Create(registrar => registrar.RegisterInstance(instance: "primary"));
                    return Service.From(container).Value;
                }
            }
            """
        );

        Assert.That(Execute<string>(compilation), Is.EqualTo("primary"));
    }


}
