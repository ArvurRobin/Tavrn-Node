# Installs a package as a real service on this Windows machine and uses it. Only for machines that are thrown away
# afterwards, such as those of GitHub.
#
#   powershell -ExecutionPolicy Bypass -File scripts/test-install.ps1 <package>

param([string] $package)

$ErrorActionPreference = 'Stop'

$service = 'Tavrn Node'
$data = Join-Path $env:ProgramData 'Tavrn\tavrn-node'
$program = Join-Path $env:ProgramFiles 'Tavrn Node\Tavrn.Node.exe'

function Wait-Node
{
    for ($try = 0; $try -lt 30; $try++)
    {
        try
        {
            if ((Invoke-WebRequest http://localhost:8080/health -UseBasicParsing).Content -eq 'Healthy')
            {
                return
            }
        }
        catch
        {
            Start-Sleep 1
        }
    }

    Get-ChildItem (Join-Path $data 'logs') | Get-Content | Write-Output
    throw 'The Node does not answer.'
}

function Assert([bool] $isRight, [string] $claim)
{
    if (-not $isRight)
    {
        throw "Not true: $claim"
    }

    Write-Output "OK: $claim"
}

$work = Join-Path $env:TEMP 'tavrn-test-install'
New-Item $work -ItemType Directory | Out-Null
& "$env:SystemRoot\System32\tar.exe" -xzf $package -C $work
$install = Join-Path $work 'tavrn-node\install.ps1'

& $install
Wait-Node
$processes = Get-CimInstance Win32_Process -Filter "Name = 'Tavrn.Node.exe'"
$owners = $processes | ForEach-Object { (Invoke-CimMethod $_ -MethodName GetOwnerSid).Sid } | Sort-Object -Unique
Assert ($owners -eq 'S-1-5-19') 'The Node runs under the account Local Service.'
$access = (Get-Acl $data).Access.IdentityReference | ForEach-Object { $_.Value } | Sort-Object -Unique
Assert ($access.Count -eq 2) "Only the service and administrators get to the data: $access"

# Ends the first process. The Node itself has to notice that and end as well, or the new one could not start.
$first = (Get-CimInstance Win32_Service -Filter "Name = '$service'").ProcessId
Stop-Process -Id $first -Force
Start-Sleep 8
Wait-Node
$second = (Get-CimInstance Win32_Service -Filter "Name = '$service'").ProcessId
Assert (($second -ne 0) -and ($second -ne $first)) 'After a crash, Windows starts the Node again.'

$before = (Get-FileHash (Join-Path $data 'node.key')).Hash
& $install
Wait-Node
Assert ((Get-FileHash (Join-Path $data 'node.key')).Hash -eq $before) 'Installing it again keeps the data.'

Stop-Service $service
$count = @(Get-Process 'Tavrn.Node' -ErrorAction SilentlyContinue).Count
Assert ($count -eq 0) 'It stops completely.'
$log = Get-ChildItem (Join-Path $data 'logs') | Get-Content | Select-Object -Last 1
Assert ($log -like '*NodeStopped*') "It stops cleanly: $log"

& $program reset-node-admin
Assert ($LASTEXITCODE -eq 2) 'The commands find the data folder of the service.'
