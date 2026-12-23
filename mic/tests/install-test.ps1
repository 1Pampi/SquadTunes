# Installs the component on a made-up microphone and removes it. Changes this computer: only for GitHub Actions.
param([Parameter(Mandatory)][string]$Tool)
if (-not $env:GITHUB_ACTIONS) { throw 'Only for GitHub Actions.' }
$Tool = (Resolve-Path $Tool).Path
$guid = '{5f0e7c0e-9999-4222-8333-444455556666}'
$fx = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Capture\$guid\FxProperties"
$clsid = '{AB6BB1AF-9C4C-45B3-A592-D08B57AE3885}'
$files = "$env:ProgramFiles\SquadTunes\squadtunes_mic.dll", "$env:ProgramData\SquadTunes\ring-v1.bin"
$keys = "HKLM:\SOFTWARE\Classes\CLSID\$clsid", "HKLM:\SOFTWARE\Classes\AudioEngine\AudioProcessingObjects\$clsid", "HKLM:\SOFTWARE\SquadTunes\Endpoints\$guid"
$script:bad = 0
function Check($name, $ok) { if ($ok) { "PASS $name" } else { "FAIL $name"; $script:bad++ } }

& $Tool install --endpoint "{0.0.1.00000000}.$guid"
Check 'install succeeds' ($LASTEXITCODE -eq 0)
foreach ($p in $files + $keys) { Check "exists: $p" (Test-Path -LiteralPath $p) }
Check 'the microphone uses the component' ((Get-ItemProperty -LiteralPath $fx).'{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},7' -eq $clsid)
$acl = (Get-Acl "$env:ProgramFiles\SquadTunes\squadtunes_mic.dll").Access | Where-Object { $_.IdentityReference -match 'Users$' -and $_.FileSystemRights -match 'Write|Modify|FullControl' }
Check 'ordinary programs cannot replace the DLL' (-not $acl)

& $Tool uninstall --all
Check 'removal succeeds' ($LASTEXITCODE -eq 0)
foreach ($p in $files + $keys) { Check "gone: $p" (-not (Test-Path -LiteralPath $p)) }
$left = if (Test-Path -LiteralPath $fx) { (Get-Item -LiteralPath $fx).Property } else { @() }
Check "nothing left in the microphone ($left)" (@($left).Count -eq 0)
# Realtek installs a service that needs Windows Audio, and then Windows refuses to stop Windows Audio alone.
$exe = "$env:TEMP\needs-audio.exe"
Set-Content "$env:TEMP\needs-audio.cs" 'class S : System.ServiceProcess.ServiceBase { static void Main() { Run(new S()); } }'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /r:System.ServiceProcess.dll "/out:$exe" "$env:TEMP\needs-audio.cs"
Set-Service Audiosrv -StartupType Manual
Start-Service Audiosrv
New-Service needs-audio -BinaryPathName $exe -DependsOn Audiosrv | Out-Null
Start-Service needs-audio
function ServicePid($n) { (Get-CimInstance Win32_Service -Filter "Name='$n'").ProcessId }
$one = ServicePid Audiosrv; $two = ServicePid needs-audio
& $Tool restart-audio
Check 'Windows Audio restarts although another service needs it' ($LASTEXITCODE -eq 0 -and (ServicePid Audiosrv) -ne $one -and (Get-Service Audiosrv).Status -eq 'Running')
Check 'the other service runs again' ((Get-Service needs-audio).Status -eq 'Running' -and (ServicePid needs-audio) -ne $two)
exit $bad
