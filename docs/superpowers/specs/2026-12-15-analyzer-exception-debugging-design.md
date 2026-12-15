# Analyzer exception debugging

**Goal:** Make exceptions from the analyzer's registered callbacks visible in the existing `[ReferenceBuddy]` debug output, with a place to set a breakpoint.

**Approach:** Wrap each registered callback from compilation start through compilation end with a shared Debug-only catch. Print the callback label and full exception, including stack trace, then rethrow with `throw;`. Do not log cancellation requested through the callback's token. A catch around registration alone would miss callbacks that run later; swallowing exceptions would change host behavior.

**Constraints:** Preserve warning logic, Release callback behavior, and the existing `Debugger.Launch()` setup. Add no dependencies.
