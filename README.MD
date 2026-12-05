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

## Dependency policy

Direct NuGet dependencies use major-bounded version ranges (for example `[x.y.z, nextMajor.0.0)`) to keep compatibility broad while avoiding unintended major-version upgrades.
