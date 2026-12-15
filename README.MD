# MLRA.ReferenceBuddy

ReferenceBuddy is a C# Roslyn analyzer that flags code which has no visible production references. It helps you review whether a MediatR request, class, or method is still needed, even if it is covered by tests. A warning is a prompt to review the code, not proof that it is safe to delete.

[![Build Status](https://drmueller.visualstudio.com/Fun%20Project/_apis/build/status%2FMLRA%2FMLRA.ReferenceBuddy-CI?repoName=DrMueller%2FMLRA.ReferenceBuddy&branchName=master)](https://drmueller.visualstudio.com/Fun%20Project/_build/latest?definitionId=260&repoName=DrMueller%2FMLRA.ReferenceBuddy&branchName=master)

## Rules

Both rules report warnings at the declaration of the affected symbol.

| Rule | What it checks | When it warns |
| --- | --- | --- |
| `ROL001` | Non-generic MediatR request classes (`IRequest` or `IRequest<TResponse>`) | The request has no references outside tests, its own declaration, and its associated handlers. A completely unreferenced request also triggers this rule. The warning points to the request, not the handler. |
| `ROL002` | Classes, methods, and local functions declared in classes, regardless of naming or DI registration | The symbol has at least one direct test reference and no direct production reference in the same compilation. Test declarations and self-references do not count. A symbol with no references does not trigger this rule. |

For example, if only `OrderTests` calls `OrderService.CalculateTotal()`, `ROL002` can warn on `CalculateTotal`. If a production class also calls it directly, the method does not trigger the rule. The service class is evaluated separately based on references to the class itself.

## How tests are recognized

The analyzer uses naming and attribute conventions. It recognizes names ending in `Test` or `Tests` (case-insensitive) on the referencing symbol or its containers, including the assembly. It also recognizes attributes by short name: `Fact`, `Theory`, `Test`, `TestMethod`, `TestClass`, and `TestFixture`. These are heuristics: a production method whose name happens to end in `Test` can be treated as test code.

## Implicit usages and analysis limits

Place `[JetBrains.Annotations.UsedImplicitly]` on a class to suppress `ROL001` for that class and `ROL002` for that class and its methods. References **from** the annotated class to other declarations still count.

The analyzer only sees references in the current compilation. It does not follow callers in other projects or infer indirect usages through reflection, runtime dispatch, or dependency injection. `ROL002` counts direct references in generated code; `ROL001` ignores generated code.

## Debugging missing warnings

Build the VSIX and analyzer in **Debug**, set the VSIX project as the startup project, and start debugging. Open the affected solution in the experimental Visual Studio instance. In the debugging instance's **Output → Debug** window, look for lines prefixed with `[ReferenceBuddy]`. If live analysis runs in a separate process, attach the debugger to the Roslyn process hosting the analyzer.

- `Start` and `End` identify the compilation being analyzed. `ROL001` logs recognized requests, reference locations and owners, and the decision to report or skip the warning on the **request**.
- `Handler declaration` shows which MediatR interface the handler implements. `ROL002` logs direct references to the handler or its methods, whether they counted as `Test` or `Production`, and any report or skip decision for tracked targets. When no direct references count for a handler class, the trace explicitly records why the class was skipped. A handler declaration alone does not produce a `ROL002` warning. A test in a separate project cannot provide a direct test reference in the handler's compilation.

Unexpected callback exceptions appear as `[ReferenceBuddy] <callback> failed:` followed by the full exception and stack trace. Set a breakpoint in `LogCallbackException` to inspect the exception before it is rethrown. Expected callback cancellation is not logged.

The traces do not change warning behavior and are omitted from Release builds. Review source paths and symbol names before sharing the output.

## Dependency policy

Direct NuGet dependencies use major-bounded version ranges (for example `[x.y.z, nextMajor.0.0)`) to keep compatibility broad while avoiding unintended major-version upgrades.
