using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

using static Macaron.DependencyInjection.Analysis.InjectionDiagnostics;
using static Macaron.DependencyInjection.Analysis.InjectionParameterValidation;
using static Macaron.DependencyInjection.Generator.KeywordNameHelpers;
using static Macaron.DependencyInjection.Generator.HintNameHelpers;
using static Macaron.DependencyInjection.Generator.Result;
using static Microsoft.CodeAnalysis.SymbolDisplayFormat;

namespace Macaron.DependencyInjection.Generator;

internal sealed class InjectionArgumentsBuilder
{
    private readonly IMethodSymbol _member;
    private readonly Compilation _compilation;
    private readonly HashSet<string> _reservedNames;

    internal InjectionArgumentsBuilder(IMethodSymbol member, Compilation compilation)
    {
        _member = member;
        _compilation = compilation;
        _reservedNames = new HashSet<string>(member
            .Parameters
            .Where(parameter => FindAttribute(parameter, compilation, metadataName: "AssistedAttribute") is not null)
            .Select(parameter => parameter.Name)
        );
    }

    internal Result<InjectionArguments, Diagnostic> Build(
        Location useLocation,
        string resolverName,
        bool prepareDependencies = false
    )
    {
        var arguments = new List<string>();
        var dependencyStatements = new List<string>();
        var assistedParameters = new List<string>();
        var tagFields = new List<string>();
        var boxedTags = new Dictionary<string, string>(StringComparer.Ordinal);
        var containingType = _member.ContainingType;
        var tagFieldPrefix = GetTagFieldPrefix(
            containingType.Name,
            containingType.Arity,
            containingType.ToDisplayString(FullyQualifiedFormat)
        );
        var usesInParameters = _member.Parameters.Any(parameter => parameter.RefKind == RefKind.In);

        foreach (var parameter in _member.Parameters)
        {
            var parameterType = parameter.Type;
            var tag = FindAttribute(parameter, _compilation, metadataName: "TagAttribute");
            var assisted = FindAttribute(parameter, _compilation, metadataName: "AssistedAttribute");
            var attributeName = assisted is not null
                ? "Assisted"
                : tag is not null ? "Tag" : "dependency injection";
            var parameterDiagnostic = ValidateShape(
                parameter,
                attributeName,
                location: useLocation,
                additionalLocations: parameter.Locations
            );

            if (parameterDiagnostic is not null)
            {
                return Error(parameterDiagnostic);
            }

            if (!_compilation.IsSymbolAccessibleWithin(parameterType, _compilation.Assembly))
            {
                return Error(CreateDependencyNotAccessible(parameter, _member, location: useLocation));
            }

            if (assisted is not null)
            {
                assistedParameters.Add(AssistedParameterRenderer.Render(parameter, _compilation));

                var name = EscapeName(parameter.Name);

                arguments.Add(parameter.RefKind == RefKind.In ? $"in {name}" : name);

                continue;
            }

            var resolveArguments = RenderTagArguments(tag, parameter.Ordinal);
            var resolveExpression = DependencyArgumentRenderer.Render(
                parameter,
                resolverName,
                tagArguments: resolveArguments,
                compilation: _compilation
            );
            string argument;

            if (prepareDependencies || usesInParameters)
            {
                var localTypeName = parameterType.ToDisplayString(AssistedParameterRenderer.SignatureTypeFormat);
                var variableName = ReserveName($"dependency{arguments.Count}");

                dependencyStatements.Add($"{localTypeName} {variableName} = {resolveExpression};");
                argument = parameter.RefKind == RefKind.In ? $"in {variableName}" : variableName;
            }
            else
            {
                argument = resolveExpression;
            }

            // named argument는 오버로드 선택을 바꿀 수 있어 위치 인자 앞에 이름만 표시한다.
            arguments.Add(WithParameterComment(parameter.Name, argument));
        }

        return Ok(new InjectionArguments(
            ArgumentList: RenderArgumentList(arguments),
            DependencyStatements: string.Join("\n", dependencyStatements),
            AssistedParameters: string.Join(",\n", assistedParameters),
            TagFields: string.Join("\n", tagFields)
        ));

        #region Local Functions
        string RenderTagArguments(AttributeData? attribute, int parameterIndex)
        {
            if (attribute is not { ConstructorArguments.Length: 1 })
            {
                return "";
            }

            var value = attribute.ConstructorArguments[0];
            var expression = TagValueRenderer.Render(value, _compilation);

            if (!value.IsNull && value.Type?.IsValueType == true)
            {
                if (!boxedTags.TryGetValue(expression, out var fieldName))
                {
                    fieldName = ReserveName($"{tagFieldPrefix}{parameterIndex}");
                    boxedTags.Add(expression, fieldName);

                    // object 필드에서 한 번 boxing하고 Contains와 Resolve의 반복 호출에 재사용한다.
                    tagFields.Add($"private static readonly object {fieldName} = {expression};");
                }

                expression = fieldName;
            }

            return $"tag: {expression}";
        }
        #endregion
    }

    private static string WithParameterComment(string name, string argument)
    {
        // 외부 DLL의 매개변수 이름에는 주석을 끝내거나 줄을 바꾸는 문자가 들어갈 수 있다.
        if (string.IsNullOrWhiteSpace(name) || name.Contains("*/") || name.Any(SyntaxFacts.IsNewLine))
        {
            return argument;
        }

        return $"/* {name} */ {argument}";
    }

    private static string RenderArgumentList(List<string> arguments)
    {
        if (arguments.Count == 0)
        {
            return "()";
        }

        if (arguments.Count == 1 && !arguments[0].Contains('\n'))
        {
            return $"({arguments[0]})";
        }

        var lines = string.Join(",\n", arguments);

        return "(\n    " + lines.Replace("\n", "\n    ") + "\n)";
    }

    internal string ReserveName(string name)
    {
        var candidate = name;
        var suffix = 1;

        while (!_reservedNames.Add(candidate))
        {
            candidate = name + suffix++;
        }

        return candidate;
    }
}
