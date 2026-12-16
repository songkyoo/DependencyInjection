using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Macaron.DependencyInjection.Analysis;

using static Macaron.DependencyInjection.Analysis.InjectionDiagnostics;

namespace Macaron.DependencyInjection.Analyzers;

internal static class RegistrationValidation
{
    internal static ImmutableArray<Diagnostic> ValidateUse(
        GenerationApiSelection api,
        SimpleNameSyntax name,
        SemanticModel model,
        InjectionAnalysisModels models,
        CancellationToken cancellationToken
    )
    {
        var compilation = model.Compilation;

        if (GenerationApiSelection.GetBoundMethod(name, model, cancellationToken) is not { } method)
        {
            return ImmutableArray<Diagnostic>.Empty;
        }

        var requestKind = api.GetRequestKind(method, compilation);

        if (requestKind == GenerationRequestKind.None)
        {
            return ImmutableArray<Diagnostic>.Empty;
        }

        var owner = (method.ReducedFrom ?? method).OriginalDefinition.ContainingType;

        // 등록 확장 내부의 전달 호출은 소비자의 등록 요청과 중복해서 검사하지 않는다.
        if (SymbolEqualityComparer.Default.Equals(
            model.GetEnclosingSymbol(name.SpanStart, cancellationToken)?.ContainingType,
            owner
        ))
        {
            return ImmutableArray<Diagnostic>.Empty;
        }

        var targetIndex = method.Arity - 1;

        model = models.ForTypes(model, types: [method.TypeArguments[targetIndex]]);
        compilation = model.Compilation;

        if (GenerationApiSelection.GetBoundMethod(name, model, cancellationToken) is not { } reboundMethod
            || api.GetRequestKind(reboundMethod, compilation) != requestKind
        )
        {
            return ImmutableArray<Diagnostic>.Empty;
        }

        var type = reboundMethod.TypeArguments[targetIndex];
        var location = name is GenericNameSyntax generic
            ? generic.TypeArgumentList.Arguments[targetIndex].GetLocation()
            : name.GetLocation();

        if (type is not INamedTypeSymbol named)
        {
            return ImmutableArray<Diagnostic>.Empty;
        }

        var diagnostics = ImmutableArray.CreateBuilder<Diagnostic>();
        var declaration = InjectionDeclarationAnalysis.Analyze(named, compilation, location, cancellationToken);

        // 소스 선언은 선언 위치에 한 번 보고하고 외부 선언은 각 사용 위치에서 검사한다.
        if (!named.Locations.Any(location => location.IsInSource))
        {
            diagnostics.AddRange(declaration.Diagnostics);
        }

        if (requestKind != GenerationRequestKind.Registration
            || declaration.HasErrors
            || InjectionTargetValidation.Validate(named, compilation, location) is not null
        )
        {
            return diagnostics.ToImmutable();
        }

        var targetDiagnostic = api.ValidateTarget(
            requestKind,
            named,
            hasInjectionMethod: declaration.Member is { MethodKind: not MethodKind.Constructor },
            compilation,
            location
        );

        if (targetDiagnostic is not null)
        {
            diagnostics.Add(targetDiagnostic);
            return diagnostics.ToImmutable();
        }

        if (declaration.Member is not { } member)
        {
            return diagnostics.ToImmutable();
        }

        if (member.MethodKind != MethodKind.Constructor)
        {
            diagnostics.Add(CreateMethodInjectedTypeCannotBeRegistered(named, location));
        }
        else if (member.Parameters.Any(parameter => InjectionParameterValidation.FindAttribute(
            parameter,
            compilation,
            metadataName: "AssistedAttribute"
        ) is not null))
        {
            diagnostics.Add(CreateAssistedTypeCannotBeRegistered(named, location));
        }

        return diagnostics.ToImmutable();
    }
}
