param([string]$RepositoryRoot = (Split-Path $PSScriptRoot -Parent), [switch]$RequireUnityEvidence)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$RepositoryRoot = [IO.Path]::GetFullPath($RepositoryRoot)
function Read-Json([string]$Relative) { return [IO.File]::ReadAllText((Join-Path $RepositoryRoot $Relative)) | ConvertFrom-Json }
function Require([bool]$Condition, [string]$Message) { if (-not $Condition) { throw $Message } }
function Get-StableUnityVersion([string]$Value) {
    Require ($Value -match '^(?<build>\d+\.\d+\.\d+)f(?<release>\d+)$') "Invalid final Unity Editor version: $Value"
    return [version]("$($Matches.build).$($Matches.release)")
}
function Resolve-Owned([string]$Relative) {
    Require (-not [IO.Path]::IsPathRooted($Relative) -and $Relative -notmatch '(^|[\\/])\.\.([\\/]|$)') "Unsafe release path: $Relative"
    $path = [IO.Path]::GetFullPath((Join-Path $RepositoryRoot $Relative))
    Require ($path.StartsWith($RepositoryRoot.TrimEnd('\','/') + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) "Path escapes owner: $Relative"
    return $path
}
Require (Test-Path -LiteralPath (Resolve-Owned 'AGENTS.md.meta') -PathType Leaf) 'AGENTS.md lacks its Unity metadata; immutable Git packages cannot generate it.'
Require ([IO.File]::ReadAllText((Resolve-Owned 'AGENTS.md.meta')) -match '(?m)^guid: [0-9a-f]{32}\r?$') 'AGENTS.md has invalid Unity asset metadata.'
$package = Read-Json 'package.json'
$capability = Read-Json 'ForgeCapabilities.json'
$documents = Read-Json 'ReleaseDocumentation.json'
Require ($capability.schemaVersion -eq '1.0.0' -and $documents.schemaVersion -eq '1.0.0') 'Unsupported release metadata schema.'
Require ($capability.packageId -eq $package.name -and $documents.packageId -eq $package.name) 'Release package identity mismatch.'
Require ($capability.packageVersion -eq $package.version -and $documents.packageVersion -eq $package.version) 'Stale release capability/documentation version.'
Require ([version]$package.version -gt [version]$documents.previousVersion) 'The release must exceed its previous published version.'
$ids = @{}
foreach ($operation in $capability.operations) {
    Require ($operation.id -cmatch '^[a-z][a-z0-9]*(?:_[a-z0-9]+)*$' -and -not $ids.ContainsKey($operation.id)) "Invalid/duplicate operation: $($operation.id)"
    $ids[$operation.id] = $true
    $source = Resolve-Owned $operation.source
    Require (Test-Path -LiteralPath $source -PathType Leaf) "Missing operation source: $($operation.source)"
    $code = [IO.File]::ReadAllText($source)
    Require ($code.Contains($operation.symbol)) "Unsupported operation symbol: $($operation.symbol)"
    if ($operation.id -ne 'inspect_sources') { Require ($code.Contains('"' + $operation.id + '"')) "Operation ID absent from its owner source: $($operation.id)" }
}
$features = @{}
foreach ($feature in $capability.features) {
    Require ($feature.id -cmatch '^[a-z][a-z0-9]*(?:_[a-z0-9]+)*$' -and -not $features.ContainsKey($feature.id)) "Invalid/duplicate feature: $($feature.id)"
    $features[$feature.id] = $true
    Require ($feature.provider -in @('editor','runtime','none') -and -not [string]::IsNullOrWhiteSpace($feature.maturity)) "Invalid feature provider/maturity: $($feature.id)"
    Require ($feature.implemented -or @($feature.operations).Count -eq 0) "Planned feature advertises operations: $($feature.id)"
    foreach ($id in $feature.operations) { Require ($ids.ContainsKey($id)) "Unknown supported operation: $id" }
    Require (@($feature.validation).Count -gt 0) "Feature validation scope missing: $($feature.id)"
}
$expectedDependencies = @{}
foreach ($property in $package.dependencies.PSObject.Properties) { $expectedDependencies[$property.Name] = [string]$property.Value }
foreach ($dependency in $capability.prerequisites | Where-Object { $_.kind -eq 'package' -and $_.required }) {
    Require ($expectedDependencies.ContainsKey($dependency.id) -and $expectedDependencies[$dependency.id] -eq $dependency.minimumVersion) "Dependency declaration mismatch: $($dependency.id)"
}
foreach ($id in $expectedDependencies.Keys) {
    Require (@($capability.prerequisites | Where-Object { $_.id -eq $id -and $_.kind -eq 'package' -and $_.required -and $_.minimumVersion -eq $expectedDependencies[$id] }).Count -eq 1) "Dependency omitted from capabilities: $id"
}
if ($package.name -notin @('com.geurts.gameforge.god','com.geurts.gameforge.bigbang','com.geurts.gameforge.documentation')) {
    Require ($expectedDependencies.ContainsKey('com.geurts.gameforge.god')) 'God dependency missing.'
    Require (@($expectedDependencies.Keys | Where-Object { $_ -like 'com.geurts.*' -and $_ -ne 'com.geurts.gameforge.god' }).Count -eq 0) 'A peer integration became mandatory.'
}
if ($package.name -in @('com.geurts.gameforge.bigbang','com.geurts.gameforge.documentation')) { Require (-not $expectedDependencies.ContainsKey('com.geurts.gameforge.god')) 'Independent adapter/installer acquired a God dependency.' }
$current = @($documents.currentDocuments)
$history = @($documents.historicalDocuments)
Require (@($current | Where-Object { $_ -in $history }).Count -eq 0) 'Current and historical documentation overlap.'
foreach ($relative in $current) {
    $path = Resolve-Owned $relative
    Require (Test-Path -LiteralPath $path -PathType Leaf) "Missing current guide: $relative"
    $text = [IO.File]::ReadAllText($path)
    $blocks = [regex]::Matches($text, '(?s)<!-- GEURTS-RELEASE-CONTEXT:BEGIN -->\s*```json\s*(?<json>.*?)\s*```\s*<!-- GEURTS-RELEASE-CONTEXT:END -->')
    Require ($blocks.Count -eq 1) "Current guide lacks one release context: $relative"
    $context = $blocks[0].Groups['json'].Value | ConvertFrom-Json
    Require ($context.packageId -eq $package.name -and $context.packageVersion -eq $package.version) "Stale current guide: $relative"
    $claims = @{}; foreach ($property in $context.dependencies.PSObject.Properties) { $claims[$property.Name] = [string]$property.Value }
    Require ($claims.Count -eq $expectedDependencies.Count) "Current guide dependency count mismatch: $relative"
    foreach ($id in $expectedDependencies.Keys) { Require ($claims.ContainsKey($id) -and $claims[$id] -eq $expectedDependencies[$id]) "Current guide dependency mismatch: $relative / $id" }
    # Current prose may state dependency minimums, but old introductions and explicitly historical sections retain their original identities.
    $prose = [regex]::Split($text, '(?im)^#{1,6}\s+(?:change\s*log|release history|version history)\b')[0]
    foreach ($line in $prose -split "`r?`n") {
        if ($line -match '(?i)\b(?:historical|introduced|original|provenance|migration|minimum compatibility profile)\b' -or $line -notmatch '(?i)\b(?:requires?|depend(?:s|ency)?|install|use|manifest|minimum|mandatory)\b') { continue }
        foreach ($id in $expectedDependencies.Keys) {
            $alias = if ($id -eq 'com.geurts.gameforge.god') { '(?:God|com\.geurts\.gameforge\.god)' } else { [regex]::Escape($id) }
            foreach ($claim in [regex]::Matches($line, '(?i)' + $alias + '\*{0,2}\s+\*{0,2}(?<version>\d+\.\d+\.\d+)')) {
                Require ($claim.Groups['version'].Value -eq $expectedDependencies[$id]) "Stale prose dependency: $relative / $id / $($claim.Groups['version'].Value)"
            }
        }
    }
    foreach ($claim in [regex]::Matches($text, '(?m)^Release\s+(?<version>\d+\.\d+\.\d+)(?:\s|[.,:]|$)')) { Require ($claim.Groups['version'].Value -eq $package.version) "Stale current release prose: $relative" }
    foreach ($match in [regex]::Matches($text, '(?m)^# [^\r\n]*?(?<version>\d+\.\d+\.\d+)\s*$')) { Require ($match.Groups['version'].Value -eq $package.version) "Stale current guide heading: $relative" }
    foreach ($match in [regex]::Matches($text, '\]\((?<path>[^)]+)\)')) {
        $link = [Uri]::UnescapeDataString($match.Groups['path'].Value.Trim('<','>').Split('#')[0])
        if ($link -eq '' -or $link -match '^[a-zA-Z][a-zA-Z0-9+.-]*:' -or $link.StartsWith('/')) { continue }
        $resolved = [IO.Path]::GetFullPath((Join-Path (Split-Path $path -Parent) $link))
        if ($resolved.StartsWith($RepositoryRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { Require (Test-Path -LiteralPath $resolved) "Broken current guide link: $relative -> $link" }
    }
}
Require ([IO.File]::ReadAllText((Resolve-Owned 'README.md')).Contains('(Documentation~/AIUsability.md)')) 'The package entry point must link supported AI usage.'
foreach ($relative in $history) { Require (Test-Path -LiteralPath (Resolve-Owned $relative) -PathType Leaf) "Missing explicitly classified historical document: $relative" }
foreach ($file in Get-ChildItem -LiteralPath (Join-Path $RepositoryRoot 'Documentation~') -File -Filter '*.md') {
    $relative = 'Documentation~/' + $file.Name
    Require ($relative -in $current -or $relative -in $history) "Unclassified documentation: $relative"
}
foreach ($example in $documents.examples) {
    $path = Resolve-Owned $example.source
    Require ((Test-Path -LiteralPath $path -PathType Leaf) -and [IO.File]::ReadAllText($path).Contains($example.symbol)) "Missing supported example: $($example.source)"
    $sourceText = [IO.File]::ReadAllText($path).Replace("`r`n", "`n").TrimEnd()
    $found = $false
    foreach ($relative in $current) {
        $text = [IO.File]::ReadAllText((Resolve-Owned $relative)).Replace("`r`n", "`n")
        $sample = [regex]::Match($text, '(?s)<!-- GEURTS-EXAMPLE: ' + [regex]::Escape($example.source) + ' -->\s*```csharp\n(?<code>.*?)\n```')
        if ($sample.Success) { Require ($sample.Groups['code'].Value.TrimEnd() -ceq $sourceText) "Guide example differs from compile-checked source: $relative"; $found = $true }
    }
    Require $found "Supported example is absent from current guides: $($example.source)"
}
# Bind semantic checks to the tested source commit and the Unity Package Manager resolution.
if ($RequireUnityEvidence) {
    $evidence = Read-Json 'Documentation~/AIUsabilityValidation.json'
    $minimumUnity = Get-StableUnityVersion "$($package.unity).$($package.unityRelease)"
    $testedUnity = Get-StableUnityVersion $evidence.unityVersion
    Require ($evidence.packageId -ceq $package.name -and $evidence.packageVersion -ceq $package.version -and $testedUnity -ge $minimumUnity -and $capability.validation.unityVersion -ceq $evidence.unityVersion) 'Unity evidence does not match the current release or supported Editor baseline.'
    $commit = $evidence.testedSourceCommit
    Require ($commit -cmatch '^[0-9a-f]{40}$' -and $evidence.publicationReady -eq $true) 'The release must record a tested Git commit and pass its Unity checks.'
    $testedPackage = @($evidence.testedPackageSources | Where-Object { $_.packageId -ceq $package.name })
    Require ($testedPackage.Count -eq 1 -and $testedPackage[0].source -ceq 'git' -and
        $testedPackage[0].version -ceq $package.version -and $testedPackage[0].commit -ceq $commit -and
        $testedPackage[0].gitUrl -ceq "https://github.com/Geurtsy/com.geurts.gameforge.saveload.git#$commit") 'The exact Save and Load candidate was not resolved from its owning Git source.'
    & git -C $RepositoryRoot merge-base --is-ancestor $commit HEAD
    Require ($LASTEXITCODE -eq 0) 'The tested source commit must be present in the candidate Git history.'
    & git -C $RepositoryRoot diff --quiet $commit -- package.json Runtime Editor Tests Tools~ Samples~
    Require ($LASTEXITCODE -eq 0) 'The package source or examples differ from the Unity-tested Git candidate.'
    foreach ($recipe in @($documents.integrationRecipes)) {
        if ($null -eq $recipe) { continue }
        $record = @($evidence.integrationRecipes | Where-Object { $_.source -eq $recipe.source })
        Require ($record.Count -eq 1 -and $record[0].compiled -and $record[0].failed -eq 0 -and $record[0].skipped -eq 0) "Integration recipe was not compiled and exercised successfully: $($recipe.source)"
        foreach ($testName in $recipe.tests) { Require ($testName -in @($record[0].passedTests)) "Integration recipe test was not executed: $testName" }
    }
    Require ($evidence.failed -eq 0 -and $evidence.skipped -eq 0 -and $evidence.passed -gt 0 -and $evidence.examplesCompiled) 'Unity validation/examples did not pass.'
    Require (@($evidence.passedTests | Select-Object -Unique).Count -eq $evidence.passed) 'Native validation is missing distinct test results.'
    $compiler = $evidence.compilerQualification
    Require ($compiler.diagnosticPolicyVersion -ceq 'native-default-diagnostics-v1' -and
        $compiler.unityVersion -ceq $evidence.unityVersion -and $compiler.testedSourceCommit -ceq $commit -and
        $compiler.diagnostics -eq 0 -and $compiler.inputsUnchanged) 'Default compiler diagnostics are missing or do not match the tested source.'
    Require (@($compiler.assemblies | Where-Object { $_.diagnostics -ne 0 -or $_.sourceCount -lt 1 }).Count -eq 0) 'A resolved Unity assembly has invalid compiler results.'
    foreach ($assembly in @('Geurts.GameForge.SaveLoad', 'Geurts.GameForge.SaveLoad.Editor', 'Geurts.GameForge.SaveLoad.Editor.Tests')) {
        Require (@($compiler.assemblies | Where-Object { $_.assembly -ceq $assembly }).Count -eq 1) "Missing compiler assembly result: $assembly"
    }
}
[pscustomobject]@{ Package=$package.name; Version=$package.version; CurrentGuides=$current.Count; Operations=@($capability.operations).Count; UnityEvidenceRequired=[bool]$RequireUnityEvidence } | ConvertTo-Json -Compress
