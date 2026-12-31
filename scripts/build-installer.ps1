[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version,
    [string]$ArtifactDirectory = 'artifacts/app-unsigned',
    [string]$OutputDirectory = 'artifacts/installer-unsigned',
    [string]$CompilerPath = (Join-Path $env:ProgramFiles 'Inno Setup 7\ISCC.exe')
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot

if (-not (Test-Path -LiteralPath $CompilerPath -PathType Leaf)) {
    throw "Compiler Inno Setup 7 nao encontrado: $CompilerPath"
}

$compilerVersion = (& $CompilerPath --version | Out-String).Trim()
if ($LASTEXITCODE -ne 0 -or $compilerVersion -notmatch '^7\.\d+\.\d+$') {
    throw "Use uma versao estavel do Inno Setup 7. Versao encontrada: $compilerVersion"
}
Write-Host "Inno Setup: $compilerVersion"

$source = (Resolve-Path -LiteralPath $ArtifactDirectory).Path
if (-not (Test-Path -LiteralPath (Join-Path $source 'GerenciadorIcpBrasil.exe') -PathType Leaf)) {
    throw "Aplicativo principal nao encontrado em $source"
}
if ([IO.Path]::IsPathRooted($OutputDirectory)) {
    $output = [IO.Path]::GetFullPath($OutputDirectory)
} else {
    $output = [IO.Path]::GetFullPath((Join-Path (Get-Location).Path $OutputDirectory))
}
$sourcePrefix = $source.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
$outputPrefix = $output.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
if ($outputPrefix.StartsWith($sourcePrefix, [StringComparison]::OrdinalIgnoreCase) -or
    $sourcePrefix.StartsWith($outputPrefix, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Os diretorios de origem e saida do instalador devem ser independentes.'
}
New-Item -ItemType Directory -Path $output -Force | Out-Null

$installer = Join-Path $output "GerenciadorICPBrasilSetup-$Version.exe"
& $CompilerPath "--define=AppVersion=$Version" "--define=SourceDir=$source" "--define=OutputDir=$output" (Join-Path $repositoryRoot 'installer\GerenciadorICPBrasil.iss')
if ($LASTEXITCODE -ne 0) { throw 'Falha ao compilar o instalador.' }
if (-not (Test-Path -LiteralPath $installer -PathType Leaf)) { throw 'Instalador nao encontrado.' }
$versionInfo = (Get-Item -LiteralPath $installer).VersionInfo
if (-not [string]::Equals($versionInfo.ProductName.Trim(), 'Gerenciador ICP Brasil', [StringComparison]::Ordinal) -or
    -not [string]::Equals($versionInfo.ProductVersion.Trim(), $Version, [StringComparison]::Ordinal)) {
    throw 'Metadados inesperados no instalador gerado.'
}
Write-Host "Instalador validado em $installer"
