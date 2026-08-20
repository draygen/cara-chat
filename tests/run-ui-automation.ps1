[CmdletBinding()]
param(
    [int]$SandboxPort = 18770,
    [string]$WslDistribution = '',
    [switch]$KeepArtifacts
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$careerRoot = (Resolve-Path (Join-Path $repoRoot '..\career-agent')).Path
$runId = [Guid]::NewGuid().ToString('N')
$tempRoot = Join-Path $PSScriptRoot ".tmp\$runId"
$appOutput = Join-Path $tempRoot 'app'
$resultRoot = Join-Path $PSScriptRoot 'TestResults'
$linuxRoot = "/tmp/cara-chat-ui-qa-$runId"
$linuxDb = "$linuxRoot/career.db"
$linuxPidFile = "$linuxRoot/backend.pid"
$backendScript = Join-Path $tempRoot 'backend.sh'
$linuxBackendScript = "/mnt/c/projects/cara-chat/tests/.tmp/$runId/backend.sh"
$baseUrl = "http://127.0.0.1:$SandboxPort"
$appProcess = $null
$backendProcess = $null
$failed = $false
$failureMessage = ''

function Assert-True([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw "ASSERTION FAILED: $Message" }
}

function Invoke-WinApp([string[]]$Arguments, [switch]$AllowFailure) {
    $previousErrorAction = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $output = & winapp @Arguments 2>&1 | Out-String
    $exitCode = $LASTEXITCODE
    $ErrorActionPreference = $previousErrorAction
    if ($exitCode -ne 0 -and -not $AllowFailure) {
        throw "winapp $($Arguments -join ' ') failed:`n$output"
    }
    return $output.Trim()
}

function Wait-AppWindow([int]$ProcessId, [int]$Timeout = 30000) {
    $deadline = [DateTime]::UtcNow.AddMilliseconds($Timeout)
    do {
        $status = Invoke-WinApp @('ui', 'status', '-a', "$ProcessId", '--json') -AllowFailure
        if ($LASTEXITCODE -eq 0 -and $status -match 'Cara') { return }
        Start-Sleep -Milliseconds 200
    } while ([DateTime]::UtcNow -lt $deadline)
    throw "Cara-Chat PID $ProcessId did not expose a UI Automation window."
}

function Wait-Control([int]$ProcessId, [string]$Selector, [int]$Timeout = 20000) {
    [void](Invoke-WinApp @('ui', 'wait-for', $Selector, '-a', "$ProcessId", '--timeout', "$Timeout"))
}

function Wait-Enabled([int]$ProcessId) {
    [void](Invoke-WinApp @(
        'ui', 'wait-for', 'SendButton', '-a', "$ProcessId", '--timeout', '30000',
        '--property', 'IsEnabled', '--value', 'true'
    ))
}

function Send-Chat([int]$ProcessId, [string]$Message, [string]$ExpectedText) {
    Wait-Enabled $ProcessId
    [void](Invoke-WinApp @('ui', 'set-value', 'ChatInput', $Message, '-a', "$ProcessId"))
    [void](Invoke-WinApp @('ui', 'invoke', 'SendButton', '-a', "$ProcessId"))
    Wait-Control $ProcessId $ExpectedText 30000
    Wait-Enabled $ProcessId
}

function Get-SandboxThreads {
    # The leading comma stops PowerShell unrolling a one-element array on return.
    # Without it a single thread comes back as a bare PSCustomObject, whose .Count
    # is empty under Windows PowerShell 5.1 — so every "exactly one thread"
    # assertion below failed on precisely the case it was written to check.
    $payload = Invoke-RestMethod -Uri "$baseUrl/api/threads" -TimeoutSec 10
    return ,@($payload.threads)
}

function Start-HiddenProcess([string]$FileName, [string[]]$Arguments,
                             [hashtable]$Environment = @{}) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $FileName
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.Arguments = (($Arguments | ForEach-Object {
        '"' + ([string]$_).Replace('"', '\"') + '"'
    }) -join ' ')
    foreach ($entry in $Environment.GetEnumerator()) {
        $start.EnvironmentVariables[$entry.Key] = [string]$entry.Value
    }
    return [Diagnostics.Process]::Start($start)
}

try {
    if ([string]::IsNullOrWhiteSpace($WslDistribution)) {
        $rawDistributions = ((& wsl.exe --list --quiet | Out-String) -replace "`0", '')
        $WslDistribution = @(($rawDistributions -split "`r?`n") |
            ForEach-Object { ([string]$_).Trim() } | Where-Object { $_ })[0]
    }
    Assert-True (-not [string]::IsNullOrWhiteSpace($WslDistribution)) `
        'No WSL distribution is installed.'
    $winapp = Get-Command winapp -ErrorAction SilentlyContinue
    if (-not $winapp) {
        winget install --id Microsoft.WinAppCli --exact --scope user --silent `
            --accept-package-agreements --accept-source-agreements
        $env:Path = [Environment]::GetEnvironmentVariable('Path', 'User') + ';' +
            [Environment]::GetEnvironmentVariable('Path', 'Machine')
        $winapp = Get-Command winapp -ErrorAction Stop
    }

    New-Item -ItemType Directory -Path $tempRoot, $appOutput -Force | Out-Null

    Write-Host '[1/8] Building isolated Release UI artifact...'
    & dotnet publish (Join-Path $repoRoot 'CaraChat.csproj') -c Release -r win-x64 `
        -p:Platform=x64 --self-contained false -o $appOutput
    if ($LASTEXITCODE -ne 0) { throw 'Cara-Chat Release publish failed.' }

    Write-Host '[2/8] Starting disposable Career Agent sandbox...'
    # The port is dedicated to this harness. Clear a stale prior harness listener
    # before launch; the production port (8770) is never addressed.
    & wsl.exe -d $WslDistribution -e bash -lc `
        "fuser -k ${SandboxPort}/tcp >/dev/null 2>&1 || true"
    $backendCommand = @"
set -e
mkdir -p '$linuxRoot'
cd /mnt/c/projects/career-agent
export CAREER_SQLITE_PATH='$linuxDb'
export CAREER_DATABASE_URL=''
export ARCHIVE_ENABLED=0
export VOICE_ENABLED=0
export EMBEDDING_PROVIDER=hash
export OLLAMA_BASE_URL='http://127.0.0.1:1'
export LLM_TIMEOUT_SEC=1
export LOG_FILE='$linuxRoot/career.log'
./.venv/bin/python -m careeragent.cli init-db >/dev/null
./.venv/bin/python -m tests.support.seed_ui_sandbox >/dev/null
echo \`\$\$ > '$linuxPidFile'
exec ./.venv/bin/uvicorn tests.support.ui_sandbox_app:app --host 127.0.0.1 --port $SandboxPort
"@
    [IO.File]::WriteAllText(
        $backendScript, $backendCommand, [Text.UTF8Encoding]::new($false))
    $backendProcess = Start-Process -FilePath 'wsl.exe' -ArgumentList (
        "-d $WslDistribution -e bash $linuxBackendScript") `
        -PassThru -WindowStyle Hidden
    $healthy = $false
    for ($attempt = 0; $attempt -lt 60; $attempt++) {
        $healthJson = & curl.exe --silent --max-time 1 "$baseUrl/api/health"
        if ($LASTEXITCODE -eq 0 -and $healthJson) {
            try {
                $health = $healthJson | ConvertFrom-Json
                if ($health.ok -and $health.app -eq 'career-agent') {
                    $healthy = $true
                    break
                }
            } catch { }
        }
        Start-Sleep -Milliseconds 250
    }
    Assert-True $healthy 'The isolated Career Agent sandbox did not become healthy.'

    Write-Host '[3/8] Launching separate Cara-Chat test process...'
    $appProcess = Start-HiddenProcess (Join-Path $appOutput 'CaraChat.exe') @() @{
        CARA_API_URL = $baseUrl
        CARA_TEST_MODE = '1'
    }
    Wait-AppWindow $appProcess.Id
    Wait-Control $appProcess.Id 'BackendStatusText' 30000
    Wait-Control $appProcess.Id 'career data ready' 30000

    Write-Host '[4/8] Checking semantic controls and voice-disabled state...'
    foreach ($control in @(
        'NewChatButton', 'ChatInput', 'SendButton', 'VoiceToggle',
        'QuickPromptStrongestMatches', 'QuickPromptRemoteRoles',
        'QuickPromptApplicationPipeline', 'QuickPromptEvidenceGaps',
        'QuickPromptPreferences'
    )) { Wait-Control $appProcess.Id $control }
    $voice = Invoke-WinApp @('ui', 'get-property', 'VoiceToggle', '-a', "$($appProcess.Id)", '--json')
    $voiceProperties = $voice | ConvertFrom-Json
    Assert-True ([string]$voiceProperties.properties.IsEnabled -eq 'False') `
        "Voice toggle should be disabled when the sandbox reports no voice provider. UIA: $voice"

    Write-Host '[5/8] Running conversational and thread-continuity checks...'
    Send-Chat $appProcess.Id 'Hi' "I'm Cara"
    $firstThreads = Get-SandboxThreads
    Assert-True ($firstThreads.Count -eq 1) 'The first message should create one server thread.'
    $firstThreadId = [string]$firstThreads[0].thread_id
    Send-Chat $appProcess.Id 'say hi again' 'Hi again.'
    $continuedThreads = Get-SandboxThreads
    Assert-True ($continuedThreads.Count -eq 1) 'A follow-up must remain in the same server thread.'
    Assert-True ([string]$continuedThreads[0].thread_id -eq $firstThreadId) `
        'The follow-up changed server threads.'

    Write-Host '[6/8] Checking quick prompts, assistant text, and structured job cards...'
    [void](Invoke-WinApp @('ui', 'invoke', 'QuickPromptPreferences', '-a', "$($appProcess.Id)"))
    Wait-Control $appProcess.Id 'What you are looking for' 30000
    Wait-Enabled $appProcess.Id
    [void](Invoke-WinApp @('ui', 'invoke', 'QuickPromptRemoteRoles', '-a', "$($appProcess.Id)"))
    Wait-Control $appProcess.Id 'Senior Technical Account Manager' 30000
    Wait-Control $appProcess.Id 'JobResultsList'
    Wait-Enabled $appProcess.Id

    Write-Host '[7/8] Checking confirmation rendering and authorized save...'
    Send-Chat $appProcess.Id 'Only show me remote jobs from now on.' `
        "Change your saved search so you only want remote roles"
    Wait-Control $appProcess.Id 'ConfirmationPanel'
    Wait-Control $appProcess.Id 'ConfirmChangeButton'
    [void](Invoke-WinApp @('ui', 'invoke', 'ConfirmChangeButton', '-a', "$($appProcess.Id)"))
    Wait-Control $appProcess.Id 'From now on you only want remote roles' 30000
    Wait-Enabled $appProcess.Id

    Write-Host '[8/8] Checking New Chat isolation...'
    $beforeNewChat = Get-SandboxThreads
    [void](Invoke-WinApp @('ui', 'invoke', 'NewChatButton', '-a', "$($appProcess.Id)"))
    Wait-Control $appProcess.Id 'New chat'
    Send-Chat $appProcess.Id 'Hi' "I'm Cara"
    $afterNewChat = Get-SandboxThreads
    Assert-True ($afterNewChat.Count -eq ($beforeNewChat.Count + 1)) `
        'New Chat did not create a distinct server thread.'
    $newestThreadId = [string]$afterNewChat[0].thread_id
    Assert-True ($newestThreadId -ne $firstThreadId) `
        'New Chat reused the previous server thread id.'

    # New Chat isolates conversational intent, not Career Agent's database.
    Send-Chat $appProcess.Id 'What do you know about me?' 'No resume imported yet'
    Send-Chat $appProcess.Id 'What evidence do I have on record?' 'Nothing on record supports that yet'
    Send-Chat $appProcess.Id 'What are my current preferences?' 'only want remote roles'
    Send-Chat $appProcess.Id 'What jobs should I work on next?' `
        'Senior Technical Account Manager'
    # Both this and "What do you know about me?" are answered from the same
    # profile action, so the two replies are identical and no phrase on screen
    # identifies the second one. Wait for the message itself to land, and for the
    # composer to free up again — which is what "the turn completed" means here.
    Send-Chat $appProcess.Id 'Show me my current application pipeline.' `
        'Show me my current application pipeline.'

    Write-Host "PASS: Cara-Chat UI Automation completed against $baseUrl without input injection."
}
catch {
    $failed = $true
    $failureMessage = "$($_.Exception.Message)`n$($_.ScriptStackTrace)"
    New-Item -ItemType Directory -Path $resultRoot -Force | Out-Null
    if ($appProcess -and -not $appProcess.HasExited) {
        $screenshot = Join-Path $resultRoot "failure-$runId.png"
        [void](Invoke-WinApp @(
            'ui', 'screenshot', '-a', "$($appProcess.Id)", '-o', $screenshot
        ) -AllowFailure)
        Write-Warning "Failure screenshot: $screenshot"
    }
    Write-Host "FAIL: $failureMessage" -ForegroundColor Red
}
finally {
    if ($appProcess -and -not $appProcess.HasExited) {
        $appProcess.Kill()
        [void]$appProcess.WaitForExit(5000)
    }
    if (-not [string]::IsNullOrWhiteSpace($WslDistribution)) {
        & wsl.exe -d $WslDistribution -e bash -lc `
            "if [ -f '$linuxPidFile' ]; then xargs -r kill < '$linuxPidFile' 2>/dev/null || true; fi; fuser -k ${SandboxPort}/tcp >/dev/null 2>&1 || true; rm -rf '$linuxRoot'" `
            2>$null
    }
    if ($backendProcess -and -not $backendProcess.HasExited) {
        $backendProcess.Kill()
        [void]$backendProcess.WaitForExit(5000)
    }
    $resolvedTemp = [IO.Path]::GetFullPath($tempRoot)
    $expectedPrefix = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '.tmp'))
    if (-not $KeepArtifacts -and $resolvedTemp.StartsWith($expectedPrefix,
            [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolvedTemp -Recurse -Force -ErrorAction SilentlyContinue
    }
}

if ($failed) { exit 1 }
