using static Macaron.DependencyInjection.Testing.CompilationTestHelper;

namespace Macaron.DependencyInjection.Generator.Tests;

public class GeneratedSourceTests
{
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
