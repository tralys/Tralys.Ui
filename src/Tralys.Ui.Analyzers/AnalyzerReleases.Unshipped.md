; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### Removed Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|------
TRL2001 | Tralys.Ui | Error | LINQ in a [FramePath] member or a member one calls
TRL2002 | Tralys.Ui | Error | Iterator or allocating enumerator in a [FramePath] member or a member one calls
TRL2003 | Tralys.Ui | Error | params array allocated in a [FramePath] member or a member one calls
TRL2004 | Tralys.Ui | Error | String concatenation in a [FramePath] member or a member one calls
TRL2005 | Tralys.Ui | Error | Capturing delegate in a [FramePath] member or a member one calls
TRL2006 | Tralys.Ui | Error | Boxing in a [FramePath] member or a member one calls
