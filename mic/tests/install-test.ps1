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
exit $bad
