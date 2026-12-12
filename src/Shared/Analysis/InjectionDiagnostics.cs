using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

using static Microsoft.CodeAnalysis.SymbolDisplayFormat;

namespace Macaron.DependencyInjection.Analysis;

internal static class InjectionDiagnostics
{
    private const string Category = "Macaron.DependencyInjection";

    private static readonly DiagnosticDescriptor ImplementationMustBeClosed = new(
        id: "MADI0001",
        title: "Injection target must be fully closed",
        messageFormat: "Injection target type '{0}' must be fully closed.",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );
    private static readonly DiagnosticDescriptor DynamicTypeNotSupported = new(
        id: "MADI0002",
        title: "Dynamic is not supported for injection",
        messageFormat: "Type '{0}' contains dynamic, which is not supported for {2} on '{1}'.",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );
    private static readonly DiagnosticDescriptor InvalidImplementationType = new(
        id: "MADI0003",
        title: "Injection target type is not supported",
        messageFormat: "Injection target type '{0}' must be a concrete class or a non-ref-like struct.",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );
    private static readonly DiagnosticDescriptor ImplementationNotAccessible = new(
        id: "MADI0004",
        title: "Injection target is inaccessible to generated code",
        messageFormat: "Type '{0}' is inaccessible to generated code.",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );
    private static readonly DiagnosticDescriptor MultipleInjectMembers = new(
        id: "MADI0005",
        title: "Multiple members have Inject",
        messageFormat: "Type '{0}' must not have more than one constructor or method marked with Inject.",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );
    private static readonly DiagnosticDescriptor NoAccessibleConstructor = new(
        id: "MADI0006",
        title: "No constructor is available for injection",
        messageFormat: "Type '{0}' has no constructor accessible to generated code.",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );
    private static readonly DiagnosticDescriptor AmbiguousConstructors = new(
        id: "MADI0007",
        title: "Constructor selection is ambiguous",
        messageFormat: "Type '{0}' has multiple constructors accessible to generated code; mark one accessible constructor with Inject.",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );
    private static readonly DiagnosticDescriptor UnsupportedParameter = new(
        id: "MADI0008",
        title: "Injection parameter is not supported",
        messageFormat: "Parameter '{0}' on '{1}' has an unsupported type or passing mode for {3}: '{2}'.",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );
    private static readonly DiagnosticDescriptor DependencyNotAccessible = new(
        id: "MADI0009",
        title: "Dependency type is inaccessible to generated code",
        messageFormat: "Dependency type '{0}' of {3} parameter '{1}' on type '{2}' is inaccessible to generated code.",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );
    private static readonly DiagnosticDescriptor ArrayTagNotSupported = new(
        id: "MADI0010",
        title: "Tag attribute value must not be an array",
        messageFormat: "Tag attribute value for parameter '{0}' on '{1}' must not be an array.",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );
    private static readonly DiagnosticDescriptor RequiresInject = new(
        id: "MADI0011",
        title: "Injection parameter requires Inject",
        messageFormat: "{3} '{1}' must be marked with Inject because parameter '{0}' has {2}.",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );
    private static readonly DiagnosticDescriptor TagValueTypeNotAccessible = new(
        id: "MADI0012",
        title: "Tag value type is inaccessible to generated code",
        messageFormat: "Type '{0}' used by Tag on parameter '{1}' of '{2}' is inaccessible to generated code.",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );
    private static readonly DiagnosticDescriptor ConflictingParameterAttributes = new(
        id: "MADI0013",
        title: "Injection parameter attributes are mutually exclusive",
        messageFormat: "Parameter '{0}' on '{1}' must not have both Tag and Assisted.",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );
    private static readonly DiagnosticDescriptor AssistedTypeCannotBeRegistered = new(
        id: "MADI0014",
        title: "Assisted constructor cannot be registered",
        messageFormat: "Type '{0}' has an accessible constructor marked with Inject that requires Assisted arguments and cannot be registered.",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );
    private static readonly DiagnosticDescriptor UnsupportedInjectionMethod = new(
        id: "MADI0015",
        title: "Injection method is not supported",
        messageFormat: "Method '{0}' marked with Inject must be an ordinary, synchronous, non-generic instance method returning void, declared on a reference type.",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );
    private static readonly DiagnosticDescriptor MethodInjectedTypeCannotBeRegistered = new(
        id: "MADI0016",
        title: "Method injection target cannot be registered",
        messageFormat: "Type '{0}' has an accessible method marked with Inject and cannot be registered.",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );
    private static readonly DiagnosticDescriptor InjectionEntryPointMismatch = new(
        id: "MADI0017",
        title: "Injection entry point does not match the selected member",
        messageFormat: "Type '{0}' uses {1}. Call '{2}' for that type.",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );
    private static readonly DiagnosticDescriptor InjectionMemberNotAccessible = new(
        id: "MADI0018",
        title: "Injection member is inaccessible",
        messageFormat: "Member '{0}' marked with Inject is inaccessible to generated code.",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    internal static ImmutableArray<DiagnosticDescriptor> AnalyzerSupportedDiagnostics { get; } = ImmutableArray.Create(
        DynamicTypeNotSupported,
        MultipleInjectMembers,
        UnsupportedParameter,
        ArrayTagNotSupported,
        RequiresInject,
        TagValueTypeNotAccessible,
        ConflictingParameterAttributes,
        AssistedTypeCannotBeRegistered,
        UnsupportedInjectionMethod,
        MethodInjectedTypeCannotBeRegistered,
        InjectionMemberNotAccessible
    );

    internal static bool IsInjectionMemberDiagnostic(Diagnostic diagnostic)
    {
        var descriptor = diagnostic.Descriptor;

        return descriptor.Equals(MultipleInjectMembers)
            || descriptor.Equals(UnsupportedInjectionMethod)
            || descriptor.Equals(InjectionMemberNotAccessible);
    }

    internal static Diagnostic CreateImplementationMustBeClosed(ITypeSymbol implementation, Location location)
    {
        return CreateForType(ImplementationMustBeClosed, implementation, location);
    }

    internal static Diagnostic CreateDynamicTypeNotSupported(ITypeSymbol implementation, Location location)
    {
        var typeName = implementation.ToDisplayString(FullyQualifiedFormat);

        return CreateWithAdditionalLocations(
            DynamicTypeNotSupported,
            location,
            additionalLocations: implementation.Locations,
            messageArgs: [typeName, typeName, "automatic construction"]
        );
    }

    internal static Diagnostic CreateDynamicTypeNotSupported(
        IParameterSymbol parameter,
        string attributeName,
        Location location,
        IEnumerable<Location>? additionalLocations
    )
    {
        return CreateWithAdditionalLocations(
            DynamicTypeNotSupported,
            location,
            additionalLocations,
            messageArgs:
            [
                parameter.Type.ToDisplayString(FullyQualifiedFormat),
                parameter.ContainingSymbol.ToDisplayString(),
                $"{attributeName} parameter '{parameter.Name}'",
            ]
        );
    }

    internal static Diagnostic CreateInvalidImplementationType(ITypeSymbol implementation, Location location)
    {
        return CreateForType(InvalidImplementationType, implementation, location);
    }

    internal static Diagnostic CreateImplementationNotAccessible(ITypeSymbol implementation, Location location)
    {
        return CreateForType(ImplementationNotAccessible, implementation, location);
    }

    internal static Diagnostic CreateMultipleInjectMembers(
        INamedTypeSymbol type,
        Location location,
        IEnumerable<Location> attributeLocations
    )
    {
        return CreateWithAdditionalLocations(
            MultipleInjectMembers,
            location,
            additionalLocations: attributeLocations.Where(candidate => !candidate.Equals(location)),
            messageArgs: [type.ToDisplayString(FullyQualifiedFormat)]
        );
    }

    internal static Diagnostic CreateNoAccessibleConstructor(INamedTypeSymbol implementation, Location location)
    {
        return CreateForType(NoAccessibleConstructor, implementation, location);
    }

    internal static Diagnostic CreateAmbiguousConstructors(
        INamedTypeSymbol implementation,
        IEnumerable<IMethodSymbol> constructors,
        Location location
    )
    {
        return CreateWithAdditionalLocations(
            AmbiguousConstructors,
            location,
            additionalLocations: constructors.SelectMany(constructor => constructor.Locations),
            messageArgs: [implementation.ToDisplayString(FullyQualifiedFormat)]
        );
    }

    internal static Diagnostic CreateUnsupportedParameter(
        IParameterSymbol parameter,
        string attributeName,
        Location location,
        IEnumerable<Location>? additionalLocations
    )
    {
        return CreateWithAdditionalLocations(
            UnsupportedParameter,
            location,
            additionalLocations,
            messageArgs:
            [
                parameter.Name,
                parameter.ContainingSymbol.ToDisplayString(),
                parameter.ToDisplayString(),
                attributeName,
            ]
        );
    }

    internal static Diagnostic CreateDependencyNotAccessible(
        IParameterSymbol parameter,
        IMethodSymbol member,
        Location location
    )
    {
        return CreateWithAdditionalLocations(
            DependencyNotAccessible,
            location,
            additionalLocations: parameter.Locations,
            messageArgs:
            [
                parameter.Type.ToDisplayString(FullyQualifiedFormat),
                parameter.Name,
                member.ContainingType.ToDisplayString(FullyQualifiedFormat),
                member.MethodKind == MethodKind.Constructor ? "constructor" : "method",
            ]
        );
    }

    internal static Diagnostic CreateArrayTagNotSupported(IParameterSymbol parameter, Location location)
    {
        return Diagnostic.Create(
            ArrayTagNotSupported,
            location,
            messageArgs: [parameter.Name, parameter.ContainingSymbol.ToDisplayString()]
        );
    }

    internal static Diagnostic CreateRequiresInject(
        IParameterSymbol parameter,
        IMethodSymbol member,
        string attributeName,
        Location location
    )
    {
        return Diagnostic.Create(
            RequiresInject,
            location,
            messageArgs:
            [
                parameter.Name,
                member.ToDisplayString(),
                attributeName,
                member.MethodKind == MethodKind.Constructor ? "Constructor" : "Method",
            ]
        );
    }

    internal static Diagnostic CreateTagValueTypeNotAccessible(
        ITypeSymbol valueType,
        IParameterSymbol parameter,
        Location location
    )
    {
        return Diagnostic.Create(
            TagValueTypeNotAccessible,
            location,
            messageArgs:
            [
                valueType.ToDisplayString(FullyQualifiedFormat),
                parameter.Name,
                parameter.ContainingSymbol.ToDisplayString(),
            ]
        );
    }

    internal static Diagnostic CreateConflictingParameterAttributes(IParameterSymbol parameter, Location location)
    {
        return Diagnostic.Create(
            ConflictingParameterAttributes,
            location,
            messageArgs: [parameter.Name, parameter.ContainingSymbol.ToDisplayString()]
        );
    }

    internal static Diagnostic CreateAssistedTypeCannotBeRegistered(INamedTypeSymbol type, Location location)
    {
        return CreateForType(AssistedTypeCannotBeRegistered, type, location);
    }

    internal static Diagnostic CreateUnsupportedInjectionMethod(IMethodSymbol method, Location location)
    {
        return Diagnostic.Create(UnsupportedInjectionMethod, location, messageArgs: [method.ToDisplayString()]);
    }

    internal static Diagnostic CreateMethodInjectedTypeCannotBeRegistered(INamedTypeSymbol type, Location location)
    {
        return CreateForType(MethodInjectedTypeCannotBeRegistered, type, location);
    }

    internal static Diagnostic CreateInjectionEntryPointMismatch(
        ITypeSymbol implementation,
        GenerationRequestKind expectedKind,
        Location location
    )
    {
        var usesMethodInjection = expectedKind == GenerationRequestKind.Injection;

        return Diagnostic.Create(
            InjectionEntryPointMismatch,
            location,
            messageArgs:
            [
                implementation.ToDisplayString(FullyQualifiedFormat),
                usesMethodInjection ? "method injection" : "constructor injection",
                usesMethodInjection ? "On" : "Of",
            ]
        );
    }

    internal static Diagnostic CreateInjectionMemberNotAccessible(IMethodSymbol member, Location location)
    {
        return Diagnostic.Create(InjectionMemberNotAccessible, location, messageArgs: [member.ToDisplayString()]);
    }

    private static Diagnostic CreateForType(DiagnosticDescriptor descriptor, ITypeSymbol type, Location location)
    {
        return CreateWithAdditionalLocations(
            descriptor,
            location,
            additionalLocations: type.Locations,
            messageArgs: [type.ToDisplayString(FullyQualifiedFormat)]
        );
    }

    private static Diagnostic CreateWithAdditionalLocations(
        DiagnosticDescriptor descriptor,
        Location location,
        IEnumerable<Location>? additionalLocations,
        object[] messageArgs
    )
    {
        return Diagnostic.Create(
            descriptor,
            location,
            additionalLocations: additionalLocations?.Where(candidate => candidate.IsInSource),
            properties: null,
            messageArgs
        );
    }
}
