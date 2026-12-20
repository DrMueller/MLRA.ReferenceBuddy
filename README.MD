# MLRA.ReferenceBuddy

## Why the analyzer cannot determine solution-wide usage

A regular Roslyn `DiagnosticAnalyzer` analyzes one project compilation at a time.
Its compilation-end action runs at the end of that project compilation, not at
the end of the solution. A project reference gives the analyzer symbols from
the referenced assembly, but not the source syntax trees of projects that
reference it.

For example, suppose `Application` declares `LoadFarmLicenseQuery`,
`Application.UnitTests` references it from a `[Fact]` test, and `Presentation`
dispatches it through `SendAsync`. While analyzing `Application`, the analyzer
can see the query and its handler, but it cannot see the controller source in
`Presentation` or the test source in `Application.UnitTests`. An analyzer run
for `Presentation` can see the dispatch, but that is a different compilation
and does not send its result back to the analyzer run for `Application`.

Therefore a regular analyzer cannot reliably make a solution-wide negative
claim such as "there are no references outside handlers and tests" and report
that result at the request declaration. Adding the analyzer to every project
does not combine their reference data.

Solution-wide analysis is still possible with Roslyn. A solution-aware host,
such as a command-line tool or IDE/Workspace extension, can open the solution,
search references across its projects, classify them, and report a diagnostic.
In that design, the host performs the solution-wide aggregation; it is not done
by a standalone `DiagnosticAnalyzer`. A build integration could also provide a
precomputed solution-wide reference index to an analyzer, but that index must
be generated and kept in sync for the whole solution.

## What this analyzer currently does

ReferenceBuddy analyzes references within the current compilation. In
particular, `ROL001` currently treats a production reference from a handler as
a production use and suppresses the warning. Changing that classification to
allow handler references is a separate rule change; it does not remove the
project-compilation boundary described above.

For the details of `ROL001`, `ROL002`, test recognition, and other analysis
limits, see the sections below.

ReferenceBuddy is a C# Roslyn analyzer that flags code which has no visible production references. It helps you review whether a MediatR request, class, or method is still needed, even if it is covered by tests. A warning is a prompt to review the code, not proof that it is safe to delete.

[![Build Status](https://drmueller.visualstudio.com/Fun%20Project/_apis/build/status%2FMLRA%2FMLRA.ReferenceBuddy-CI?repoName=DrMueller%2FMLRA.ReferenceBuddy&branchName=master)](https://drmueller.visualstudio.com/Fun%20Project/_build/latest?definitionId=260&repoName=DrMueller%2FMLRA.ReferenceBuddy&branchName=master)

## Rules

Both rules report warnings at the declaration of the affected symbol.

| Rule | What it checks | When it warns |
| --- | --- | --- |
| `ROL001` | Non-generic MediatR request classes (`IRequest` or `IRequest<TResponse>`) | The request has no references outside tests and its own declaration. A reference from a handler or any other production code suppresses the rule; only test references and self-references are ignored. A completely unreferenced request also triggers this rule. The warning points to the request, not the handler. |
| `ROL002` | Classes, methods, and local functions declared in classes, regardless of naming or DI registration | The symbol has at least one direct test reference and no direct production reference in the same compilation. Test declarations and self-references do not count. A symbol with no references does not trigger this rule. |

For example, if only `OrderTests` calls `OrderService.CalculateTotal()`, `ROL002` can warn on `CalculateTotal`. If a production class also calls it directly, the method does not trigger the rule. The service class is evaluated separately based on references to the class itself.

## How tests are recognized

The analyzer uses naming and attribute conventions. It recognizes names ending in `Test` or `Tests` (case-insensitive) on the referencing symbol or its containers, including the assembly. It also recognizes attributes by short name: `Fact`, `Theory`, `Test`, `TestMethod`, `TestClass`, and `TestFixture`. These are heuristics: a production method whose name happens to end in `Test` can be treated as test code.

## Implicit usages and analysis limits

Place `[JetBrains.Annotations.UsedImplicitly]` on a class to suppress `ROL001` for that class and `ROL002` for that class and its methods. References **from** the annotated class to other declarations still count.

The analyzer only sees references in the current compilation. It does not follow callers in other projects or infer indirect usages through reflection, runtime dispatch, or dependency injection. `ROL002` counts direct references in generated code; `ROL001` ignores generated code.
