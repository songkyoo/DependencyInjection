using Microsoft.CodeAnalysis;

using static Macaron.DependencyInjection.Analysis.InjectionDiagnostics;
using static Macaron.DependencyInjection.Analysis.InjectionParameterValidation;

namespace Macaron.DependencyInjection.Analysis;

internal static class InjectionTargetValidation
{
    internal static Diagnostic? Validate(ITypeSymbol implementation, Compilation compilation, Location location)
    {
        if (!IsClosed(implementation))
        {
            return CreateImplementationMustBeClosed(implementation, location);
        }

        if (ContainsType(implementation, TypeKind.Dynamic))
        {
            return CreateDynamicTypeNotSupported(implementation, location);
        }

        if (implementation is not INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct } named
            || named.IsAbstract
            || named.IsStatic
            || named.IsRefLikeType
        )
        {
            return CreateInvalidImplementationType(implementation, location);
        }

        if (!compilation.IsSymbolAccessibleWithin(implementation, within: compilation.Assembly))
        {
            return CreateImplementationNotAccessible(implementation, location);
        }

        return null;
    }

    private static bool IsClosed(ITypeSymbol type)
    {
        if (type.TypeKind == TypeKind.TypeParameter)
        {
            return false;
        }

        if (type is IArrayTypeSymbol array)
        {
            return IsClosed(array.ElementType);
        }

        if (type is not INamedTypeSymbol named)
        {
            return true;
        }

        if (named.IsUnboundGenericType)
        {
            return false;
        }

        if (named.ContainingType is not null && !IsClosed(named.ContainingType))
        {
            return false;
        }

        return named.TypeArguments.All(IsClosed);
    }
}
