[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$version = '2.6.7'
$runtime = Join-Path $PSScriptRoot '.runtime'
$env:XDG_CONFIG_HOME = Join-Path $runtime 'config'
$env:XDG_DATA_HOME = Join-Path $runtime 'data'
$env:XDG_CACHE_HOME = Join-Path $runtime 'cache'
$env:XDG_STATE_HOME = Join-Path $runtime 'state'
npm install -g "@opencode/cli@$version"
if ($LASTEXITCODE -ne 0) { throw 'OpenCode npm installation failed.' }
$executable = Join-Path (npm prefix -g) 'node_modules/@opencode/cli/bin/opencode.exe'
if (-not (Test-Path -LiteralPath $executable)) { throw 'OpenCode executable missing after npm installation.' }
$actual = & $executable --version
if ($LASTEXITCODE -ne 0 -or $actual.Trim() -ne "opencode v$version") { throw 'OpenCode version verification failed.' }
Write-Output "Installed OpenCode $actual at $executable"
Write-Output 'Configure QWEN_* environment variables, then run python tools/qwen/delegate.py validate-api.'
