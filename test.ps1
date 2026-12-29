# Runs the real commands against a pretend PC (fake.json). No screen, sound, shutdown or lock is touched.
# Without -Part it runs its ten parts at the same time.
param([int]$Part)
$env:CLAUDE_CODE_SESSION_ID = $env:OVERNIGHT_AS = $null   # a person in a terminal, unless a test says otherwise
if (-not $Part) {
  $jobs = 1..10 | ForEach-Object { $i = $_; Start-ThreadJob -ThrottleLimit ([math]::Min(10, [math]::Max(4, [Environment]::ProcessorCount))) { pwsh -NoProfile -File $using:PSCommandPath -Part $using:i; "exit $LASTEXITCODE" } }
  $all = $jobs | Receive-Job -Wait; $all | Where-Object { $_ -notmatch '^exit ' }
  $good = @($all | Where-Object { $_ -eq 'exit 0' }).Count; "`n$(if ($good -eq 10) { 'all passed' } else { 'NOT all passed' }): $(@($all | Where-Object { $_ -match '^ok' }).Count) checks ok, $(@($all | Where-Object { $_ -match '^FAIL' }).Count) failed"
  exit [int]($good -ne 10)
}
$exe = "$PSScriptRoot\overnight.exe"; $root = Join-Path ([IO.Path]::GetTempPath()) "overnight-test-$PID"; $script:n = 0; $script:bad = 0
function New-Pc { $script:d = "$root\$((++$script:n))"; New-Item -ItemType Directory -Force $d | Out-Null
  Set-Pc @{ Session = '1'; AtSignIn = $false; Ended = ''; Screens = @{ A = @{ Name = 'big'; Value = 80 }; B = @{ Name = 'small'; Value = 35 } }; Sounds = @{ S = @{ Name = 'speakers'; Volume = 0.4; Muted = $false }; H = @{ Name = 'headphones'; Volume = 0.15; Muted = $true } } } }
function Set-Pc($pc) { $pc | ConvertTo-Json -Depth 5 | Set-Content "$d\fake.json" }
function Get-Pc { for ($i = 0; ; $i++) { try { return Get-Content "$d\fake.json" -Raw -EA Stop | ConvertFrom-Json -AsHashtable } catch { if ($i -gt 50) { throw }; Start-Sleep -Milliseconds 20 } } }
# Under the same lock as the pretend PC itself, or one of the two changes gets lost.
function Edit-Pc([scriptblock]$change) { $l = $null; while (-not $l) { try { $l = [IO.File]::Open("$d\fake.lock", 'OpenOrCreate', 'ReadWrite', 'None') } catch { Start-Sleep -Milliseconds 10 } }; try { $p = Get-Pc; . $change; Set-Pc $p } finally { $l.Dispose() } }
function Get-Saved { for ($i = 0; ; $i++) { try { return Get-Content "$d\state.json" -Raw -EA Stop | ConvertFrom-Json -AsHashtable } catch { if ($i -gt 50) { throw }; Start-Sleep -Milliseconds 20 } } }
function on { $script:out = (& $exe @args --dir $d --fake 2>&1) -join "`n"; $script:code = $LASTEXITCODE }
function Get-CoverId { [int](Get-Content "$d\cover.ready").Split(' ')[1] }
function Test-Cover { try { [IO.File]::Open("$d\cover.lock", 'OpenOrCreate', 'ReadWrite', 'None').Dispose(); $false } catch { $true } }
function Wait-For([scriptblock]$c) { for ($i = 0; $i -lt 100; $i++) { if (& $c) { return $true }; Start-Sleep -Milliseconds 100 }; $false }
function Test-Dark { $p = Get-Pc; $p.Screens.A.Value -eq 0 -and $p.Screens.B.Value -eq 0 -and $p.Sounds.S.Muted -and $p.Sounds.H.Muted }
function Test-Normal { $p = Get-Pc; $p.Screens.A.Value -eq 80 -and $p.Screens.B.Value -eq 35 -and -not $p.Sounds.S.Muted -and $p.Sounds.S.Volume -eq 0.4 -and $p.Sounds.H.Muted -and $p.Sounds.H.Volume -eq 0.15 }
function Check($what, $ok) { if (-not $ok) { $script:bad++ }; "{0}  {1}{2}" -f $(if ($ok) { 'ok  ' } else { 'FAIL' }), $what, $(if ($ok) { '' } else { "`n      code $code, said: $out`n      pc: $(Get-Content "$d\fake.json" -Raw | ConvertFrom-Json | ConvertTo-Json -Depth 5 -Compress)`n      log: $((Get-Content "$d\overnight.log" -Tail 12 -EA SilentlyContinue) -join "`n           ")" }) }

if ($Part -eq 1) {
New-Pc; on start --as a
Check 'start: covered, dimmed, muted' ($code -eq 0 -and (Test-Dark) -and (Test-Cover))
Check 'start: old values are on disk, sign-in safety net is set' ((Get-Saved).Screens.A.Value -eq 80 -and (Get-Saved).Screens.B.Value -eq 35 -and -not (Get-Saved).Sounds.S.Muted -and (Get-Pc).AtSignIn)
$cover = Get-CoverId; on start --as a; on start --as b
Check 'second start keeps the old values and the same cover' ((Get-Saved).Screens.A.Value -eq 80 -and -not (Get-Saved).Sounds.S.Muted -and (Get-CoverId) -eq $cover)
on stop --as a
Check 'one agent stops: still on for the other' ((Test-Dark) -and (Test-Cover) -and $out -match 'still work: b')
on stop --as a
Check 'the same agent stops twice: still on for the other' ((Test-Dark) -and (Test-Cover))
on stop --as b
Check 'the last one stops: all back, cover gone, safety net removed' ($code -eq 0 -and (Test-Normal) -and -not (Test-Cover) -and -not (Get-Pc).AtSignIn)
on stop --as b; $c1 = $code; on stop
Check 'stop twice does nothing' ($c1 -eq 0 -and $code -eq 0 -and (Test-Normal))

New-Pc; on stop
Check 'stop without a start does nothing' ($code -eq 0 -and (Test-Normal))
on stop --lok; Check 'a mistyped option is refused' ($code -eq 1)
on stop --shutdown --lock; Check 'shutdown and lock together are refused' ($code -eq 1)
on stop --as; Check '--as without a name is refused' ($code -eq 1)

New-Pc; on start; on start --as a; Set-Content "$d\touch" x
Check 'you touch the PC: all back' ((Wait-For { Test-Normal }) -and (Wait-For { -not (Test-Cover) }))
on status; Check 'status says why it ended and who still works' ($out -match '^Off.*key was pressed' -and $out -match '(?m)^  a, until' -and $out -notmatch '(?m)^  you, until')
Edit-Pc { $p.Screens.A.Value = 60 }; on stop --as a
Check 'stop after that does not undo your own new brightness' ($code -eq 0 -and (Get-Pc).Screens.A.Value -eq 60)

}
if ($Part -eq 2) {
New-Pc; on start --as a; Stop-Process -Id (Get-CoverId) -Force; [void](Wait-For { -not (Test-Cover) })
on start --as a; Check 'cover crashed, start again: new cover, old values kept' ((Test-Cover) -and (Get-Saved).Screens.A.Value -eq 80 -and -not (Get-Saved).Sounds.S.Muted)
Stop-Process -Id (Get-CoverId) -Force; [void](Wait-For { -not (Test-Cover) }); on stop --as a
Check 'cover crashed, stop: all back' ($code -eq 0 -and (Test-Normal))

New-Pc; on start --as a; on start --as b; on stop --as b --shutdown; Stop-Process -Id (Get-CoverId) -Force; [void](Wait-For { -not (Test-Cover) }); Edit-Pc { $p.Session = '2' }
on _recover; Check 'power cut: the next sign-in puts all back, no shutdown' ((Test-Normal) -and -not (Get-Pc).AtSignIn -and (Get-Pc).Ended -eq '')
on start --as c; on stop --as c; Start-Sleep 6; Check 'a shutdown wish from before the power cut is forgotten' ((Get-Pc).Ended -eq '' -and (Test-Normal))

New-Pc; on start --as a; Stop-Process -Id (Get-CoverId) -Force; [void](Wait-For { -not (Test-Cover) }); Edit-Pc { $p.Session = '2' }; on start --as b
Check 'power cut, then start before anything was put back: old values kept' ((Get-Saved).Screens.A.Value -eq 80 -and -not (Get-Saved).Holds.ContainsKey('a')); on stop --as b; Check '  and stop puts them back' (Test-Normal)

New-Pc; on start --as a; $l = 'state.json', 'state.json.bak' | ForEach-Object { [IO.File]::Open("$d\$_", 'Open', 'ReadWrite', 'None') }; Set-Content "$d\touch" x; [void](Wait-For { -not (Test-Path "$d\touch") }); Start-Sleep 1; $l | ForEach-Object { $_.Dispose() }
Check 'you come back while the saved values are blocked for a moment: still all back' ((Wait-For { Test-Normal }) -and (Wait-For { -not (Test-Cover) }))
New-Pc; on start --as a; Set-Content "$d\state.json" '{"On":tr'; on stop
Check 'damaged state file: the copy beside it is used' (Test-Normal)

New-Pc; Edit-Pc { $p.Screens.B.Broken = $true }; on start --as a
Check 'a screen that does not answer: the rest goes on, and it says so' ($code -eq 0 -and $out -match 'small does not answer' -and (Get-Pc).Screens.A.Value -eq 0 -and (Get-Pc).Screens.B.Value -eq 35); on stop --as a; Check '  and stop is clean' ($code -eq 0 -and (Test-Normal))
New-Pc; on start --as a; Edit-Pc { $p.Screens.B.Broken = $true }; on stop --as a
Check 'a screen stops answering before stop: said, value and safety net kept' ($code -eq 2 -and $out -match 'small is NOT back to brightness 35' -and (Get-Pc).Screens.A.Value -eq 80 -and (Get-Pc).AtSignIn)
Edit-Pc { $p.Screens.B.Broken = $false }; on start --as a; Check '  a new start does not save its 0' ((Get-Saved).Screens.B.Value -eq 35); on stop --as a; Check '  and the next stop puts it back' ($code -eq 0 -and (Test-Normal))
New-Pc; on start --as a; Edit-Pc { $p.Screens.B.Unplugged = $true }; on stop --as a; Check 'an unplugged screen: said, value kept' ($code -eq 2 -and $out -match 'not connected' -and (Get-Saved).Screens.B.Value -eq 35)

}
if ($Part -eq 3) {
function New-OffPc([hashtable]$more = @{}) { New-Pc; Edit-Pc { $p.Screens.B.CanOff = $true; foreach ($k in $more.Keys) { $p.Screens.B[$k] = $more[$k] } } }
function Test-B($power, $value) { $b = (Get-Pc).Screens.B; $b.Power -eq $power -and $b.Value -eq $value }
New-OffPc; on start --as a; Start-Sleep 2
Check 'default: a screen that can is turned off, the other is dimmed' ((Test-B 4 35) -and (Get-Pc).Screens.A.Value -eq 0 -and (Get-Pc).Screens.A.Power -ne 4 -and $out -match '1 turned off, 1 dimmed')
Stop-Process -Id (Get-CoverId) -Force; [void](Wait-For { -not (Test-Cover) }); on start --as a; on stop --as a; Check '  after a crash and a new start, stop still wakes it' ($code -eq 0 -and (Test-B 1 35) -and (Test-Normal))
on start --as a --dim; Check '--dim: dimmed, not off' ((Test-B 1 0) -and (Get-Pc).Screens.A.Value -eq 0); on stop --as a; Check '  and back' (Test-Normal)
on start --as a --keep screens; Start-Sleep 1; Check '--keep screens: only covered and muted' ((Test-B 1 35) -and (Get-Pc).Screens.A.Value -eq 80 -and (Get-Pc).Sounds.S.Muted -and (Test-Cover)); on stop --as a; Check '  and back' (Test-Normal)
on start --only sound --keep sound; $c1 = $code; on stop --dim; Check '--only with --keep, or --dim with stop, is refused' ($c1 -eq 1 -and $code -eq 1)
New-OffPc @{ WakesItself = $true }; on start --as a; Check 'a screen that does not stay off is dimmed instead' (Wait-For { Test-B 1 0 }); on stop --as a; Check '  and back' (Test-Normal); on start --as a; Check '  and is only dimmed the next time' ((Test-B 1 0) -and $out -notmatch 'turned off'); on stop --as a
New-OffPc @{ Vanishes = $true }; on start --as a; Check 'a screen that disappears when off is remembered' (Wait-For { (Get-Saved).CanOff.B -eq $false }); Edit-Pc { $p.Screens.B.Power = 1 }; Check '  and dimmed when it comes back' (Wait-For { Test-B 1 0 }); on stop --as a; Check '  and back' (Test-Normal)
New-OffPc @{ NoWake = $true }; on start --as a; on stop --as a; Check 'a screen that will not wake: said, and tried again later' ($code -eq 2 -and $out -match 'power button' -and (Get-Pc).AtSignIn -and (Get-Pc).Screens.A.Value -eq 80); Edit-Pc { $p.Screens.B.NoWake = $false }; on stop; Check '  and the next stop wakes it' ($code -eq 0 -and (Test-B 1 35))
}
if ($Part -eq 5) {
New-Pc; on start --as a; on stop --as a --shutdown --dry-run; Start-Sleep 6
Check 'dry run: all back, no shutdown' ((Test-Normal) -and $out -match 'would shut down' -and (Get-Pc).Ended -eq '')
on start --as a; on stop --as a --lock; Check 'lock comes after all is back' ((Get-Pc).Ended -eq 'lock;')
New-Pc; on start --as a; on stop --as a --shutdown; Check 'shutdown comes after all is back' ((Test-Normal) -and (Wait-For { (Get-Pc).Ended -eq 'shutdown;' }))
New-Pc; on start --as a; on start --as b; on stop --as a --shutdown; Start-Sleep 6
Check 'shutdown waits while another agent works' ((Get-Pc).Ended -eq '' -and (Test-Dark)); on stop --as b; Check '  and comes when that one stops' (Wait-For { (Get-Pc).Ended -eq 'shutdown;' })
New-Pc; on start --as a; on stop --as a --shutdown; on start --as b; Start-Sleep 6; Check 'work that starts during the warning holds the shutdown back' ((Get-Pc).Ended -eq '' -and (Test-Dark)); on stop; Check '  plain stop ends it for all, without shutdown' ((Test-Normal) -and (Get-Pc).Ended -eq '')

}
if ($Part -eq 4) {
New-Pc; on start --as dead --hours 0.0008; Check 'a dead agent runs out of time: all back by itself' ((Wait-For { Test-Normal }) -and (Wait-For { -not (Test-Cover) }) -and (Get-Pc).Ended -eq '')
New-Pc; on start --as dead --hours 0.0014; on start --as a; on stop --as a --shutdown; Check 'a dead agent does not hold back a shutdown forever' ((Test-Dark) -and (Wait-For { (Get-Pc).Ended -eq 'shutdown;' }))

New-Pc; 1..6 | ForEach-Object { Start-Process $exe "start --as p$_ --dir `"$d`" --fake" -WindowStyle Hidden -PassThru } | Wait-Process
Check 'six starts at the same moment: right values, six names' ((Wait-For { (Get-Saved).Holds.Count -eq 6 }) -and (Get-Saved).Screens.A.Value -eq 80 -and (Test-Dark))
1..6 | ForEach-Object { Start-Process $exe "stop --as p$_ --dir `"$d`" --fake" -WindowStyle Hidden -PassThru } | Wait-Process; Check 'six stops at the same moment: all back' ((Test-Normal) -and -not (Test-Cover))

New-Pc; $t = Get-Date; $out = cmd /c "$exe start --as cmd --dir $d --fake" | Out-String; $s1 = ((Get-Date) - $t).TotalSeconds; Check "cmd: returns at once ($([math]::Round($s1,1)) s) and the cover stays" ($s1 -lt 8 -and (Test-Cover))
$bash = "$env:ProgramFiles\Git\bin\bash.exe"; $out = & $bash -c "'$($exe.Replace('\','/'))' stop --as cmd --dir '$($d.Replace('\','/'))' --fake" | Out-String; Check 'Git Bash: stop works' ((Test-Normal) -and -not (Test-Cover))

}
function Get-Layout { try { @((Get-Content "$d\frames\layout.json" -Raw -EA Stop | ConvertFrom-Json).Items) } catch { , @() } }
function Test-Overlap { $l = @(Get-Layout); for ($i = 0; $i -lt $l.Count; $i++) { for ($j = 0; $j -lt $i; $j++) { $a = $l[$i]; $b = $l[$j]; if ($a.X -lt $b.X + $b.W -and $b.X -lt $a.X + $a.W -and $a.Y -lt $b.Y + $b.H -and $b.Y -lt $a.Y + $a.H) { return $true } } }; $false }
function Get-Card($id) { Get-ChildItem "$d\cards" -Filter *.json -EA SilentlyContinue | ForEach-Object { try { Get-Content $_ -Raw -EA Stop | ConvertFrom-Json -AsHashtable } catch { } } | Where-Object { $_.Id -eq $id } }
function Get-PanelId { try { [IO.File]::Open("$d\panel.lock", 'OpenOrCreate', 'ReadWrite', 'None').Dispose(); 0 } catch { 1 } }
if ($Part -eq 6) {
New-Pc; on show task hello --as a; Check 'a card before start is refused, with the reason' ($code -eq 1 -and $out -match 'has not started overnight')
on start --as a; on start --as b; on show task "Rendering" note=x --as a
Check 'show: a card appears, bottom centre of the main screen' ($code -eq 0 -and (Wait-For { (Get-Layout).Count -eq 1 }) -and [math]::Abs((Get-Layout)[0].X + (Get-Layout)[0].W / 2 - 1720) -le 2 -and (Get-Layout)[0].Y -gt 900 -and (Get-Layout)[0].H -gt 250)
$old = (Get-Layout)[0].File; on show task "Uploading" --as a; Check 'set: changes one field, keeps the others, draws again' ((Get-Card task).Fields.text -eq 'Uploading' -and (Get-Card task).Fields.note -eq 'x' -and (Wait-For { (Get-Layout)[0].File -ne $old }))
on show task "Other agent" --as b --screen 2 --at top-left; Check 'another agent, another screen and place, same id' ((Wait-For { (Get-Layout).Count -eq 2 }) -and @(Get-Layout | Where-Object { $_.X -eq 3494 -and $_.Y -eq 54 }).Count -eq 1)
on show stat title=T value=5 --as a --at '10%,20%' --pin --id s2; Check 'a pinned card is exactly there' (Wait-For { @(Get-Layout | Where-Object { [math]::Abs($_.X + $_.W / 2 - 344) -le 2 -and [math]::Abs($_.Y + $_.H / 2 - 288) -le 2 }).Count -eq 1 })
on show clock --as a; Check 'the clock goes to the top, nothing overlaps' ((Wait-For { (Get-Layout).Count -eq 4 }) -and -not (Test-Overlap))
$b = (Get-Layout).Count; on show clock --as b; Start-Sleep 2; Check 'two agents show the same clock: drawn once' ((Get-Layout).Count -eq $b); on hide clock --as b
$w = @(Get-Layout).H; on settings size=0.5; Check 'settings: cards change size at once, and it is kept' ((Wait-For { ((Get-Layout).H | Measure-Object -Sum).Sum -lt 0.7 * ($w | Measure-Object -Sum).Sum }) -and $out -match '(?m)^size=0.5'); on settings; $c1 = $out -match '(?m)^size=0.5'; on settings size=big; Check '  a wrong size is refused' ($c1 -and $code -eq 1); on settings size=2
on status; Check 'status lists the cards' ($out -match '(?m)^  task +screen 1, by a')
on stop --as a; Check 'an agent stops: only its cards go away' ((Wait-For { (Get-Layout).Count -eq 1 }) -and (Get-Card task).Owner -eq 'b')
on hide task --as b; Check 'hide' ((Wait-For { (Get-Layout).Count -eq 0 }) -and $out -match 'Hidden: task')
on show task z --as b; [void](Wait-For { (Get-Layout).Count -eq 1 }); Check 'a card that stands still: the drawing process ends' ((Wait-For { (Get-PanelId) -eq 0 }) -or (Wait-For { (Get-PanelId) -eq 0 }) -or (Wait-For { (Get-PanelId) -eq 0 }))
$old = (Get-Layout)[0].File; on show task zz --as b; Check '  and comes back for a change' (Wait-For { (Get-Layout)[0].File -ne $old })
on stop --as b; Check 'cards change nothing about the restore' ((Test-Normal) -and (Wait-For { (Get-PanelId) -eq 0 }) -and -not (Get-ChildItem "$d\cards\*.json"))
}
if ($Part -eq 8) {
function New-LightPc { New-Pc; Edit-Pc { $p.Lights = @{ C = @{ Name = 'case'; Part = 'lights'; Value = '100' }; K = @{ Name = 'keys'; Part = 'keyboard'; Value = '180' }; D = @{ Name = 'deck'; Part = 'streamdeck'; Value = '89' } } } }
function Test-Lights($c, $k, $s) { $l = (Get-Pc).Lights; $l.C.Value -eq $c -and $l.K.Value -eq $k -and $l.D.Value -eq $s }
New-LightPc; on start; Check 'lights: case, keyboard and Stream Deck go dark too' ((Test-Lights 0 0 0) -and (Test-Dark) -and $out -match 'case dark')
on start --as b; Check '  a second start keeps the old values' ((Get-Saved).Lights.K.Value -eq '180' -and (Get-Saved).Lights.D.Value -eq '89')
Stop-Process -Id (Get-CoverId) -Force; [void](Wait-For { -not (Test-Cover) }); on start; Check '  also after a crash' ((Get-Saved).Lights.K.Value -eq '180'); on stop; Check '  and stop brings them back exactly' ($code -eq 0 -and (Test-Lights 100 180 89) -and (Test-Normal))
on start; Edit-Pc { $p.Lights.K.Broken = $true }; on stop; Check 'a light that does not come back: said, the rest is back' ($code -eq 2 -and $out -match 'keys: light is NOT back to 180' -and (Test-Normal) -and (Get-Pc).AtSignIn); Edit-Pc { $p.Lights.K.Broken = $false }; on stop; Check '  and the next stop does it' ($code -eq 0 -and (Test-Lights 100 180 89))
on start --only sound; $p = Get-Pc; Check '--only sound: nothing but the sound' ($p.Sounds.S.Muted -and $p.Screens.A.Value -eq 80 -and (Test-Lights 100 180 89) -and $out -match 'not covered'); on show task x; Check '  a card says that nobody sees it' ($out -match 'not covered'); on stop; Check '  and back' (Test-Normal)
Edit-Pc { $p.Screens.B.CanOff = $true }; on start --only screens; $p = Get-Pc; Check '--only screens: dimmed without cover, never off, sound stays' ($p.Screens.B.Value -eq 0 -and $p.Screens.B.Power -eq 1 -and -not $p.Sounds.S.Muted); on stop
on start --keep sound,keyboard; $p = Get-Pc; Check '--keep: leaves out just those' (-not $p.Sounds.S.Muted -and (Test-Lights 0 180 0) -and $p.Screens.A.Value -eq 0); on stop; Check '  and back' ((Test-Normal) -and (Test-Lights 100 180 89) -and (Get-Pc).Screens.B.Power -eq 1)
on settings keep=keyboard; on start; Check 'settings: a plain start leaves out the keyboard' (Test-Lights 0 180 0); on stop; on start --only keyboard; Check '  unless asked for' (Test-Lights 100 0 89); on stop
on start --only nothing; $c1 = $code; on start --keep nothing; $c2 = $code; on stop --keep sound; $c3 = $code; on start sound; Check 'wrong parts are refused' ($c1 -eq 1 -and $c2 -eq 1 -and $c3 -eq 1 -and $code -eq 1 -and (Test-Normal))
}
if ($Part -eq 7) {
New-Pc; on start --as a; $f = "$d\render.log"; Set-Content $f "Frame 10%`nFrame 20%"
on show progress title=R --file $f --match '(\d+)%' --every 2 --as a; $h1 = (Get-Card progress).Fields.value; [IO.File]::AppendAllText($f, "Frame 30%`rFrame 55%`r"); Check 'file and match: follows the log by itself' ($h1 -eq '20' -and (Wait-For { (Get-Card progress).Fields.value -eq '55' }))
on show log --file $f lines=2 --as a; Check 'log shows the last lines' ((Get-Card log).Fields.text -eq "Frame 30%`nFrame 55%")
on show stat --id live --run "echo {`"value`": 7, `"note`": `"seven`"}" --as a; Check 'run: JSON fills several fields' ((Get-Card live).Fields.value -eq '7' -and (Get-Card live).Fields.note -eq 'seven'); on hide live --as a
on show stat --id late --file "$d\later.txt" --every 2 --as a; $w = $out; Set-Content "$d\later.txt" 99; Check 'a file that is not there yet: said, then picked up' ($code -eq 0 -and $w -match 'No value yet' -and (Wait-For { (Get-Card late).Fields.value -eq '99' }))
on show task one --as a; Check 'more than 3 cards: a hint' ($out -match 'You now show 4 cards'); on hide --all --as a
on show chart values="1 2 3" --as a; on show chart value=4 --as a; Check 'chart collects its values' ("$((Get-Card chart).History)" -eq '1 2 3 4')
on show log --id steps add="first" --as a; on show steps add="second" --as a; Check 'add puts a line under the others' ((Get-Card steps).Fields.text -eq "first`nsecond")
Set-Content "$d\ring.xaml" '<Grid><Ellipse Width="80" Height="80" Stroke="{StaticResource Tone}" StrokeThickness="{{value}}"/><TextBlock Text="{{title}}"/></Grid>'
on show "$d\ring.xaml" value=6 title='{x} <&"' --as a; Check 'your own component, with awkward characters' ($code -eq 0 -and (Get-Card ring).Component -eq 'ring')
on show ring value=abc --as a; Check 'a value that breaks the card is refused, the old one stays' ($code -eq 1 -and (Get-Card ring).Fields.value -eq '6')
Set-Content "$d\bad.xaml" '<Grid><Nope/></Grid>'; on show "$d\bad.xaml" --as a; Check 'wrong XAML: refused, with the reason' ($code -eq 1 -and $out -match 'XAML is wrong.*Nope')
on show nothere --as a; $c1 = $code -eq 1 -and $out -match 'The kinds are .*progress'; on show task x --at nowhere --as a; $c2 = $code -eq 1; on show task x --screen 5 --as a; Check 'unknown component, place and screen are refused' ($c1 -and $c2 -and $code -eq 1 -and $out -match 'there is no screen 5')
$r = foreach ($x in (Get-ChildItem "$PSScriptRoot\components\*.xaml").BaseName) { if ($x -ne 'image') { on preview $x --out "$d\$x.png"; if ($code -ne 0 -or -not (Test-Path "$d\$x.png")) { $x } } }; Check 'every built-in component draws, even when empty' (-not $r)
on preview image file="$d\task.png" --out "$d\i.png"; Check 'picture card' ($code -eq 0)
Set-Content "$d\cards\broken.json" '{"Owner'; Set-Content "$d\touch" x; Check 'a damaged card file never stops the restore' ((Wait-For { Test-Normal }) -and (Wait-For { -not (Test-Cover) }))
on show ring value=3 --as a; Check 'after you came back, a card command is harmless and says so' ($code -eq 0 -and $out -match 'is off right now' -and (Test-Normal)); on stop --as a
}
if ($Part -eq 9) {
# The layout: many mixes of cards, on both screens.
function Test-Inside { -not @(Get-Layout | Where-Object { $_.X -lt 0 -or $_.Y -lt 0 -or $_.Y + $_.H -gt $(if ($_.X -ge 3440) { 1080 } else { 1440 }) -or ($_.X -lt 3440 -and $_.X + $_.W -gt 3440) -or $_.X + $_.W -gt 5360 }) }
New-Pc; on start --as a; on start --as b; on show task small --as a; [void](Wait-For { (Get-Layout).Count -eq 1 }); $big = (Get-Layout)[0].H
$cards = @(, @('clock')) + , @('progress', 'Render', '40') + , @('stat', 'Passed', '55') + , @('chart', 'Loss', 'values=1 5 2 8') + , @('pc') + , @('list', 'Steps', '[x] One|[>] Two|[ ] Three') + , @('bars', 'Bars', 'A=1|B=5')
foreach ($s in 1, 2) { $n = $s; $who = if ($s -eq 1) { 'a' } else { 'b' }; foreach ($c in $cards) { on show @c --screen $s --as $who; if ($code) { "      $out" } }; $want = if ($s -eq 1) { 8 } else { 15 }
  Check "screen $($s): $(if ($s -eq 1) { 8 } else { 7 }) cards without any overlap, all inside" ((Wait-For { (Get-Layout).Count -eq $want }) -and -not (Test-Overlap) -and (Test-Inside)) }
Check 'a crowd makes cards smaller' ((Get-Layout | Where-Object { $_.X -lt 3440 } | Measure-Object H -Minimum).Minimum -lt $big)
on hide --all --as b; on hide --all --as a; [void](Wait-For { (Get-Layout).Count -eq 0 }); on show task small --as a; Check '  and they grow again' (Wait-For { (Get-Layout).Count -eq 1 -and (Get-Layout)[0].H -eq $big })
on hide task --as a; on show progress P 10 --at top-left --as a; on show clock --at top --as a; on show stat S 5 --at center --pin --size 1 --as a; [void](Wait-For { (Get-Layout).Count -eq 3 })
Check 'cards keep off a pinned one in the middle' (-not (Test-Overlap) -and @(Get-Layout | Where-Object { [math]::Abs($_.X + $_.W / 2 - 1720) -le 2 -and [math]::Abs($_.Y + $_.H / 2 - 720) -le 2 }).Count -eq 1)
on show text --id t2 T hello --at center --pin --as a; Check 'two pinned in one place are stacked, a point can overlap and is said' ($code -eq 0 -and $out -notmatch 'overlap'); on show text --id t3 T hello --at '50%,50%' --pin --as a; Check '  said' ($out -match 'overlap, because both are pinned')
on hide --all --as a; $before = $null; on show progress P 1 --as a; on show stat S 9 --as a; [void](Wait-For { (Get-Layout).Count -eq 2 }); $x = "$((Get-Layout).Y)"; on show stat 10 --as a; Start-Sleep 2; Check 'a longer number does not move the cards' ("$((Get-Layout).Y)" -eq $x)
on stop; New-Pc; Edit-Pc { $p.Screens.A.CanOff = $true }; on start --as a; on show task x --as a; Check 'main screen off: the card goes to the lit one' ($out -match 'screen 2' -and $out -notmatch 'turned off' -and (Wait-For { @(Get-Layout).Count -eq 1 -and (Get-Layout)[0].X -ge 3440 })); on stop; Check '  and all is back' (Test-Normal)
}
if ($Part -eq 10) {
# The command line.
on; Check 'no command: the help' ($code -eq 1 -or $out -match 'overnight start'); $r = foreach ($h in 'start', 'stop', 'status', 'show', 'hide', 'preview', 'cards', 'settings', 'agents', 'progress', 'clock') { $t = (& $exe help $h) -join "`n"; if ($LASTEXITCODE -or $t.Length -lt 40) { $h } }; Check 'help exists for every command and card' (-not $r)
$long = foreach ($h in '', 'start', 'stop', 'show', 'settings', 'agents') { & $exe help $h | Where-Object { $_.Length -gt 96 } }; Check 'help fits in a normal window' (-not $long)
$t = (& $exe stop --help) -join "`n"; Check '--help after a command' ($t -match 'overnight stop -')
New-Pc; on stopp; Check 'a mistyped command: a guess' ($code -eq 1 -and $out -match 'Did you mean stop'); on start --hous 3; $c1 = $out -match 'Did you mean --hours'; on start --keep sond; $c2 = $out -match 'Did you mean sound'; on start sound; $c3 = $out -match '--only sound or --keep sound'; on stop --keep sound; Check 'a mistyped option or part: a guess, and nothing happens' ($c1 -and $c2 -and $c3 -and $out -match 'it is for start' -and (Test-Normal) -and -not (Test-Cover))
$env:CLAUDE_CODE_SESSION_ID = '11111111-2222-3333-4444-555555555555'; on start --as other; on start; on show task mine; Check 'an agent is known by its session' ($code -eq 0 -and (Get-Card task).Owner -eq $env:CLAUDE_CODE_SESSION_ID); on hide --all --as other; $c1 = [bool](Get-Card task)
on stop; Check '  and its stop ends only its own part' ($c1 -and (Test-Dark) -and $out -match 'still work: other'); on stop --all; Check '  stop --all ends it for everyone' ((Test-Normal) -and -not (Test-Cover))
on start --keep=sound; Check '--option=value works too' (-not (Get-Pc).Sounds.S.Muted); $env:CLAUDE_CODE_SESSION_ID = $null; on stop; Check 'a person''s stop ends it for everyone' (Test-Normal)
on start --for old --no-sound --black; $p = Get-Pc; Check 'the old spellings still work' ($code -eq 0 -and -not $p.Sounds.S.Muted -and $p.Screens.A.Value -eq 80); on show progress --for old Render 40; on set progress value=50 --for old; Check '  also for cards' ((Get-Card progress).Fields.value -eq '50'); on stop --for old
on start; on show progress Render 40 note=n; on show progress 55; $c = (Get-Card progress).Fields; Check 'words without a name: title and value; the rest stays' ($c.title -eq 'Render' -and $c.value -eq '55' -and $c.note -eq 'n'); on show progress note=; Check '  an empty field is cleared' ((Get-Card progress).Fields.note -eq '')
on show bars Time 'Intro=12|End=8'; $c1 = (Get-Card bars).Fields.items -eq 'Intro=12|End=8'; Set-Content "$d\b.log" "x`ny"; on show log Build --file "$d\b.log"; $c = (Get-Card log).Fields; Check '  items, and the title of a log' ($c1 -and $c.title -eq 'Build' -and $c.text -eq "x`ny")
on show task a; on show task --id second b; on show second c; Check 'a second card of a kind, changed by its name' ((Get-Card second).Fields.text -eq 'c' -and (Get-Card task).Fields.text -eq 'a'); on hide nope; Check 'hiding a card that is not there: said' ($out -match 'no card nope.*Yours are'); on stop
on start --dim; on stop; on settings dim=on; on start; Check 'settings dim=on' ((Get-Pc).Screens.A.Value -eq 0); on stop; on settings keep=sound,keyboard; $c1 = $out -match '(?m)^keep=sound,keyboard'; on settings keep=; Check 'settings: a list, as PowerShell passes it' ($c1 -and $out -match '(?m)^keep=\r?$'); on settings bla=1; Check 'an unknown setting is refused' ($code -eq 1)
}
Remove-Item $root -Recurse -Force -EA SilentlyContinue
exit [int]($bad -gt 0)
