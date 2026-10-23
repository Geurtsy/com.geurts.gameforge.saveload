param([Parameter(Mandatory=$true)][string]$ProjectRoot, [switch]$ConfirmDisposableProject)
$ErrorActionPreference = 'Stop'
if (-not $ConfirmDisposableProject) { throw 'Explicit disposable-project consent is required. Never target a live project.' }
$root = [IO.Path]::GetFullPath($ProjectRoot).TrimEnd('\','/')
function Check-Path([string]$Path) {
    if ((Test-Path -LiteralPath $Path) -and ((Get-Item -LiteralPath $Path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Linked target: $Path" }
    if ($Path.Length + 40 -ge 260) { throw "Overlong path: $Path ($($Path.Length) characters; 40 reserved). Choose a shorter fixture root." }
    $item = [IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName($Path))
    while ($null -ne $item) {
        if ($item.Exists -and ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Linked path: $($item.FullName)" }
        $item = $item.Parent
    }
}
if (-not (Test-Path -LiteralPath "$root/ProjectSettings/ProjectVersion.txt" -PathType Leaf)) { throw 'Create a disposable Unity 6000.6.3f1 project first.' }
if (Test-Path -LiteralPath "$root/Temp/UnityLockfile") { throw 'Close the disposable Editor before importing fixture scripts.' }
$target = Join-Path $root 'Assets/_Project/Scripts/Testing/EditMode/SaveLoadRecipe'
$files = @('GameplayExample.cs','GameIntegrationRecipeTests.cs')
$outputs = @{}
foreach ($file in $files) { $outputs[(Join-Path $target $file)] = [IO.File]::ReadAllBytes((Join-Path $PSScriptRoot $file)) }
$outputs[(Join-Path $target 'Recipe.asmref')] = [Text.Encoding]::UTF8.GetBytes('{"reference":"Geurts.GameForge.SaveLoad.Editor.Tests"}' + "`r`n")
$marker = Join-Path $root 'integration_recipes_fixture.txt'
$outputs[$marker] = [Text.Encoding]::UTF8.GetBytes("Geurts disposable integration recipes v1`r`n")
# Check the complete closed write set before creating any missing parent or file.
foreach ($path in $outputs.Keys) {
    Check-Path $path
    if (Test-Path -LiteralPath $path) {
        if (-not (Test-Path -LiteralPath $path -PathType Leaf) -or [Convert]::ToBase64String([IO.File]::ReadAllBytes($path)) -cne [Convert]::ToBase64String($outputs[$path])) { throw "Existing content differs; preserved: $path. Use a fresh fixture." }
    }
}
foreach ($path in $outputs.Keys) {
    Check-Path $path
    if (Test-Path -LiteralPath $path) { continue }
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path)) | Out-Null
    $stream = [IO.File]::Open($path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    try { $stream.Write($outputs[$path],0,$outputs[$path].Length) } finally { $stream.Dispose() }
}
Write-Output 'Imported only the named recipe files, test assembly reference and disposable marker. No scenes, packages or settings were installed.'
