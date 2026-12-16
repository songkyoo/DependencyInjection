using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Macaron.DependencyInjection.Analysis;

internal static class UnityInjectionDiagnostics
{
    private static readonly DiagnosticDescriptor AutomaticCreation = new(
        id: "MADI0019",
        title: "Unity objects cannot be constructed automatically",
        messageFormat: "Cannot construct '{0}' automatically. Use {1} or register an instance or explicit factory.",
        category: "Macaron.DependencyInjection",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );
    private static readonly DiagnosticDescriptor MissingInjectionMethod = new(
        id: "MADI0020",
        title: "Unity injection requires a method marked with Inject",
        messageFormat: "Declare a method marked with Inject directly on '{0}'.",
        category: "Macaron.DependencyInjection",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    internal static ImmutableArray<DiagnosticDescriptor> AnalyzerSupportedDiagnostics { get; } =
        InjectionDiagnostics.AnalyzerSupportedDiagnostics.Add(AutomaticCreation);

    internal static Diagnostic CreateAutomaticCreation(INamedTypeSymbol type, Location location, bool isComponent)
    {
        return Diagnostic.Create(AutomaticCreation, location, type, isComponent ? "On or From" : "On");
    }

    internal static Diagnostic CreateMissingInjectionMethod(INamedTypeSymbol type, Location location)
    {
        return Diagnostic.Create(MissingInjectionMethod, location, type);
    }
}
