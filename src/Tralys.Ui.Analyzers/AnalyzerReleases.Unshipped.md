; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|------
TRL3028 | Tralys.Ui | Error | An app's delegate is kept outside a seam type
TRL3029 | Tralys.Ui | Error | A value is turned into a delegate outside a seam type
TRL3030 | Tralys.Ui | Error | An event's handlers are read outside the user-code seam
TRL3031 | Tralys.Ui | Error | A packable library can't reach the user-code seam

### Removed Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|------
TRL3021 | Tralys.Ui | Error | A pooled object is posted as a tick's state
