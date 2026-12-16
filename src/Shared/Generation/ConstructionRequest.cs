using Microsoft.CodeAnalysis;
using Macaron.DependencyInjection.Analysis;

namespace Macaron.DependencyInjection.Generator;

internal sealed record ConstructionRequest(
    Location Location,
    SyntaxReference NameReference,
    GenerationRequestKind Kind
);
