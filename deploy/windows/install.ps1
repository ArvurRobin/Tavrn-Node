# Installs the Tavrn Node as a service, or replaces an installed one with this version. Run it in the unpacked package,
# in a PowerShell window opened as administrator:
#
#   powershell -ExecutionPolicy Bypass -File install.ps1
#
# The data in C:\ProgramData\Tavrn\tavrn-node stays as it is.

#Requires -RunAsAdministrator

$ErrorActionPreference = 'Stop'

$service = 'Tavrn Node'
$account = 'NT AUTHORITY\LocalService'
$programFolder = Join-Path $env:ProgramFiles 'Tavrn Node'
$newFolder = "$programFolder.new"
$dataFolder = Join-Path $env:ProgramData 'Tavrn\tavrn-node'
$startLimit = [TimeSpan]::FromMinutes(5)

# PowerShell does not stop by itself when a program reports an error.
function Invoke-Program([string] $program, [string[]] $arguments)
{
    & $program @arguments | Out-Null
    if ($LASTEXITCODE -ne 0)
    {
        throw "$program has failed with code $LASTEXITCODE."
    }
}

if (-not (Test-Path (Join-Path $PSScriptRoot 'Tavrn.Node.exe')))
{
    throw 'Tavrn.Node.exe is missing. Unpack the whole package first.'
}

# Copied completely before the old version stops, so that a full disk breaks nothing.
if (Test-Path $newFolder)
{
    Remove-Item $newFolder -Recurse -Force
}

Copy-Item $PSScriptRoot $newFolder -Recurse

# Only the service and administrators get to the data, which includes the keys of the Node.
New-Item $dataFolder -ItemType Directory -Force | Out-Null
Invoke-Program 'icacls.exe' @(
    $dataFolder, '/inheritance:r', '/grant', '*S-1-5-19:(OI)(CI)F', '/grant', '*S-1-5-32-544:(OI)(CI)F')

$installed = Get-Service $service -ErrorAction SilentlyContinue
if ($installed)
{
    Write-Output 'Stopping the running Node ...'
    Stop-Service $service
}

if (Test-Path $programFolder)
{
    Remove-Item $programFolder -Recurse -Force
}

Move-Item $newFolder $programFolder

if (-not $installed)
{
    $program = '"' + (Join-Path $programFolder 'Tavrn.Node.exe') + '"'
    $empty = New-Object System.Security.SecureString
    $credential = New-Object System.Management.Automation.PSCredential($account, $empty)
    New-Service -Name $service -BinaryPathName $program -StartupType Automatic -Credential $credential `
        -Description 'Hosts Tavrn Servers.' | Out-Null
}

# After a crash, Windows starts the Node again, like systemd does on Linux. The second line makes that also count when
# the program ends by itself with an error.
Invoke-Program 'sc.exe' @('failure', $service, 'reset=', '86400', 'actions=', 'restart/5000/restart/5000/restart/60000')
Invoke-Program 'sc.exe' @('failureflag', $service, '1')

Start-Service $service
(Get-Service $service).WaitForStatus('Running', $startLimit)

$settings = Get-Content (Join-Path $dataFolder 'settings.json') -Raw | ConvertFrom-Json
Write-Output "The Tavrn Node runs. Open it in a browser: http://localhost:$($settings.port)"
$codeFile = Join-Path $dataFolder 'setup-code.txt'
if (Test-Path $codeFile)
{
    Write-Output "Your setup code: $(Get-Content $codeFile)"
}
