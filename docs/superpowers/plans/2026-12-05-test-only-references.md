# Test-only references Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Report classes and methods used exclusively by tests while honoring `[UsedImplicitly]`.

**Architecture:** Add a distinct compilation-end `ROL002` diagnostic to the existing analyzer. Collect referenced source declarations by symbol identity and distinguish test from production reference owners using the existing test detector.

**Tech Stack:** C#, Roslyn, xUnit

**Spec:** `docs/superpowers/specs/2026-12-05-test-only-references-design.md`

## Global Constraints

- No class naming or DI registration requirement; exclude test declarations.
- The new rule requires at least one direct test reference and no direct production reference. Ignore self-references. Do not infer transitive or external runtime usages.
- Class-level `[UsedImplicitly]` exempts the class and its methods, not the references they make to other symbols. Preserve `ROL001` otherwise.
- Do not add dependencies; follow the existing repository validation order.

## Review Focus

- Production caller as well as a test caller: suppress `ROL002` for both class and method.
- Unreferenced and self-referenced declarations: no `ROL002`; self-use does not mask an actual test reference.
- Method overloads: a production use of one overload does not suppress a warning for the test-only overload.
- Partial class with the attribute on only one part: suppress both rules for eligible declarations in either part.
- An exempt class calling a candidate: count the call as production use.

---

### Task 1: Test-only class and method diagnostics

**Files:** `Sources/Application/Analyzer.cs`, `Sources/Application.UnitTests/AnalyzerTests.cs`, `README.MD`.

**Interfaces:** Analyzer exposes existing `ROL001` and new `ROL002`; the latter reports at the source declaration and names the kind and symbol.

- [x] Add `Analyzer_ReportsTestOnlyClassAndMethod` with an ordinary non-Service class constructed and invoked from a test; assert the two `ROL002` declaration locations. Add `Analyzer_DoesNotReportProductionOrUnusedDeclarations` and assert no `ROL002` for mixed callers or unreferenced symbols. Cover self references, overload isolation, and that test declarations are not reported.
- [x] Run `dotnet test Sources/Application.UnitTests/Mmu.Mlra.ReferenceBuddy.UnitTests.csproj --filter FullyQualifiedName~AnalyzerTests`; expect failure for new positive assertions, not fixture compilation errors.
- [x] Implement the rule in `Analyzer.Initialize(AnalysisContext context)` using a compilation-local, thread-safe reference map keyed by `ISymbol` with `SymbolEqualityComparer.Default`. Record direct references to class types and explicit method declarations by the resolved symbol, normalizing constructed/reduced symbols to their declaration. Count object creation against the class; do not independently report constructors, accessors, or compiler-generated methods. Skip self references and classify each remaining owner using `IsInsideUnitTest(ISymbol symbol)`. Use source declaration locations for diagnostics.
- [x] Run the analyzer tests and confirm all pass.

### Task 2: Class-level suppression

**Files:** `Sources/Application/Analyzer.cs`, `Sources/Application.UnitTests/AnalyzerTests.cs`, `README.MD`.

**Interfaces:** Add `private static bool HasUsedImplicitlyAttribute(INamedTypeSymbol typeSymbol)`; use the same suppression predicate for `ROL001` targets and for `ROL002` targets or their declaring classes.

- [x] Add tests asserting no `ROL001` on an annotated request, no `ROL002` for an annotated partial class or its test-only method, and no `ROL002` on a test-referenced target also referenced by an annotated production class. Use a test fixture attribute named `JetBrains.Annotations.UsedImplicitlyAttribute` with no package dependency.
- [x] Run the analyzer tests; expect the suppression assertions to fail and the productive-caller assertion to pass already.
- [x] Inspect class symbol attributes to identify `JetBrains.Annotations.UsedImplicitlyAttribute`. Apply the filter at diagnostic reporting rather than in the reference collector. Document the new rule, suppression, and scope in `README.MD`.
- [x] Run final sequential validation: build solution, run first-party code analysis, resolve new warnings, and run `dotnet test --filter "Category!=Functional"`. Request independent review after validation and address confirmed blockers.

## Execution record

- Pre-flight: Task 2 adds class-level suppression to the compilation-end reporting delivered by Task 1; no interface conflict.
- Task 1: complete. Two expected failures, then 7/7 targeted tests passed. Ruling: register `ROL002` in the unshipped release file; correct the shipped header format after this exposed `RS2007`, without changing the shipped rule or release version.
- Task 2: complete. Two expected suppression failures, then 10/10 non-functional tests passed. Ruling: name new tests without underscores to avoid introducing `CA1707`; leave existing test warnings alone.
- Review fixes: generated production callers and target-typed `new()` each had a failing regression test before the correction. Build: 0 warnings/errors. Recommended SDK analysis: 5 existing test warnings, none introduced. Non-functional tests: 12/12.
- Deferred minor finding: the inherited test-name heuristic can classify an ordinary method with a name ending in `Test` or `Tests` as test code.
