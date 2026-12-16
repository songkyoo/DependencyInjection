using Microsoft.CodeAnalysis;

using static Macaron.DependencyInjection.Analysis.InjectionDiagnostics;

namespace Macaron.DependencyInjection.Analysis;

internal static class TagAttributeValidation
{
    internal static Diagnostic? ValidateParameter(
        AttributeData? tag,
        IParameterSymbol parameter,
        Compilation compilation,
        Location location
    )
    {
        if (tag?.ConstructorArguments.Length != 1)
        {
            return null;
        }

        var value = tag.ConstructorArguments[0];

        if (value.Kind == TypedConstantKind.Array)
        {
            return CreateArrayTagNotSupported(parameter, location);
        }

        return value.IsNull ? null : ValidateValueAccessibility(value, parameter, compilation, location);
    }

    private static Diagnostic? ValidateValueAccessibility(
        TypedConstant value,
        IParameterSymbol parameter,
        Compilation compilation,
        Location location
    )
    {
        // 원래 상수의 선언 위치가 아니라 생성 코드가 참조할 최종 값의 타입을 검사한다.
        var valueType = value.Kind switch
        {
            TypedConstantKind.Enum => value.Type,
            TypedConstantKind.Type => value.Value as ITypeSymbol,
            _ => null,
        };

        if (valueType is null || compilation.IsSymbolAccessibleWithin(valueType, within: compilation.Assembly))
        {
            return null;
        }

        return CreateTagValueTypeNotAccessible(valueType, parameter, location);
    }
}
