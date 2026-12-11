using Microsoft.CodeAnalysis;
using Macaron.DependencyInjection.Analysis;

namespace Macaron.DependencyInjection.Generator;

internal sealed record ConstructionRequest(
    ITypeSymbol Implementation,
    Location Location,
    SyntaxReference NameReference,
    GenerationRequestKind Kind
);
