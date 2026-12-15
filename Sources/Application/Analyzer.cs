using System;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Mmu.Mlra.ReferenceBuddy
{
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public class Analyzer : DiagnosticAnalyzer
    {
        private const string DiagnosticId = "ROL001";
        private static readonly DiagnosticDescriptor _rule = new DiagnosticDescriptor(
            DiagnosticId,
            "Unused MediatR Request",
            "Request '{0}' is only used in unit tests and/or handlers and is otherwise unused",
            "Usage",
            DiagnosticSeverity.Warning,
            true,
            null,
            null,
            WellKnownDiagnosticTags.CompilationEnd);

        private static readonly ImmutableHashSet<string> _testAttributeNames =
            ImmutableHashSet.Create(StringComparer.OrdinalIgnoreCase, "Fact", "Theory", "Test", "TestMethod", "TestClass", "TestFixture");

        private static readonly DiagnosticDescriptor _testOnlyRule = new DiagnosticDescriptor(
            "ROL002",
            "Class or Method Only Referenced by Tests",
            "{0} '{1}' is only referenced by tests",
            "Usage",
            DiagnosticSeverity.Warning,
            true,
            null,
            null,
            WellKnownDiagnosticTags.CompilationEnd);

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(_rule, _testOnlyRule);

        [Flags]
        private enum ReferenceKind
        {
            Test = 1,
            Production = 2
        }

        public override void Initialize(AnalysisContext context)
        {
#if DEBUG
            System.Diagnostics.Debugger.Launch();
#endif


            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze);
            context.EnableConcurrentExecution();
            context.RegisterCompilationStartAction(AnalyzeCompilation);
        }

        private static void AnalyzeCompilation(CompilationStartAnalysisContext compilationContext)
        {
#if DEBUG
            try
#endif
            {
                var iRequest = compilationContext.Compilation.GetTypeByMetadataName("MediatR.IRequest");
                var iRequestOfT = compilationContext.Compilation.GetTypeByMetadataName("MediatR.IRequest`1");
                var iRequestHandler = compilationContext.Compilation.GetTypeByMetadataName("MediatR.IRequestHandler`1");
                var iRequestHandlerOfT = compilationContext.Compilation.GetTypeByMetadataName("MediatR.IRequestHandler`2");

                Debug.WriteLine($"[ReferenceBuddy] Start '{compilationContext.Compilation.AssemblyName}': " +
                                $"IRequest={iRequest != null}, IRequest<T>={iRequestOfT != null}, " +
                                $"IRequestHandler<T>={iRequestHandler != null}, IRequestHandler<T, R>={iRequestHandlerOfT != null}");

                var trackedRequests = new ConcurrentDictionary<INamedTypeSymbol, RequestUsageData>(SymbolEqualityComparer.Default);
                var testOnlyUsages = new ConcurrentDictionary<ISymbol, ReferenceKind>(SymbolEqualityComparer.Default);
#if DEBUG
                var handlerDeclarations = new ConcurrentBag<INamedTypeSymbol>();
#endif

                compilationContext.RegisterSyntaxNodeAction(
                    WithExceptionDebugging<SyntaxNodeAnalysisContext>(nameof(TrackTestOnlyUsage), c => c.CancellationToken,
                        syntaxContext => TrackTestOnlyUsage(syntaxContext, testOnlyUsages)),
                    SyntaxKind.IdentifierName,
                    SyntaxKind.GenericName,
                    SyntaxKind.ImplicitObjectCreationExpression);

                compilationContext.RegisterSymbolAction(WithExceptionDebugging<SymbolAnalysisContext>("RequestSymbol", c => c.CancellationToken, symbolContext =>
                {
                    if (symbolContext.IsGeneratedCode)
                    {
                        return;
                    }

                    var typeSymbol = (INamedTypeSymbol)symbolContext.Symbol;
#if DEBUG
                    LogHandlerDeclaration(typeSymbol, iRequestHandler, iRequestHandlerOfT, handlerDeclarations);
#endif

                    if (!IsRequestType(typeSymbol, iRequest, iRequestOfT) && !HasRequestBaseTypeSyntax(typeSymbol))
                    {
                        return;
                    }

                    trackedRequests.TryAdd(typeSymbol, new RequestUsageData(typeSymbol));
                    Debug.WriteLine($"[ReferenceBuddy] ROL001 request declaration: '{typeSymbol}' ({typeSymbol.ContainingAssembly.Name})");
                }), SymbolKind.NamedType);

                compilationContext.RegisterSyntaxNodeAction(WithExceptionDebugging<SyntaxNodeAnalysisContext>("RequestDeclaration", c => c.CancellationToken, syntaxContext =>
                {
                    if (syntaxContext.IsGeneratedCode)
                    {
                        return;
                    }

                    var classDeclaration = (ClassDeclarationSyntax)syntaxContext.Node;
                    var classSymbol = syntaxContext.SemanticModel.GetDeclaredSymbol(classDeclaration, syntaxContext.CancellationToken);

                    if (classSymbol == null)
                    {
                        return;
                    }

                    if (!IsRequestType(classSymbol, iRequest, iRequestOfT) && !HasRequestBaseTypeSyntax(classDeclaration))
                    {
                        return;
                    }

                    trackedRequests.TryAdd(classSymbol, new RequestUsageData(classSymbol));
                    Debug.WriteLine($"[ReferenceBuddy] ROL001 request syntax: '{classSymbol}' ({classSymbol.ContainingAssembly.Name})");
                }), SyntaxKind.ClassDeclaration);

                compilationContext.RegisterSyntaxNodeAction(WithExceptionDebugging<SyntaxNodeAnalysisContext>("RequestReference", c => c.CancellationToken, syntaxContext =>
                    {
                        if (syntaxContext.IsGeneratedCode)
                        {
                            return;
                        }

                        var typeSyntax = (TypeSyntax)syntaxContext.Node;
                        var typeSymbol = ResolveType(typeSyntax, syntaxContext.SemanticModel, syntaxContext.CancellationToken);

                        if (!IsRequestType(typeSymbol, iRequest, iRequestOfT) && !HasRequestBaseTypeSyntax(typeSymbol))
                        {
                            return;
                        }

                        var requestUsage = trackedRequests.GetOrAdd(typeSymbol, _ => new RequestUsageData(typeSymbol));

                        if (IsWithinRequest(typeSyntax, typeSymbol, syntaxContext.SemanticModel, syntaxContext.CancellationToken))
                        {
                            Debug.WriteLine($"[ReferenceBuddy] ROL001 '{typeSymbol}': ignored self-reference at {typeSyntax.GetLocation().GetLineSpan()}");

                            return;
                        }

                        var ownerSymbol = GetReferenceOwner(syntaxContext);

                        Debug.WriteLine($"[ReferenceBuddy] ROL001 '{typeSymbol}': reference at {typeSyntax.GetLocation().GetLineSpan()}, " +
                                        $"owner={ownerSymbol?.ToDisplayString() ?? "<none>"} ({ownerSymbol?.Kind})");

                        if (ownerSymbol != null)
                        {
                            requestUsage.UsageOwners.Add(ownerSymbol);
                        }
                    }),
                    SyntaxKind.IdentifierName,
                    SyntaxKind.GenericName,
                    SyntaxKind.QualifiedName,
                    SyntaxKind.AliasQualifiedName);

                compilationContext.RegisterCompilationEndAction(WithExceptionDebugging<CompilationAnalysisContext>("CompilationEnd", c => c.CancellationToken, endContext =>
                {
                    Debug.WriteLine($"[ReferenceBuddy] End '{endContext.Compilation.AssemblyName}': " +
                                    $"{trackedRequests.Count} requests, {testOnlyUsages.Count} ROL002 targets with references");

                    foreach (var requestUsage in trackedRequests.Values)
                    {
                        if (requestUsage.RequestType.IsGenericType || HasUsedImplicitlyAttribute(requestUsage.RequestType))
                        {
                            Debug.WriteLine($"[ReferenceBuddy] ROL001 '{requestUsage.RequestType}': skipped (generic or UsedImplicitly)");

                            continue;
                        }

                        if (!IsUsedOnlyInTestsOrHandlers(requestUsage, iRequestHandler, iRequestHandlerOfT))
                        {
                            continue;
                        }

                        var location = requestUsage.RequestType.Locations.FirstOrDefault(loc => loc.IsInSource);

                        if (location == null)
                        {
                            Debug.WriteLine($"[ReferenceBuddy] ROL001 '{requestUsage.RequestType}': skipped (no source declaration in this compilation)");

                            continue;
                        }

                        endContext.ReportDiagnostic(Diagnostic.Create(_rule, location, requestUsage.RequestType.Name));
                        Debug.WriteLine($"[ReferenceBuddy] ROL001 '{requestUsage.RequestType}': reported at {location.GetLineSpan()}");
                    }

#if DEBUG
                    foreach (var handler in handlerDeclarations)
                    {
                        if (!testOnlyUsages.ContainsKey(handler.OriginalDefinition))
                        {
                            var reason = IsTestOnlyCandidate(handler) ? "no qualifying direct references in this compilation" : "not a ROL002 candidate";
                            Debug.WriteLine($"[ReferenceBuddy] ROL002 [{endContext.Compilation.AssemblyName}] handler class '{handler}': skipped ({reason})");
                        }
                    }
#endif

                    foreach (var usage in testOnlyUsages)
                    {
                        if (usage.Value != ReferenceKind.Test)
                        {
                            LogHandlerUsage(endContext.Compilation.AssemblyName, usage.Key, $"skipped (references: {usage.Value})");

                            continue;
                        }

                        var declaringClass = usage.Key as INamedTypeSymbol ?? usage.Key.ContainingType;

                        if (HasUsedImplicitlyAttribute(declaringClass))
                        {
                            LogHandlerUsage(endContext.Compilation.AssemblyName, usage.Key, "skipped (UsedImplicitly)");

                            continue;
                        }

                        var location = usage.Key.Locations.First(loc => loc.IsInSource);
                        var kind = usage.Key is INamedTypeSymbol ? "Class" : "Method";
                        endContext.ReportDiagnostic(Diagnostic.Create(_testOnlyRule, location, kind, usage.Key.Name));
                        LogHandlerUsage(endContext.Compilation.AssemblyName, usage.Key, $"reported at {location.GetLineSpan()}");
                    }
                }));
            }
#if DEBUG
            catch (Exception exception) when (!IsExpectedCancellation(exception, compilationContext.CancellationToken))
            {
                LogCallbackException("CompilationStart", exception);
                throw;
            }
#endif
        }

        private static Action<TContext> WithExceptionDebugging<TContext>(
            string callbackName,
            Func<TContext, CancellationToken> getCancellationToken,
            Action<TContext> callback)
        {
#if DEBUG
            return context =>
            {
                try
                {
                    callback(context);
                }
                catch (Exception exception) when (!IsExpectedCancellation(exception, getCancellationToken(context)))
                {
                    LogCallbackException(callbackName, exception);
                    throw;
                }
            };
#else
            return callback;
#endif
        }

#if DEBUG
        private static bool IsExpectedCancellation(Exception exception, CancellationToken cancellationToken)
        {
            return exception is OperationCanceledException canceled &&
                   cancellationToken.IsCancellationRequested &&
                   canceled.CancellationToken == cancellationToken;
        }

        private static void LogCallbackException(string callbackName, Exception exception)
        {
            Debug.WriteLine($"[ReferenceBuddy] {callbackName} failed: {exception}");
        }
#endif

        private static bool HasRequestBaseTypeSyntax(ClassDeclarationSyntax classDeclaration)
        {
            if (classDeclaration.BaseList == null)
            {
                return false;
            }

            foreach (var baseType in classDeclaration.BaseList.Types)
            {
                if (IsRequestTypeSyntax(baseType.Type))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasRequestBaseTypeSyntax(INamedTypeSymbol typeSymbol)
        {
            if (typeSymbol == null)
            {
                return false;
            }

            foreach (var syntaxReference in typeSymbol.DeclaringSyntaxReferences)
            {
                if (syntaxReference.GetSyntax() is ClassDeclarationSyntax classDeclaration && HasRequestBaseTypeSyntax(classDeclaration))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasUsedImplicitlyAttribute(INamedTypeSymbol typeSymbol)
        {
            return typeSymbol.GetAttributes().Any(attribute =>
                attribute.AttributeClass?.ToDisplayString() == "JetBrains.Annotations.UsedImplicitlyAttribute");
        }

        private static bool IsAssociatedHandlerType(
            INamedTypeSymbol handlerType,
            INamedTypeSymbol requestType,
            INamedTypeSymbol iRequestHandler,
            INamedTypeSymbol iRequestHandlerOfT)
        {
            foreach (var implementedInterface in handlerType.AllInterfaces)
            {
                if (!IsRequestHandlerInterface(implementedInterface, iRequestHandler, iRequestHandlerOfT))
                {
                    continue;
                }

                if (implementedInterface.TypeArguments.Length < 1)
                {
                    continue;
                }

                if (implementedInterface.TypeArguments[0] is INamedTypeSymbol handledRequest &&
                    SymbolEqualityComparer.Default.Equals(handledRequest, requestType))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsInsideHandler(
            ISymbol symbol,
            INamedTypeSymbol requestType,
            INamedTypeSymbol iRequestHandler,
            INamedTypeSymbol iRequestHandlerOfT)
        {
            var current = symbol;

            while (current != null)
            {
                if (current is INamedTypeSymbol namedType &&
                    IsAssociatedHandlerType(namedType, requestType, iRequestHandler, iRequestHandlerOfT))
                {
                    return true;
                }

                current = current.ContainingSymbol;
            }

            return false;
        }

        private static bool IsInsideUnitTest(ISymbol symbol)
        {
            var current = symbol;

            while (current != null)
            {
                if (IsLikelyUnitTestSymbol(current))
                {
                    return true;
                }

                current = current.ContainingSymbol;
            }

            return false;
        }

        private static bool IsLikelyUnitTestSymbol(ISymbol symbol)
        {
            if (symbol is IAssemblySymbol assemblySymbol &&
                (assemblySymbol.Name.EndsWith("Tests", StringComparison.OrdinalIgnoreCase) ||
                 assemblySymbol.Name.EndsWith("Test", StringComparison.OrdinalIgnoreCase) ||
                 assemblySymbol.Name.EndsWith("UnitTests", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            if (symbol.Name.EndsWith("Tests", StringComparison.OrdinalIgnoreCase) ||
                symbol.Name.EndsWith("Test", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            foreach (var attribute in symbol.GetAttributes())
            {
                var attributeName = attribute.AttributeClass?.Name;

                if (attributeName == null)
                {
                    continue;
                }

                if (attributeName.EndsWith("Attribute", StringComparison.OrdinalIgnoreCase))
                {
                    attributeName = attributeName.Substring(0, attributeName.Length - "Attribute".Length);
                }

                if (_testAttributeNames.Contains(attributeName))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsMediatRInterface(INamedTypeSymbol symbol, string interfaceName, int arity)
        {
            return symbol != null &&
                   symbol.TypeKind == TypeKind.Interface &&
                   symbol.Arity == arity &&
                   symbol.Name == interfaceName &&
                   symbol.ContainingNamespace?.ToDisplayString() == "MediatR";
        }

        private static bool IsRequestHandlerInterface(
            INamedTypeSymbol implementedInterface,
            INamedTypeSymbol iRequestHandler,
            INamedTypeSymbol iRequestHandlerOfT)
        {
            return SymbolEqualityComparer.Default.Equals(implementedInterface.OriginalDefinition, iRequestHandler) ||
                   SymbolEqualityComparer.Default.Equals(implementedInterface.OriginalDefinition, iRequestHandlerOfT) ||
                   IsMediatRInterface(implementedInterface, "IRequestHandler", 1) ||
                   IsMediatRInterface(implementedInterface, "IRequestHandler", 2) ||
                   IsMediatRInterface(implementedInterface.OriginalDefinition, "IRequestHandler", 1) ||
                   IsMediatRInterface(implementedInterface.OriginalDefinition, "IRequestHandler", 2);
        }

        private static bool IsRequestType(INamedTypeSymbol typeSymbol, INamedTypeSymbol iRequest, INamedTypeSymbol iRequestOfT)
        {
            if (typeSymbol == null || typeSymbol.TypeKind != TypeKind.Class)
            {
                return false;
            }

            foreach (var implementedInterface in typeSymbol.AllInterfaces)
            {
                if (SymbolEqualityComparer.Default.Equals(implementedInterface, iRequest) ||
                    SymbolEqualityComparer.Default.Equals(implementedInterface.OriginalDefinition, iRequestOfT) ||
                    IsMediatRInterface(implementedInterface, "IRequest", 0) ||
                    IsMediatRInterface(implementedInterface, "IRequest", 1) ||
                    IsMediatRInterface(implementedInterface.OriginalDefinition, "IRequest", 1))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsRequestTypeSyntax(TypeSyntax typeSyntax)
        {
            if (typeSyntax is IdentifierNameSyntax identifier)
            {
                return identifier.Identifier.ValueText == "IRequest";
            }

            if (typeSyntax is GenericNameSyntax genericName)
            {
                return genericName.Identifier.ValueText == "IRequest";
            }

            if (typeSyntax is QualifiedNameSyntax qualifiedName)
            {
                return IsRequestTypeSyntax(qualifiedName.Right);
            }

            if (typeSyntax is AliasQualifiedNameSyntax aliasQualifiedName)
            {
                return IsRequestTypeSyntax(aliasQualifiedName.Name);
            }

            return false;
        }

        private static ISymbol GetReferenceOwner(SyntaxNodeAnalysisContext context)
        {
            var owner = context.SemanticModel.GetEnclosingSymbol(context.Node.SpanStart, context.CancellationToken);

            // The enclosing symbol in a base list can be the namespace rather than the declaring type.
            if (owner is INamespaceSymbol &&
                context.Node.Ancestors().OfType<BaseListSyntax>().FirstOrDefault()?.Parent is TypeDeclarationSyntax declaringType)
            {
                return context.SemanticModel.GetDeclaredSymbol(declaringType, context.CancellationToken) ?? owner;
            }

            return owner;
        }

        private static bool IsTestOnlyCandidate(ISymbol symbol)
        {
            var isClass = symbol is INamedTypeSymbol type && type.TypeKind == TypeKind.Class;
            var isClassMethod = symbol is IMethodSymbol method &&
                                (method.MethodKind == MethodKind.Ordinary || method.MethodKind == MethodKind.LocalFunction) &&
                                method.ContainingType?.TypeKind == TypeKind.Class;

            return (isClass || isClassMethod) && !symbol.IsImplicitlyDeclared &&
                   symbol.Locations.Any(location => location.IsInSource) && !IsInsideUnitTest(symbol);
        }

        private static bool IsUsedOnlyInTestsOrHandlers(
            RequestUsageData requestUsage,
            INamedTypeSymbol iRequestHandler,
            INamedTypeSymbol iRequestHandlerOfT)
        {
            if (requestUsage.UsageOwners.IsEmpty)
            {
                Debug.WriteLine($"[ReferenceBuddy] ROL001 '{requestUsage.RequestType}': no reference owners found");

                return true;
            }

            foreach (var usageOwner in requestUsage.UsageOwners)
            {
                if (usageOwner == null)
                {
                    continue;
                }

                if (SymbolEqualityComparer.Default.Equals(usageOwner, requestUsage.RequestType) ||
                    SymbolEqualityComparer.Default.Equals(usageOwner.ContainingType, requestUsage.RequestType))
                {
                    Debug.WriteLine($"[ReferenceBuddy] ROL001 '{requestUsage.RequestType}': '{usageOwner}' classified as self-reference");

                    continue;
                }

                if (IsInsideUnitTest(usageOwner))
                {
                    Debug.WriteLine($"[ReferenceBuddy] ROL001 '{requestUsage.RequestType}': '{usageOwner}' classified as test");

                    continue;
                }

                if (IsInsideHandler(usageOwner, requestUsage.RequestType, iRequestHandler, iRequestHandlerOfT))
                {
                    Debug.WriteLine($"[ReferenceBuddy] ROL001 '{requestUsage.RequestType}': '{usageOwner}' classified as associated handler");

                    continue;
                }

                Debug.WriteLine($"[ReferenceBuddy] ROL001 '{requestUsage.RequestType}': skipped (production reference from '{usageOwner}', {usageOwner.Kind})");

                return false;
            }

            return true;
        }

        private static bool IsWithinDeclaration(ISymbol owner, ISymbol target)
        {
            for (var current = owner; current != null; current = current.ContainingSymbol)
            {
                var declaration = current is IMethodSymbol method ? method.PartialDefinitionPart ?? method : current;

                if (SymbolEqualityComparer.Default.Equals(declaration.OriginalDefinition, target))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsWithinRequest(
            TypeSyntax typeSyntax,
            INamedTypeSymbol requestType,
            SemanticModel semanticModel,
            CancellationToken cancellationToken)
        {
            var typeDeclaration = typeSyntax.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();

            if (typeDeclaration == null)
            {
                return false;
            }

            var declarationSymbol = semanticModel.GetDeclaredSymbol(typeDeclaration, cancellationToken);

            return declarationSymbol != null && SymbolEqualityComparer.Default.Equals(declarationSymbol, requestType);
        }

#if DEBUG
        private static void LogHandlerDeclaration(
            INamedTypeSymbol type,
            INamedTypeSymbol handler,
            INamedTypeSymbol handlerOfT,
            ConcurrentBag<INamedTypeSymbol> declarations)
        {
            var isHandler = false;

            foreach (var implementedInterface in type.AllInterfaces)
            {
                if (IsRequestHandlerInterface(implementedInterface, handler, handlerOfT))
                {
                    isHandler = true;
                    Debug.WriteLine($"[ReferenceBuddy] Handler declaration: '{type}' ({type.ContainingAssembly.Name}) implements '{implementedInterface}'");
                }
            }

            if (isHandler)
            {
                declarations.Add(type);
            }
        }
#endif

        [Conditional("DEBUG")]
        private static void LogHandlerUsage(
            string assemblyName,
            ISymbol target,
            string message,
            SyntaxNode reference = null,
            ISymbol owner = null,
            bool ownerEvaluated = true)
        {
            var type = target as INamedTypeSymbol ?? (target as IMethodSymbol)?.ContainingType;

            if (type != null && type.AllInterfaces.Any(implementedInterface => IsRequestHandlerInterface(implementedInterface, null, null)))
            {
                var ownerDisplay = ownerEvaluated ? owner?.ToDisplayString() ?? "<none>" : "<not evaluated>";
                var referenceDetails = reference == null ? string.Empty : $"; owner={ownerDisplay}, at {reference.GetLocation().GetLineSpan()}";
                Debug.WriteLine($"[ReferenceBuddy] ROL002 [{assemblyName}] '{target}' (declared in '{type.ContainingAssembly?.Name}'): {message}{referenceDetails}");
            }
        }

        private static INamedTypeSymbol ResolveType(
            TypeSyntax typeSyntax,
            SemanticModel semanticModel,
            CancellationToken cancellationToken)
        {
            if (semanticModel.GetSymbolInfo(typeSyntax, cancellationToken).Symbol is INamedTypeSymbol symbol)
            {
                return symbol;
            }

            return semanticModel.GetTypeInfo(typeSyntax, cancellationToken).Type as INamedTypeSymbol;
        }

        private static void TrackTestOnlyUsage(
            SyntaxNodeAnalysisContext context,
            ConcurrentDictionary<ISymbol, ReferenceKind> usages)
        {
            var target = context.SemanticModel.GetSymbolInfo(context.Node, context.CancellationToken).Symbol;

            if (context.Node is ImplicitObjectCreationExpressionSyntax && target is IMethodSymbol constructor)
            {
                target = constructor.ContainingType.OriginalDefinition;
            }
            else if (target is IMethodSymbol method)
            {
                method = method.ReducedFrom ?? method;
                target = (method.PartialDefinitionPart ?? method).OriginalDefinition;
            }
            else if (target is INamedTypeSymbol type)
            {
                target = type.OriginalDefinition;
            }

            if (target == null || !IsTestOnlyCandidate(target))
            {
                LogHandlerUsage(context.SemanticModel.Compilation.AssemblyName, target, "ignored non-candidate reference", context.Node, ownerEvaluated: false);

                return;
            }

            var owner = GetReferenceOwner(context);

            if (owner == null || IsWithinDeclaration(owner, target))
            {
                LogHandlerUsage(context.SemanticModel.Compilation.AssemblyName, target, "ignored (no owner or self-reference)", context.Node, owner);

                return;
            }

            var kind = IsInsideUnitTest(owner) ? ReferenceKind.Test : ReferenceKind.Production;
            usages.AddOrUpdate(target, kind, (_, existing) => existing | kind);
            LogHandlerUsage(context.SemanticModel.Compilation.AssemblyName, target, kind.ToString(), context.Node, owner);
        }

        private sealed class RequestUsageData
        {
            public INamedTypeSymbol RequestType { get; }
            public ConcurrentBag<ISymbol> UsageOwners { get; }

            public RequestUsageData(INamedTypeSymbol requestType)
            {
                RequestType = requestType;
                UsageOwners = new ConcurrentBag<ISymbol>();
            }
        }
    }
}