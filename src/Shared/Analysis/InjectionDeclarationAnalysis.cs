using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

using static Macaron.DependencyInjection.Analysis.InjectionDiagnostics;
using static Macaron.DependencyInjection.Analysis.InjectionParameterValidation;

namespace Macaron.DependencyInjection.Analysis;

internal static class InjectionDeclarationAnalysis
{
    internal static IEnumerable<IMethodSymbol> GetAccessibleMembers(INamedTypeSymbol type, Compilation compilation)
    {
        return type.GetMembers().OfType<IMethodSymbol>().Where(member =>
        {
            return compilation.IsSymbolAccessibleWithin(member, compilation.Assembly);
        });
    }

    internal static bool HasMethodInjection(ITypeSymbol type, Compilation compilation)
    {
        return type is INamedTypeSymbol named && GetAccessibleMembers(named, compilation).Any(member =>
        {
            return member.MethodKind != MethodKind.Constructor && FindInjectAttribute(member, compilation) is not null;
        });
    }

    internal static InjectionDeclaration Analyze(
        INamedTypeSymbol type,
        Compilation compilation,
        Location useLocation,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        // 접근성은 경로를 바꾸지 않는다. T 자체의 모든 Inject 선언으로 경로를 먼저 정한다.
        var members = type
            .GetMembers()
            .OfType<IMethodSymbol>()
            .Where(member =>
            {
                if (FindInjectAttribute(member, compilation) is not null
                    || compilation.IsSymbolAccessibleWithin(member, within: compilation.Assembly)
                )
                {
                    return true;
                }

                return member.Parameters.Any(parameter =>
                {
                    return FindAttribute(parameter, compilation, metadataName: "TagAttribute") is not null
                        || FindAttribute(parameter, compilation, metadataName: "AssistedAttribute") is not null;
                });
            })
            .ToArray();

        if (members.Any(member =>
        {
            return CompilationValidation.HasMemberDeclarationErrors(member, compilation, cancellationToken);
        }))
        {
            return new InjectionDeclaration(
                Member: null,
                Diagnostics: ImmutableArray<Diagnostic>.Empty,
                HasCompilerErrors: true
            );
        }

        var marked = members.Where(member => FindInjectAttribute(member, compilation) is not null).ToArray();

        if (marked.Length > 1)
        {
            var locations = marked
                .Select(member =>
                {
                    var attribute = FindInjectAttribute(member, compilation)!;

                    return attribute.ApplicationSyntaxReference?.GetSyntax(cancellationToken).GetLocation();
                })
                .Where(location => location is not null)
                .Select(location => location!)
                .ToArray();
            var location = locations.LastOrDefault() ?? useLocation;
            var diagnostic = CreateMultipleInjectMembers(type, location, attributeLocations: locations);

            return new InjectionDeclaration(
                Member: null,
                Diagnostics: ImmutableArray.Create(diagnostic),
                HasCompilerErrors: false
            );
        }

        var selected = marked.SingleOrDefault();

        if (selected is { MethodKind: not MethodKind.Constructor }
            && type.TypeKind == TypeKind.Struct
        )
        {
            var location = FindInjectAttribute(selected, compilation)!
                .ApplicationSyntaxReference?
                .GetSyntax(cancellationToken)
                .GetLocation() ?? useLocation;

            return new InjectionDeclaration(
                Member: selected,
                Diagnostics: ImmutableArray.Create(CreateUnsupportedInjectionMethod(selected, location)),
                HasCompilerErrors: false
            );
        }

        if (selected is not null && !compilation.IsSymbolAccessibleWithin(selected, within: compilation.Assembly))
        {
            var attribute = FindInjectAttribute(selected, compilation)!;
            var location = attribute
                .ApplicationSyntaxReference?
                .GetSyntax(cancellationToken)
                .GetLocation() ?? useLocation;
            var diagnostic = CreateInjectionMemberNotAccessible(selected, location);

            return new InjectionDeclaration(
                Member: selected,
                Diagnostics: ImmutableArray.Create(diagnostic),
                HasCompilerErrors: false
            );
        }

        var diagnostics = ImmutableArray.CreateBuilder<Diagnostic>();

        foreach (var member in members)
        {
            var isMarked = FindInjectAttribute(member, compilation) is not null;
            var location = member.Locations.FirstOrDefault(candidate => candidate.IsInSource) ?? useLocation;
            var diagnostic = isMarked && member.MethodKind != MethodKind.Constructor
                ? ValidateMethodShape(member, compilation, location)
                : null;

            diagnostic ??= ValidateMemberParameters(member, compilation, useLocation);

            if (diagnostic is not null)
            {
                diagnostics.Add(diagnostic);
            }
        }

        return new InjectionDeclaration(
            Member: selected,
            Diagnostics: diagnostics.ToImmutable(),
            HasCompilerErrors: false
        );
    }

    internal static Diagnostic? ValidateMethodUse(
        IMethodSymbol method,
        Compilation compilation,
        Location useLocation
    )
    {
        var shapeDiagnostic = ValidateMethodShape(method, compilation, useLocation);

        if (shapeDiagnostic is not null)
        {
            return shapeDiagnostic;
        }

        foreach (var parameter in method.Parameters)
        {
            if (!compilation.IsSymbolAccessibleWithin(parameter.Type, compilation.Assembly))
            {
                return CreateDependencyNotAccessible(parameter, method, location: useLocation);
            }
        }

        return null;
    }

    internal static Diagnostic? ValidateMethodShape(IMethodSymbol method, Compilation compilation, Location location)
    {
        // 외부 DLL의 async void도 구분하도록 컴파일러가 남긴 상태 머신 특성을 함께 검사한다.
        var asyncAttribute = compilation.GetTypeByMetadataName(
            "System.Runtime.CompilerServices.AsyncStateMachineAttribute"
        );
        var isAsync = method.IsAsync || method.GetAttributes().Any(attribute =>
        {
            return asyncAttribute is not null
                && SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, asyncAttribute);
        });

        if (method is { MethodKind: MethodKind.Ordinary, IsStatic: false, IsGenericMethod: false }
            && !isAsync
            && method.ReturnsVoid
        )
        {
            return null;
        }

        return CreateUnsupportedInjectionMethod(method, location);
    }
}
