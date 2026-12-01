; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|------
TRL0002 | Tralys.Ui | Error | A suppression names a rule that cannot be suppressed
TRL3014 | Tralys.Ui | Error | A ui handle is made with new
TRL3015 | Tralys.Ui | Error | A ui handle is nullable
TRL3016 | Tralys.Ui | Error | A callback's state is a shape it cannot keep
TRL3017 | Tralys.Ui | Error | A pooled type keeps a callback over itself
TRL3018 | Tralys.Ui | Error | A pooled type is pooled by hand
TRL3019 | Tralys.Ui | Error | A UiModel is made outside ui.Model
TRL3020 | Tralys.Ui | Error | A UiModel subscribes in its constructor
TRL3021 | Tralys.Ui | Error | A pooled object is posted as a tick's state
TRL3022 | Tralys.Ui | Error | A pooled object is kept past its frame
TRL3023 | Tralys.Ui | Error | User code is called outside the user-code seam
TRL3024 | Tralys.Ui | Error | An app-implemented member isn't marked as user code
TRL3025 | Tralys.Ui | Error | A custom layout keeps instance state
TRL3026 | Tralys.Ui | Error | A hook keeps text it can't copy

### Removed Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|------
TRL2102 | Tralys.Ui | Warning | Observable collection seen through a wider element type
TRL3011 | Tralys.Ui | Warning | A row slot remembers what it can't reset
