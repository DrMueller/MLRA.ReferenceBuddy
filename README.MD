**Continuous integration (CI):**

[![Build Status](https://drmueller.visualstudio.com/Fun%20Project/_apis/build/status%2FMLRA%2FMLRA.ReferenceBuddy-CI?repoName=DrMueller%2FMLRA.ReferenceBuddy&branchName=master)](https://drmueller.visualstudio.com/Fun%20Project/_build/latest?definitionId=260&repoName=DrMueller%2FMLRA.ReferenceBuddy&branchName=master)

**Diagnostics:**

- `ROL001`: Warns when a MediatR request is unused or referenced only by tests and/or its associated handlers.
- `ROL002`: Warns when a class or method declared in the current compilation has a direct test reference but no direct production reference in that compilation. It does not infer callers in other projects, through runtime dispatch, or through reflection. Test declarations and self-references are excluded.

`[JetBrains.Annotations.UsedImplicitly]` on a class suppresses these diagnostics for that class and its methods. References it makes to other declarations still count.

**Dependency policy:**

- Direct NuGet dependencies use major-bounded version ranges (for example `[x.y.z, nextMajor.0.0)`) to keep compatibility broad while avoiding unintended major-version upgrades.
