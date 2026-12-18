using Microsoft.CodeAnalysis;
using Macaron.DependencyInjection.Analysis;

namespace Macaron.DependencyInjection.Generator;

[Generator]
public sealed class UnityDependencyInjectionGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var pipeline = new GenerationPipeline(new UnityGenerationApiSelection());
        var creations = pipeline.RegisterCreations(context);
        var instantiations = pipeline.RegisterMethodCalls(
            context,
            creations,
            entryPoint: "From",
            prepareDependencies: true,
            render: InstantiationRenderer.Render,
            trackingName: "InstantiationSource",
            supportsChaining: true,
            sharedSource: InstantiationRenderer.RenderContextAccess()
        );

        pipeline.RegisterInjections(context, instantiations);
    }
}
