<#
Checks both listeners against real federations: HLA 1.3 and HLA Evolved, each with and without an rtiexec.

A private RTI connection is used, on loopback with ports of its own, so no other federation is touched. The messages
come from the native agents of the broker test kit, built from its clone beside this repository.
Exit code: 0 all passed, 1 something failed, 2 the test kit or the compiler is missing, so nothing was tested.
#>
param(
    [string]$RtiFolder = ($env:MAK_RTIDIR ? $env:MAK_RTIDIR : 'C:\MAK\makRti5.0.1'),
    [string]$TestKit = (Join-Path $PSScriptRoot '..\..\..\HLABrokerTranslationTestKit')
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$listeners = Join-Path $root 'build\listeners'
$work = Join-Path $root 'build\live'
$agentSource = Join-Path $TestKit 'src\BrokerTestKit.AgentNative'

if (-not (Test-Path (Join-Path $agentSource 'btk_agent13.cpp'))) { Write-Warning "Not tested: the broker test kit isn't at $TestKit. Pass -TestKit."; exit 2 }
if (-not (Test-Path (Join-Path $RtiFolder 'bin\rtiexec.exe'))) { Write-Warning "Not tested: no MAK RTI in $RtiFolder. Pass -RtiFolder."; exit 2 }
if (-not (Test-Path (Join-Path $listeners 'listener-evolved.exe'))) { Write-Error 'Run build-listeners.bat first.' }
New-Item -ItemType Directory -Force $work | Out-Null

# The agents, built once.
if (-not (Test-Path (Join-Path $work 'agent1516e.exe'))) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    $studio = & $vswhere -all -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath | Select-Object -First 1
    if (-not $studio) { Write-Warning 'Not tested: no Visual C++ x64 tools found.'; exit 2 }
    $options = '/nologo /EHsc /MD /std:c++14 /w /O2 /DRTI_USES_STD_FSTREAM /DWIN32 /D_CRT_SECURE_NO_WARNINGS'
    @"
@call "$studio\VC\Auxiliary\Build\vcvars64.bat" >nul 2>&1
@cd /d "$work"
@cl $options /I "$RtiFolder\include\HLA13" /Fe:agent13.exe "$agentSource\btk_agent13.cpp" /link /LIBPATH:"$RtiFolder\lib" libRTI-NG_64.lib libfedtime_64.lib || exit /b 1
@cl $options /I "$RtiFolder\include\HLA1516E" /Fe:agent1516e.exe "$agentSource\btk_agent1516e.cpp" /link /LIBPATH:"$RtiFolder\lib" librti1516e64.lib libfedtime1516e64.lib || exit /b 1
"@ | Set-Content (Join-Path $work 'build.bat')
    & (Join-Path $work 'build.bat') | Out-Host
    if ($LASTEXITCODE -ne 0) { Write-Error "The test kit's agents didn't compile." }
}

# MAK refuses a .fed that declares an attribute twice, which the test FOM does on purpose. This copy doesn't.
$fed = Get-Content (Join-Path $root 'tests\TestData\Harbour-1.3.fed') -Raw
$twice = '(\(attribute ContainersMoved reliable receive\))\s*\(attribute ShiftHours reliable receive\)'
if ($fed -notmatch $twice) { Write-Error 'The test FED has changed: the repeated attribute is not where it was.' }
Set-Content (Join-Path $work 'Harbour.fed') ($fed -replace $twice, '$1')
Copy-Item (Join-Path $root 'tests\TestData\Harbour-1516-2010.xml') $work -Force

$case = {
    param($Version, $HasRtiexec, $Port, $RtiFolder, $Listeners, $Work)
    $ErrorActionPreference = 'Stop'
    $name = "HLA $($Version -eq '13' ? '1.3' : 'Evolved'), $($HasRtiexec ? 'rtiexec' : 'no rtiexec')"
    $folder = Join-Path $Work "$Version-$Port"
    New-Item -ItemType Directory -Force $folder | Out-Null
    $rid = Join-Path $folder 'rid.mtl'
    $settings = [ordered]@{
        RTI_configureConnectionWithRid = 1; RTI_forceUnlicensedForTwo = 1; RTI_useRtiExec = [int]$HasRtiexec; RTI_udpPort = $Port; RTI_tcpPort = $Port
        RTI_distributedForwarderPort = $Port + 1; RTI_destAddrString = '"229.7.7.93"'; RTI_tcpForwarderAddr = '"127.0.0.1"'; RTI_networkInterfaceAddr = '"127.0.0.1"'
    }
    # The last setting of a name wins, so these go after the RTI's own.
    ((Get-Content (Join-Path $RtiFolder 'rid.mtl') -Raw) + "`r`n" + (($settings.GetEnumerator() | ForEach-Object { "(setqb $($_.Key) $($_.Value))" }) -join "`r`n")) | Set-Content $rid

    $started = [Collections.Generic.List[Diagnostics.Process]]::new()
    function Start-Program($Path, $Arguments, $Log) {
        $info = [Diagnostics.ProcessStartInfo]::new($Path, $Arguments)
        $info.UseShellExecute = $false; $info.CreateNoWindow = $true; $info.WorkingDirectory = $Work
        $info.RedirectStandardInput = $true; $info.RedirectStandardOutput = $true; $info.RedirectStandardError = $true
        $info.StandardInputEncoding = [Text.UTF8Encoding]::new($false)
        $info.Environment['PATH'] = "$RtiFolder\bin;$env:PATH"; $info.Environment['RTI_CONFIG'] = "$RtiFolder\bin"
        $info.Environment['RTI_RID_FILE'] = $rid; $info.Environment['RTI_ASSISTANT_DISABLE'] = '1'
        $program = [Diagnostics.Process]::Start($info)
        $started.Add($program)
        $lines = [Collections.Concurrent.ConcurrentQueue[string]]::new()
        foreach ($stream in 'OutputDataReceived', 'ErrorDataReceived') {
            Register-ObjectEvent $program $stream -MessageData $lines -Action { if ($EventArgs.Data) { $Event.MessageData.Enqueue($EventArgs.Data) } } | Out-Null
        }
        $program.BeginOutputReadLine(); $program.BeginErrorReadLine()
        [pscustomobject]@{ Process = $program; Lines = $lines }
    }
    function Send($Program, [string[]]$Commands) { foreach ($command in $Commands) { $Program.Process.StandardInput.Write("$command`n") }; $Program.Process.StandardInput.Flush() }
    function Wait-Line($Program, $Pattern, $Seconds = 20) {
        $until = (Get-Date).AddSeconds($Seconds)
        while ((Get-Date) -lt $until) { if ($Program.Lines -match $Pattern) { return $true }; Start-Sleep -Milliseconds 100 }
        $false
    }

    $tab = "`t"
    $isEvolved = $Version -ne '13'
    $objects, $interactions = $isEvolved ? ('HLAobjectRoot', 'HLAinteractionRoot') : ('ObjectRoot', 'InteractionRoot')
    $fom = $isEvolved ? ((Join-Path $Work 'Harbour-1516-2010.xml') -replace '\\', '/') : 'Harbour.fed'
    $listenerPath = Join-Path $Listeners ($isEvolved ? 'listener-evolved.exe' : 'listener-hla13.exe')
    $failures = @()
    try {
        if ($HasRtiexec) {
            Start-Program "$RtiFolder\bin\rtiexec.exe" "-M -R `"$rid`"" | Out-Null
            $until = (Get-Date).AddSeconds(20)
            while (-not (Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction Ignore) -and (Get-Date) -lt $until) { Start-Sleep -Milliseconds 200 }
            Start-Sleep 2
            $early = Start-Program $listenerPath ''
            Send $early "JOIN${tab}Nothing${tab}Validator${tab}0${tab}0"
            if (-not (Wait-Line $early '^FATAL\tThere is no running federation named Nothing')) { $failures += 'a missing federation was not reported' }
        }

        $agent = Start-Program (Join-Path $Work ($isEvolved ? 'agent1516e.exe' : 'agent13.exe')) ''
        Send $agent "JOIN exec=LiveTest fed=$fom federate=Sender create=1", "CLASS name=$objects.Vessel attrs=PassengerCount,MainCargo mode=pub as=Vessel",
            "INTCLASS name=$interactions.PortMessage.BerthRequest params=RequestedBerth mode=pub as=Berth", 'REGISTER id=v1 class=Vessel name=Ship1'
        if (-not (Wait-Line $agent '^OK REGISTER')) { throw "the sender couldn't start: $($agent.Lines -match '^ERR' | Select-Object -First 1)" }

        $listener = Start-Program $listenerPath ''
        Send $listener "JOIN${tab}LiveTest${tab}Validator${tab}0${tab}$($HasRtiexec ? 0 : "1${tab}$fom")", "OBJECT${tab}$objects.Vessel${tab}PassengerCount${tab}MainCargo${tab}Nothing",
            "INTERACTION${tab}$interactions.PortMessage.BerthRequest${tab}SentBy${tab}RequestedBerth", 'START'
        if (-not (Wait-Line $listener '^LISTENING')) { throw "the listener didn't join: $($listener.Lines -match '^FATAL' | Select-Object -First 1)" }
        Start-Sleep 2

        Send $agent 'SETATTR id=v1 name=PassengerCount i16=12', 'UPDATE id=v1', 'SETATTR id=v1 name=PassengerCount i32=12', 'SETATTR id=v1 name=MainCargo hex=02000000', 'UPDATE id=v1',
            'SETPARAM class=Berth name=RequestedBerth i32=4', 'SENDINT class=Berth'
        $sender = $isEvolved -and $HasRtiexec ? 'Sender' : ''
        $expected = [ordered]@{
            'an attribute the federation lacks'  = "^ABSENT\tOBJECT\t$objects\.Vessel\tNothing$"
            'a good update'                      = "^UPDATE\t$objects\.Vessel\tShip1\t$sender\t\tPassengerCount\t000c$"
            'a value that is too long'           = "^UPDATE\t$objects\.Vessel\tShip1\t$sender\t\t.*PassengerCount\t0000000c"
            'a value in the wrong byte order'    = "^UPDATE\t$objects\.Vessel\tShip1\t$sender\t\t.*MainCargo\t02000000"
            'an interaction without a parameter' = "^INTERACTION\t$interactions\.PortMessage\.BerthRequest\t$sender\t\tRequestedBerth\t00000004$"
        }
        foreach ($item in $expected.GetEnumerator()) { if (-not (Wait-Line $listener $item.Value 8)) { $failures += "$($item.Key) didn't arrive as sent" } }

        Send $listener 'QUIT'
        if (-not $listener.Process.WaitForExit(8000)) { $failures += "the listener didn't leave" }
        Send $agent 'RESIGN', 'QUIT'
    }
    catch { $failures += "$_" }
    finally { foreach ($program in $started) { if (-not $program.HasExited) { $program.Kill($true) } } }
    [pscustomobject]@{ Case = $name; Failures = $failures }
}

# The four cases use different ports, so they can run together.
$port = 5400
$jobs = foreach ($version in '13', '1516e') { foreach ($hasRtiexec in $true, $false) { Start-Job $case -ArgumentList $version, $hasRtiexec, $port, $RtiFolder, $listeners, $work; $port += 10 } }
$results = $jobs | Wait-Job -Timeout 120 | Receive-Job
$jobs | Remove-Job -Force
foreach ($result in $results) {
    if ($result.Failures) { Write-Host "FAIL  $($result.Case)"; $result.Failures | ForEach-Object { Write-Host "      $_" } } else { Write-Host "ok    $($result.Case)" }
}
if (@($results).Count -ne 4) { Write-Host "FAIL  $(4 - @($results).Count) of the 4 cases didn't finish" }
exit ((@($results).Count -eq 4 -and -not ($results | Where-Object Failures)) ? 0 : 1)
