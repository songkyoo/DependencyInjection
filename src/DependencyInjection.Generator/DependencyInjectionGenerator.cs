using Microsoft.CodeAnalysis;
using Macaron.DependencyInjection.Analysis;

namespace Macaron.DependencyInjection.Generator;

[Generator]
public sealed class DependencyInjectionGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var pipeline = new GenerationPipeline(new GenerationApiSelection());
        var creations = pipeline.RegisterCreations(context);

        pipeline.RegisterInjections(context, creations);
    }
}
