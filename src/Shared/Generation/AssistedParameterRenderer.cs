using Microsoft.CodeAnalysis;

using static Macaron.DependencyInjection.Generator.KeywordNameHelpers;
using static Microsoft.CodeAnalysis.SymbolDisplayFormat;
using static Microsoft.CodeAnalysis.SymbolDisplayMiscellaneousOptions;

namespace Macaron.DependencyInjection.Generator;

internal static class AssistedParameterRenderer
{
    internal static readonly SymbolDisplayFormat SignatureTypeFormat = FullyQualifiedFormat.WithMiscellaneousOptions(
        FullyQualifiedFormat.MiscellaneousOptions
        | IncludeNullableReferenceTypeModifier
    );

    internal static string Render(IParameterSymbol parameter, Compilation compilation)
    {
        var type = parameter.Type.ToDisplayString(SignatureTypeFormat);
        var modifier = parameter.IsParams ? "params " : parameter.RefKind == RefKind.In ? "in " : "";
        var declaration = $"{modifier}{type} {EscapeName(parameter.Name)}";

        if (!parameter.HasExplicitDefaultValue)
        {
            return declaration;
        }

        var expression = ParameterDefaultValueRenderer.Render(parameter, compilation);

        // nullable 문맥이 없는 선언의 null 기본값도 생성 파일의 #nullable enable에서 그대로 허용한다.
        if (expression == "null"
            && parameter.Type.IsReferenceType
            && parameter.NullableAnnotation != NullableAnnotation.Annotated
        )
        {
            expression = "null!";
        }

        return $"{declaration} = {expression}";
    }
}
