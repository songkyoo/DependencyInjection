namespace Macaron.DependencyInjection.Generator;

internal sealed record InjectionArguments(
    string ArgumentList,
    string DependencyStatements,
    string AssistedParameters,
    string TagFields
);
