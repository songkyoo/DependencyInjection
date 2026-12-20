using System.Reflection;
using System.Reflection.Emit;
using Microsoft.CodeAnalysis;

using static Macaron.DependencyInjection.Testing.CompilationTestHelper;

namespace Macaron.DependencyInjection.Generator.Tests;

public class GeneratedSourceTests
{
    [Test]
    public void CreateAndFactory_ShouldLabelPreparedArgumentsAndSeparateReturn()
    {
        var (compilation, sources) = Generate(
            """
            using Macaron.DependencyInjection;

            public class Service
            {
                public Service(in int collector, string key = "a,b") { }
            }

            public static class Usage
            {
                public static void Run(IDependencyRegistrar registrar, IDependencyResolver resolver)
                {
                    registrar.RegisterTransient<Service>();
                    resolver.Of<Service>().Create();
                }
            }
            """
        );
        var creation = sources.Single(source => source.HintName.StartsWith("InjectionContextExtensions."));
        var factories = sources.Single(source => source.HintName.StartsWith("Factories."));
        var expected =
            """
                        int dependency0 = resolver.Resolve<int>();
                        string dependency1 = resolver.Contains<string>()
                            ? (string)resolver.Resolve<string>()
                            : (string)"a,b";

                        return new global::Service(
                            /* collector */ in dependency0,
                            /* key */ dependency1
                        );
            """.ReplaceLineEndings("\n");

        AssertCompiles(compilation);
        Assert.That(creation.SourceText.ToString(), Does.Contain(expected));
        Assert.That(factories.SourceText.ToString(), Does.Contain(expected));
    }

    [Test]
    public void Inject_ShouldLabelOnlyDependenciesAndKeepAssistedParametersOnSeparateLines()
    {
        var (compilation, sources) = Generate(
            """
            using Macaron.DependencyInjection;

            public class View
            {
                [Inject]
                public void Initialize([Assisted] int id, int count = 3, [Assisted] string text = "a,b") { }
            }

            public static class Usage
            {
                public static void Run(IDependencyResolver resolver) => resolver.On(new View()).Inject(1);
            }
            """
        );
        var injection = sources.Single(source => source.HintName.StartsWith("InjectionContextExtensions."));
        var expected =
            """
                    internal static void Inject(
                        this global::Macaron.DependencyInjection.InjectionContext<global::View> context,
                        int id,
                        string text = "a,b"
                    )
                    {
                        var resolver = context.Resolver;

                        context.Instance.Initialize(
                            id,
                            /* count */ resolver.Contains<int>()
                                ? (int)resolver.Resolve<int>()
                                : (int)3,
                            text
                        );
                    }
            """.ReplaceLineEndings("\n");

        AssertCompiles(compilation);
        Assert.That(injection.SourceText.ToString(), Does.Contain(expected));
    }

    [Test]
    public void Create_ShouldKeepSingleResolveInlineAndWrapSingleConditionalArgument()
    {
        var (compilation, sources) = Generate(
            """
            using Macaron.DependencyInjection;

            public class Required
            {
                public Required(int @event) { }
            }

            public class Optional
            {
                public Optional(int count = 7) { }
            }

            public static class Usage
            {
                public static void Run(IDependencyResolver resolver)
                {
                    resolver.Of<Required>().Create();
                    resolver.Of<Optional>().Create();
                }
            }
            """
        );
        var factories = sources.Single(source => source.HintName.StartsWith("Factories.")).SourceText.ToString();
        var expected =
            """
                        return new global::Optional(
                            /* count */ resolver.Contains<int>()
                                ? (int)resolver.Resolve<int>()
                                : (int)7
                        );
            """.ReplaceLineEndings("\n");

        AssertCompiles(compilation);
        Assert.That(
            factories,
            Does.Contain("{\n            return new global::Required(/* event */ resolver.Resolve<int>());")
        );
        Assert.That(factories, Does.Contain(expected));
    }

    [TestCase("end */ injected")]
    [TestCase("first\r\nsecond")]
    [TestCase("first\u2028second")]
    public void ExternalParameterThatWouldBreakComment_ShouldStillResolveWithoutLabel(string name)
    {
        var builder = new PersistedAssemblyBuilder(new AssemblyName("External"), typeof(object).Assembly);
        var module = builder.DefineDynamicModule("External");
        var service = module.DefineType("Service", TypeAttributes.Public);
        var constructor = service.DefineConstructor(MethodAttributes.Public, CallingConventions.Standard, [typeof(int)]);
        constructor.DefineParameter(1, ParameterAttributes.None, name);
        var body = constructor.GetILGenerator();

        body.Emit(OpCodes.Ldarg_0);
        body.Emit(OpCodes.Call, typeof(object).GetConstructor(Type.EmptyTypes)!);
        body.Emit(OpCodes.Ret);
        service.CreateType();

        using var image = new MemoryStream();
        builder.Save(image);

        var (compilation, sources) = Generate(
            """
            using Macaron.DependencyInjection;

            public static class Usage
            {
                public static void Run(IDependencyResolver resolver) => resolver.Of<Service>().Create();
            }
            """,
            additionalReferences: MetadataReference.CreateFromImage(image.ToArray())
        );
        var creation = sources.Single(source => source.HintName.StartsWith("InjectionContextExtensions."));

        AssertCompiles(compilation);
        Assert.That(creation.SourceText.ToString(), Does.Contain("new global::Service(resolver.Resolve<int>())"));
    }

    [TestCase("\n")]
    [TestCase("\r\n")]
    public void RegistrationCreationAndInjection_ShouldUseLfRegardlessOfInputLineEndings(string lineEnding)
    {
        const string source =
            """
            using Macaron.DependencyInjection;

            public class Service { }

            public class Target
            {
                [Inject]
                public void Initialize([Tag(1)] Service service) { }
            }

            public static class Usage
            {
                public static void Run(IDependencyRegistrar registrar, IDependencyResolver resolver)
                {
                    registrar.RegisterTransient<Service>();
                    resolver.Of<Service>().Create();
                    resolver.On(new Target()).Inject();
                }
            }
            """;

        var (compilation, sources) = Generate(source.ReplaceLineEndings(lineEnding));

        AssertCompiles(compilation);
        Assert.That(sources, Has.Length.EqualTo(4));

        foreach (var generated in sources)
        {
            var text = generated.SourceText.ToString();

            Assert.That(text, Does.Not.Contain("\r").And.EndWith("\n"), generated.HintName);
        }
    }

    [Test]
    public void TagAndAssistedDefault_ShouldPreserveEmbeddedLineEndings()
    {
        var (compilation, _) = Generate(
            """
            using Macaron.DependencyInjection;

            public class Service
            {
                public string Value { get; }

                [Inject]
                public Service([Tag("a\r\nb")] string prefix, [Assisted] string suffix = "c\rd\ne\r\nf")
                {
                    Value = prefix + suffix;
                }
            }

            public static class Probe
            {
                public static string Run()
                {
                    using var container = DependencyContainerFactory.Create(registrar =>
                    {
                        registrar.RegisterInstance(instance: "matched-", tag: "a\r\nb");
                    });

                    return container.Of<Service>().Create().Value;
                }
            }
            """
        );

        Assert.That(Execute<string>(compilation), Is.EqualTo("matched-c\rd\ne\r\nf"));
    }
}
