using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using static Macaron.DependencyInjection.Analysis.UnityInjectionDiagnostics;

namespace Macaron.DependencyInjection.Analysis;

internal sealed class UnityGenerationApiSelection : GenerationApiSelection
{
    private const string ContextName = "Macaron.DependencyInjection.InstantiationContext`1";

    internal override bool IsCandidate(SimpleNameSyntax name)
    {
        return name.Identifier.ValueText == "From" || base.IsCandidate(name);
    }

    internal override string? GetContextMetadataName(string methodName)
    {
        return methodName == "Instantiate" ? ContextName : base.GetContextMetadataName(methodName);
    }

    internal override GenerationRequestKind GetRequestKind(IMethodSymbol method, Compilation compilation)
    {
        if (method.Name != "From")
        {
            return base.GetRequestKind(method, compilation);
        }

        var definition = (method.ReducedFrom ?? method).OriginalDefinition;
        var assembly = definition.ContainingAssembly;
        var comparer = SymbolEqualityComparer.Default;
        var parameters = definition.Parameters;

        if (assembly.Name != "Macaron.DependencyInjection.Unity"
            || !definition.IsExtensionMethod
            || definition.Arity != 1
            || parameters.Length is < 3 or > 5
            || parameters.Any(parameter => parameter.RefKind != RefKind.None)
            || !comparer.Equals(definition.ContainingType, assembly.GetTypeByMetadataName(
                "Macaron.DependencyInjection.UnityDependencyResolverExtensions"
            ))
            || !comparer.Equals(parameters[0].Type, compilation.GetTypeByMetadataName(
                "Macaron.DependencyInjection.IDependencyResolver"
            ))
            || !comparer.Equals(parameters[1].Type, definition.TypeParameters[0])
            || !comparer.Equals(parameters[2].Type, compilation.GetTypeByMetadataName("UnityEngine.Transform"))
            || definition.ReturnType is not INamedTypeSymbol result
            || !comparer.Equals(result.OriginalDefinition, assembly.GetTypeByMetadataName(ContextName))
            || !comparer.Equals(result.TypeArguments[0], definition.TypeParameters[0])
        )
        {
            return GenerationRequestKind.None;
        }

        var validOptions = parameters.Length switch
        {
            3 => true,
            4 => parameters[3].Type.SpecialType == SpecialType.System_Boolean,
            5 => comparer.Equals(parameters[3].Type, compilation.GetTypeByMetadataName("UnityEngine.Vector3"))
                && comparer.Equals(parameters[4].Type, compilation.GetTypeByMetadataName("UnityEngine.Quaternion")),
            _ => false,
        };

        return validOptions ? GenerationRequestKind.Injection : GenerationRequestKind.None;
    }

    internal override Diagnostic? ValidateTarget(
        GenerationRequestKind kind,
        INamedTypeSymbol type,
        bool hasInjectionMethod,
        Compilation compilation,
        Location location
    )
    {
        var component = compilation.GetTypeByMetadataName("UnityEngine.Component");

        if (component?.ContainingAssembly.Name is not ("UnityEngine.CoreModule" or "UnityEngine"))
        {
            return null;
        }

        var scriptableObject = component.ContainingAssembly.GetTypeByMetadataName("UnityEngine.ScriptableObject");
        var comparer = SymbolEqualityComparer.Default;

        for (var current = type; current is not null; current = current.BaseType)
        {
            var isComponent = comparer.Equals(current, component);

            if (!isComponent && !comparer.Equals(current, scriptableObject))
            {
                continue;
            }

            if (kind is GenerationRequestKind.Creation or GenerationRequestKind.Registration)
            {
                return CreateAutomaticCreation(type, location, isComponent);
            }

            return hasInjectionMethod ? null : CreateMissingInjectionMethod(type, location);
        }

        return null;
    }
}
