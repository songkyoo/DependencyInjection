namespace Macaron.DependencyInjection.Generator;

internal sealed record InjectionDefinition(
    string TypeHintName,
    string ContextTypeName,
    string MethodName,
    string Parameters,
    string Arguments,
    string DependencyStatements,
    string TagFields,
    string ContextName,
    string ResolverName,
    string ResultName
);
