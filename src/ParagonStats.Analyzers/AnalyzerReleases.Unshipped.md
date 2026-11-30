; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|--------------------
PS0001  | Naming   | Warning  | ShortIdentifierAnalyzer - every declared name is at least three characters and not one letter repeated (#234, #354)
PS0002  | Naming   | Warning  | ShortIdentifierAnalyzer - no declared name is a filler abbreviation as a whole (#354)
