; Shipped analyzer releases
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

## Release 0.1.0

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|------
TRL2001 | Tralys.Ui | Error | LINQ in a [FramePath] member or a member one calls
TRL2002 | Tralys.Ui | Error | Iterator or allocating enumerator in a [FramePath] member or a member one calls
TRL2003 | Tralys.Ui | Error | params array allocated in a [FramePath] member or a member one calls
TRL2004 | Tralys.Ui | Error | String concatenation in a [FramePath] member or a member one calls
TRL2005 | Tralys.Ui | Error | Capturing delegate in a [FramePath] member or a member one calls
TRL2006 | Tralys.Ui | Error | Boxing in a [FramePath] member or a member one calls
TRL2101 | Tralys.Ui | Warning | BCL INotifyCollectionChanged collection
TRL2102 | Tralys.Ui | Warning | Observable collection seen through a wider element type
TRL3001 | Tralys.Ui | Error | Props are not a readonly record struct of { get; init; } members
TRL3002 | Tralys.Ui | Error | A callback, handler, slot or draw lambda is not static
TRL3003 | Tralys.Ui | Error | A ui helper does not forward its caller's identity
TRL3004 | Tralys.Ui | Error | An identity-carrying ui call in a loop has no key
TRL3005 | Tralys.Ui | Error | A method that takes a Ui is not marked [FramePath]
TRL3006 | Tralys.Ui | Error | A component is not a sealed, stateless class
TRL3007 | Tralys.Ui | Error | A ui call argument is not named
TRL3008 | Tralys.Ui | Error | A component places its own root
TRL3010 | Tralys.Ui | Error | A Scope is not the resource of a using
TRL3011 | Tralys.Ui | Warning | A row slot remembers what it can't reset
TRL3012 | Tralys.Ui | Error | A hook keeps a value it can only compare by boxing

## Release 0.3.0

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

## Release 0.5.0

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|------
TRL3027 | Tralys.Ui | Error | Render code reads a property that never re-renders it

## Release 0.7.0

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

## Release 0.8.0

### Removed Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|------
TRL2001 | Tralys.Ui | Error | LINQ in a [FramePath] member or a member one calls
TRL2002 | Tralys.Ui | Error | Iterator or allocating enumerator in a [FramePath] member or a member one calls
TRL2003 | Tralys.Ui | Error | params array allocated in a [FramePath] member or a member one calls
TRL2004 | Tralys.Ui | Error | String concatenation in a [FramePath] member or a member one calls
TRL2005 | Tralys.Ui | Error | Capturing delegate in a [FramePath] member or a member one calls
TRL2006 | Tralys.Ui | Error | Boxing in a [FramePath] member or a member one calls
