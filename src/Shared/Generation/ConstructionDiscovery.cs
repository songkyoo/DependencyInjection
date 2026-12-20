using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Macaron.DependencyInjection.Analysis;

using static Macaron.DependencyInjection.Analysis.InjectionDiagnostics;
using static Macaron.DependencyInjection.Generator.HintNameHelpers;
using static Macaron.DependencyInjection.Generator.KeywordNameHelpers;
using static Macaron.DependencyInjection.Analysis.InjectionParameterValidation;
using static Macaron.DependencyInjection.Analysis.CompilationValidation;
using static Macaron.DependencyInjection.Generator.Result;
using static Microsoft.CodeAnalysis.SymbolDisplayFormat;

namespace Macaron.DependencyInjection.Generator;

internal sealed class ConstructionDiscovery(GenerationApiSelection api)
{
    internal ImmutableArray<ConstructionRequest> Discover(
        ImmutableArray<SyntaxReference> references,
        CSharpCompilation compilation,
        CancellationToken cancellationToken
    )
    {
        var requests = ImmutableArray.CreateBuilder<ConstructionRequest>();

        foreach (var reference in references)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var name = (SimpleNameSyntax)reference.GetSyntax(cancellationToken);
            var semanticModel = compilation.GetSemanticModel(name.SyntaxTree);

            if (Discover(semanticModel, name, cancellationToken) is { } request)
            {
                requests.Add(request);
            }
        }

        return requests.ToImmutable();
    }

    private ConstructionRequest? Discover(
        SemanticModel semanticModel,
        SimpleNameSyntax name,
        CancellationToken cancellationToken
    )
    {
        if (GenerationApiSelection.GetBoundMethod(name, semanticModel, cancellationToken) is not { } method)
        {
            return null;
        }

        var compilation = semanticModel.Compilation;
        var requestKind = api.GetRequestKind(method, compilation);
        var definition = (method.ReducedFrom ?? method).OriginalDefinition;
        var comparer = SymbolEqualityComparer.Default;

        if (requestKind == GenerationRequestKind.None
            || comparer.Equals(
                semanticModel.GetEnclosingSymbol(name.SpanStart, cancellationToken)?.ContainingType,
                definition.ContainingType
            )
        )
        {
            return null;
        }

        var binding = GenerationApiSelection.GetBinding(name);
        var implementationIndex = method.Arity - 1;
        var implementation = method.TypeArguments[implementationIndex];

        if (HasErrorDiagnostics(api, semanticModel, binding, cancellationToken)
            || ContainsType(implementation, TypeKind.Error)
            || (requestKind != GenerationRequestKind.Injection
                && implementation is INamedTypeSymbol named
                && HasConstructorDeclarationErrors(named, compilation, cancellationToken)
            )
        )
        {
            return null;
        }

        var location = name is GenericNameSyntax genericName
            ? genericName.TypeArgumentList.Arguments[implementationIndex].GetLocation()
            : name.GetLocation();

        return new ConstructionRequest(location, name.GetReference(), requestKind);
    }

    internal FactoryGenerationResult CreateDefinitions(
        bool prepareDependencies,
        ImmutableArray<ConstructionRequest> requests,
        CSharpCompilation sourceCompilation,
        CancellationToken cancellationToken
    )
    {
        var constructors = new List<(INamedTypeSymbol Type, CreationDefinition Definition)>();
        var definitions = ImmutableArray.CreateBuilder<FactoryDefinition>();
        var diagnostics = ImmutableArray.CreateBuilder<Diagnostic>();
        var creations = ImmutableArray.CreateBuilder<CreationDefinition>();
        var injections = ImmutableArray.CreateBuilder<InjectionDefinition>();
        var injectionTypes = new List<INamedTypeSymbol>();
        // 모든 요청을 같은 컴파일의 심볼로 비교하며 외부 타입의 비공개 Inject도 확인한다.
        var compilation = sourceCompilation.WithOptions(
            sourceCompilation.Options.WithMetadataImportOptions(MetadataImportOptions.All)
        );

        foreach (var request in requests)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var name = (SimpleNameSyntax)request.NameReference.GetSyntax(cancellationToken);
            var model = compilation.GetSemanticModel(name.SyntaxTree);

            if (GenerationApiSelection.GetBoundMethod(name, model, cancellationToken) is not { } methodSymbol)
            {
                continue;
            }

            var requestKind = request.Kind;

            if (api.GetRequestKind(methodSymbol, compilation) != requestKind)
            {
                continue;
            }

            var implementationType = methodSymbol.TypeArguments[methodSymbol.Arity - 1];

            if (ContainsType(implementationType, TypeKind.Error))
            {
                continue;
            }

            var invalidTarget = InjectionTargetValidation.Validate(implementationType, compilation, request.Location);

            if (invalidTarget is not null)
            {
                diagnostics.Add(invalidTarget);
                continue;
            }

            var implementation = (INamedTypeSymbol)implementationType;

            if (requestKind == GenerationRequestKind.Registration
                && (HasAssistedConstructor(implementation, compilation)
                    || InjectionDeclarationAnalysis.HasMethodInjection(implementation, compilation)
                )
            )
            {
                continue;
            }

            var declaration = InjectionDeclarationAnalysis.Analyze(
                implementation,
                compilation,
                useLocation: request.Location,
                cancellationToken
            );

            // 독립 선언 오류는 Analyzer가 보고하며 여기서는 잘못된 출력만 막는다.
            if (declaration.HasErrors)
            {
                continue;
            }

            var injectionMethod = declaration.Member is { MethodKind: not MethodKind.Constructor }
                ? declaration.Member
                : null;
            var targetDiagnostic = api.ValidateTarget(
                request.Kind,
                implementation,
                hasInjectionMethod: injectionMethod is not null,
                compilation,
                request.Location
            );

            if (targetDiagnostic is not null)
            {
                // 자동 등록 진단은 Analyzer가 담당한다.
                if (request.Kind != GenerationRequestKind.Registration)
                {
                    diagnostics.Add(targetDiagnostic);
                }

                continue;
            }

            var expectedKind = injectionMethod is null
                ? GenerationRequestKind.Creation
                : GenerationRequestKind.Injection;

            if (request.Kind != GenerationRequestKind.Registration && request.Kind != expectedKind)
            {
                diagnostics.Add(CreateInjectionEntryPointMismatch(
                    implementation,
                    expectedKind,
                    location: name.Identifier.GetLocation()
                ));
                continue;
            }

            if (injectionMethod is not null)
            {
                if (injectionTypes.Any(type =>
                {
                    return compilation.ClassifyConversion(source: type, destination: implementation).IsIdentity;
                }))
                {
                    continue;
                }

                var injection = CreateInjectionDefinition(
                    request,
                    implementation,
                    injectionMethod,
                    compilation,
                    prepareDependencies
                );

                if (injection.IsError)
                {
                    diagnostics.Add(injection.Error);
                }
                else if (!injections.Contains(injection.Value))
                {
                    injections.Add(injection.Value);
                    injectionTypes.Add(implementation);
                }

                continue;
            }
            // nullable 참조 표기와 튜플 요소 이름만 다른 타입은 같은 생성자 정의를 공유한다.
            var existingIndex = constructors.FindIndex(entry =>
            {
                return compilation.ClassifyConversion(source: entry.Type, destination: implementation).IsIdentity;
            });

            if (existingIndex >= 0)
            {
                AddCreation(request, constructors[existingIndex].Definition);

                continue;
            }

            var definition = CreateDefinition(request, implementation, declaration.Member, compilation);

            if (definition.IsError)
            {
                diagnostics.Add(definition.Error);

                continue;
            }

            constructors.Add((implementation, definition.Value));

            // Assisted 인자가 필요한 생성자는 인자 없는 등록용 델리게이트로 호출할 수 없다.
            if (definition.Value.Parameters.Length == 0)
            {
                definitions.Add(definition.Value.Factory);
            }

            AddCreation(request, definition.Value);
        }

        return new FactoryGenerationResult(
            Definitions: definitions.ToImmutable(),
            Creations: creations.ToImmutable(),
            Injections: injections.ToImmutable(),
            Diagnostics: diagnostics.ToImmutable()
        );

        #region Local Functions
        void AddCreation(ConstructionRequest request, CreationDefinition definition)
        {
            if (request.Kind == GenerationRequestKind.Creation && !creations.Contains(definition))
            {
                creations.Add(definition);
            }
        }
        #endregion
    }

    private static Result<InjectionDefinition, Diagnostic> CreateInjectionDefinition(
        ConstructionRequest request,
        INamedTypeSymbol implementation,
        IMethodSymbol method,
        Compilation compilation,
        bool prepareDependencies
    )
    {
        var diagnostic = InjectionDeclarationAnalysis.ValidateMethodUse(method, compilation, request.Location);

        if (diagnostic is not null)
        {
            return Error(diagnostic);
        }

        var builder = new InjectionArgumentsBuilder(method, compilation);
        var contextName = builder.ReserveName("context");
        var resolverName = builder.ReserveName("resolver");
        var arguments = builder.Build(request.Location, resolverName, prepareDependencies);

        if (arguments.IsError)
        {
            return Error(arguments.Error);
        }

        var typeName = implementation.ToDisplayString(FullyQualifiedFormat);
        var signatureFormat = AssistedParameterRenderer.SignatureTypeFormat;

        return Ok(new InjectionDefinition(
            TypeHintName: GetTypeHintName(implementation.Name, implementation.Arity, typeName),
            ContextTypeName: implementation
                .WithNullableAnnotation(NullableAnnotation.NotAnnotated)
                .ToDisplayString(signatureFormat),
            MethodName: EscapeName(method.Name),
            Parameters: arguments.Value.AssistedParameters,
            ArgumentList: arguments.Value.ArgumentList,
            DependencyStatements: arguments.Value.DependencyStatements,
            TagFields: arguments.Value.TagFields,
            ContextName: contextName,
            ResolverName: resolverName,
            ResultName: builder.ReserveName("pending")
        ));
    }

    private static Result<CreationDefinition, Diagnostic> CreateDefinition(
        ConstructionRequest request,
        INamedTypeSymbol implementation,
        IMethodSymbol? markedConstructor,
        Compilation compilation
    )
    {
        var constructorResult = markedConstructor is not null
            ? Ok<IMethodSymbol, Diagnostic>(markedConstructor)
            : SelectConstructor(request, implementation, compilation);

        if (constructorResult.IsError)
        {
            return Error(constructorResult.Error);
        }

        var constructor = constructorResult.Value;
        var typeName = implementation.ToDisplayString(FullyQualifiedFormat);

        var argumentBuilder = new InjectionArgumentsBuilder(constructor, compilation);
        var contextName = argumentBuilder.ReserveName("context");
        var resolverName = argumentBuilder.ReserveName("resolver");
        var argumentsResult = argumentBuilder.Build(useLocation: request.Location, resolverName);

        if (argumentsResult.IsError)
        {
            return Error(argumentsResult.Error);
        }

        var preparedArguments = argumentsResult.Value;
        var signatureType = preparedArguments.AssistedParameters.Length > 0
            ? implementation
            : implementation.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
        var signatureTypeName = signatureType.ToDisplayString(AssistedParameterRenderer.SignatureTypeFormat);
        var constructedTypeName = implementation
            .WithNullableAnnotation(NullableAnnotation.NotAnnotated)
            .ToDisplayString(AssistedParameterRenderer.SignatureTypeFormat);

        var creationExpression = $"new {constructedTypeName}{preparedArguments.ArgumentList}";
        var factory = new FactoryDefinition(
            TypeName: signatureTypeName,
            CreationExpression: creationExpression,
            DependencyStatements: preparedArguments.DependencyStatements,
            TagFields: preparedArguments.TagFields
        );
        var hintName = GetCreationHintName(implementation.Name, implementation.Arity, typeName);

        return Ok(new CreationDefinition(
            HintName: hintName,
            Factory: factory,
            Parameters: preparedArguments.AssistedParameters,
            ContextName: contextName,
            ResolverName: resolverName
        ));
    }

    private static Result<IMethodSymbol, Diagnostic> SelectConstructor(
        ConstructionRequest request,
        INamedTypeSymbol implementation,
        Compilation compilation
    )
    {
        var constructors = implementation
            .InstanceConstructors
            .Where(constructor => compilation.IsSymbolAccessibleWithin(constructor, within: compilation.Assembly))
            .ToArray();

        return constructors.Length switch
        {
            0 => Error(CreateNoAccessibleConstructor(implementation, request.Location)),
            > 1 => Error(CreateAmbiguousConstructors(implementation, constructors, request.Location)),
            _ => Ok(constructors[0]),
        };
    }
}
