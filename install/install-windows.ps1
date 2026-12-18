param(
    [ValidateSet('antigravity-plugin', 'antigravity-skill', 'claude', 'codex', 'project')]
    [string]$Target = 'antigravity-plugin',
    [string]$ProjectPath = '.',
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'
$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$installer = Join-Path $scriptDir 'install.mjs'

$argsList = @($installer, '--target', $Target)
if ($Target -eq 'project') {
    $argsList += @('--project-path', $ProjectPath)
}
if ($DryRun) {
    $argsList += '--dry-run'
}

& node @argsList
exit $LASTEXITCODE
