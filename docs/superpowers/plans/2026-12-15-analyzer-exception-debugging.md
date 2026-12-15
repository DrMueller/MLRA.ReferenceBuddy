# Analyzer Exception Debugging Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Log unexpected analyzer callback exceptions and preserve their propagation.

**Architecture:** A generic registration-time wrapper adds the catch once per registered callback in Debug and returns the original delegate in Release. Each invocation uses its own Roslyn cancellation token.

**Tech Stack:** C#, .NET Standard 2.0, Roslyn, existing Visual Studio debug output.

**Spec:** `docs/superpowers/specs/2026-12-15-analyzer-exception-debugging-design.md`

## Global Constraints

Preserve warning logic, Release callback behavior, and the existing `Debugger.Launch()` setup. Add no dependencies.

## Review Focus

- Deferred callbacks must be protected when they run, not only when registered.
- Expected cancellation must propagate silently; an unexpected cancellation exception must still be logged.
- Original stack frames and the inner exception must appear in the log.
- A failing callback must log once and rethrow, without an extra catch around all analysis.
- Release must receive the original callback, not an invocation wrapper.

### Task 1: Wrap the analyzer callbacks

**Files:** `Sources/Application/Analyzer.cs`, `README.MD`.

- [ ] Define a temporary smoke case in the experimental VS setup or isolated test workspace: throw `new InvalidOperationException("ReferenceBuddy smoke", new Exception("inner smoke"))` from a syntax callback. Before the change, check that there is no `[ReferenceBuddy]` exception entry. Keep fault injection out of the deliverable.
- [ ] Add `private static Action<TContext> WithExceptionDebugging<TContext>(string callbackName, Func<TContext, CancellationToken> getCancellationToken, Action<TContext> callback)` to `Analyzer.cs`. Under `DEBUG`, return a delegate that invokes `callback` inside `try` and logs `[ReferenceBuddy] {callbackName} failed: {exception}` from a shared catch before `throw;`. Exclude an `OperationCanceledException` carrying the callback token when that token has been canceled. Outside `DEBUG`, return `callback` directly.
- [ ] Wrap all six registrations with explicit callback context types and distinct labels: `CompilationStart`, `TrackTestOnlyUsage`, `RequestSymbol`, `RequestDeclaration`, `RequestReference`, and `CompilationEnd`. Preserve each registration's kinds and callback body. Document the catch breakpoint and output in the existing README debugging section.
- [ ] Repeat the throw smoke case: check for one `TrackTestOnlyUsage` entry with `ReferenceBuddy smoke`, `inner smoke`, and the original throw frame; check that the exception still propagates. Also check `CompilationStart` or `CompilationEnd`, a requested `OperationCanceledException` from the callback token (no entry), and an unrequested one (entry). Remove temporary fault injection. If a debugger session is unavailable, record that the live smoke check was not run.
- [ ] Run the final build, code analysis, non-functional tests (`dotnet test --filter "Category!=Functional"`), and read-only code review. Check the analyzer in Release as well. If the Debug test runner hits the pre-existing `Debugger.Launch()`, record it and use Release for automated verification rather than changing the launch behavior.

## Execution notes

- Ruling: Work in the current checkout with explicit approval and preserve the developer's local changes.
- Ruling: Keep a direct catch in `AnalyzeCompilation` and wrap the other five registrations. A separate token-selector lambda of type `CompilationStartAnalysisContext` produced RS1012 because it registered no actions; the direct catch uses the same filter and logger without suppressing that rule.
- Ruling: Verify exception identity and stack preservation with a targeted Debug smoke test and run the non-functional suite in Release to avoid triggering the existing debugger launch. Visual Studio output and the cancellation paths were not exercised live.
- Validation: Debug solution build clean, targeted Debug smoke test red before the wrapper and green after it, and 12 non-functional tests passing in Release.
- Final review: Approved; no Critical or Major findings.
- Final: minor (deferred): A failure inside the debug logger could mask the original exception.
- Final: minor (deferred): The smoke test checks exception identity and stack preservation but not log output, cancellation filtering, or callback wiring.
