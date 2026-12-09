; Shipped analyzer releases
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

## Release 0.1.0

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|------
TRL0001 | Tralys.Ui | Error | Two inputs generated the same file name
TRL4001 | Tralys.Ui | Error | Design tokens do not compile
TRL4002 | Tralys.Ui | Warning | No design token fills a theme slot

## Release 0.5.0

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|------
TRL4003 | Tralys.Ui | Warning | No reader claims a design token

## Release 0.6.0

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
TRL4004 | Tralys.Ui | Info | No slot reads a design token of a kind no token group holds
TRL4005 | Tralys.Ui | Warning | A design token's hex disagrees with its colour components
