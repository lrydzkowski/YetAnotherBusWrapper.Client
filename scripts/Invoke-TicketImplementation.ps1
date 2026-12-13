#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $Feature,

    [string] $RepositoryRoot = (Split-Path -Parent $PSScriptRoot),

    [string] $LogDirectory = (Join-Path $RepositoryRoot 'loop-logs'),

    [string] $Model,

    [ValidateRange(1, [int]::MaxValue)]
    [int] $MaxTickets = [int]::MaxValue,

    [switch] $DryRun
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$script:DoneStatus = 'done'
$script:ReadyStatus = 'ready-for-agent'

function Get-IssuesDirectory {
    param(
        [Parameter(Mandatory)] [string] $RepositoryRoot,
        [Parameter(Mandatory)] [string] $Feature
    )

    $issuesDirectory = Join-Path $RepositoryRoot ".scratch/$Feature/issues"
    if (-not (Test-Path -LiteralPath $issuesDirectory -PathType Container)) {
        throw "Issues directory not found: $issuesDirectory"
    }

    return (Resolve-Path -LiteralPath $issuesDirectory).Path
}

function Read-Ticket {
    param([Parameter(Mandatory)] [System.IO.FileInfo] $File)

    $content = Get-Content -LiteralPath $File.FullName -Raw

    $headingMatch = [regex]::Match($content, '(?m)^#\s+(?<number>\d{2}):\s+(?<title>.+?)\s*$')
    if (-not $headingMatch.Success) {
        throw "Ticket '$($File.FullName)' has no '# NN: Title' heading."
    }

    $statusMatch = [regex]::Match($content, '(?m)^\*\*Status:\*\*\s*(?<status>\S+)')
    if (-not $statusMatch.Success) {
        throw "Ticket '$($File.FullName)' has no '**Status:**' line."
    }

    $blockedByMatch = [regex]::Match($content, '(?s)\*\*Blocked by:\*\*(?<blockers>.*?)\*\*Status:\*\*')
    if (-not $blockedByMatch.Success) {
        throw "Ticket '$($File.FullName)' has no '**Blocked by:**' line before its '**Status:**' line."
    }

    $blockedBy = @(
        [regex]::Matches($blockedByMatch.Groups['blockers'].Value, '\b\d{2}\b') |
            ForEach-Object { $_.Value } |
            Select-Object -Unique
    )

    return [pscustomobject]@{
        Number    = $headingMatch.Groups['number'].Value
        Title     = $headingMatch.Groups['title'].Value
        Path      = $File.FullName
        FileName  = $File.Name
        BlockedBy = $blockedBy
        Status    = $statusMatch.Groups['status'].Value
    }
}

function Assert-BlockersExist {
    param([Parameter(Mandatory)] [object[]] $Tickets)

    $knownNumbers = @($Tickets | ForEach-Object { $_.Number })
    foreach ($ticket in $Tickets) {
        $unknownBlockers = @($ticket.BlockedBy | Where-Object { $_ -notin $knownNumbers })
        if ($unknownBlockers.Count -gt 0) {
            throw "Ticket '$($ticket.Path)' is blocked by unknown ticket(s): $($unknownBlockers -join ', ')."
        }
    }
}

function Get-Tickets {
    param([Parameter(Mandatory)] [string] $IssuesDirectory)

    $files = @(Get-ChildItem -LiteralPath $IssuesDirectory -Filter '*.md' -File | Sort-Object Name)
    if ($files.Count -eq 0) {
        throw "No ticket files found in $IssuesDirectory"
    }

    $tickets = @($files | ForEach-Object { Read-Ticket -File $_ })
    Assert-BlockersExist -Tickets $tickets

    return $tickets
}

function Get-NextTicket {
    param(
        [Parameter(Mandatory)] [object[]] $Tickets,
        [Parameter(Mandatory)] [AllowEmptyCollection()] [System.Collections.Generic.HashSet[string]] $ExcludedNumbers
    )

    $doneNumbers = @($Tickets | Where-Object { $_.Status -eq $script:DoneStatus } | ForEach-Object { $_.Number })

    return $Tickets |
        Where-Object { $_.Status -eq $script:ReadyStatus } |
        Where-Object { -not $ExcludedNumbers.Contains($_.Number) } |
        Where-Object { @($_.BlockedBy | Where-Object { $_ -notin $doneNumbers }).Count -eq 0 } |
        Sort-Object Number |
        Select-Object -First 1
}

function Write-PlannedOrder {
    param([Parameter(Mandatory)] [object[]] $Tickets)

    $simulated = @($Tickets | ForEach-Object { $_.PSObject.Copy() })
    $planned = [System.Collections.Generic.HashSet[string]]::new()
    $position = 0

    while ($true) {
        $next = Get-NextTicket -Tickets $simulated -ExcludedNumbers $planned
        if ($null -eq $next) {
            break
        }

        $position++
        $blockers = if ($next.BlockedBy.Count -gt 0) { $next.BlockedBy -join ', ' } else { 'none' }
        Write-Host ("{0,3}. {1}: {2} (blocked by: {3})" -f $position, $next.Number, $next.Title, $blockers)
        $next.Status = $script:DoneStatus
        [void] $planned.Add($next.Number)
    }

    $unreachable = @($Tickets | Where-Object { $_.Status -ne $script:DoneStatus -and -not $planned.Contains($_.Number) })
    foreach ($ticket in $unreachable) {
        Write-Host ("  not planned: {0}: {1} (status: {2})" -f $ticket.Number, $ticket.Title, $ticket.Status)
    }
}

function New-TicketPrompt {
    param(
        [Parameter(Mandatory)] [string] $Feature,
        [Parameter(Mandatory)] [object] $Ticket
    )

    return @"
/mattpocock-skills:implement .scratch/$Feature/issues/$($Ticket.FileName)

Additional rules for this unattended run:
- Do not run any git command that modifies the repository; skip the commit step. Leave changes in the working tree.
- Do not ask questions; no human is available. Make reasonable decisions and record them under a '## Comments' heading at the bottom of the ticket file.
- When every acceptance criterion is met and build, tests and code review pass, tick the acceptance criteria checkboxes and change the status line to '**Status:** $($script:DoneStatus)'.
- If you cannot finish (missing access, failing checks, unclear requirements), change the status line to '**Status:** ready-for-human' and explain why under '## Comments'.
"@
}

function Invoke-Ticket {
    param(
        [Parameter(Mandatory)] [string] $RepositoryRoot,
        [Parameter(Mandatory)] [string] $Feature,
        [Parameter(Mandatory)] [object] $Ticket,
        [Parameter(Mandatory)] [string] $LogPath,
        [string] $Model
    )

    $arguments = @(
        '-p', (New-TicketPrompt -Feature $Feature -Ticket $Ticket),
        '--dangerously-skip-permissions',
        '--output-format', 'text'
    )
    if ($Model) {
        $arguments += @('--model', $Model)
    }

    Write-Host "==> $($Ticket.Number): $($Ticket.Title)"
    Write-Host "    log: $LogPath"

    Push-Location -LiteralPath $RepositoryRoot
    try {
        & claude @arguments 2>&1 | Tee-Object -FilePath $LogPath | Out-Host
        return $LASTEXITCODE
    }
    finally {
        Pop-Location
    }
}

function Get-TicketOutcome {
    param(
        [Parameter(Mandatory)] [object] $Ticket,
        [Parameter(Mandatory)] [int] $ExitCode,
        [Parameter(Mandatory)] [string] $LogPath
    )

    $status = (Read-Ticket -File (Get-Item -LiteralPath $Ticket.Path)).Status
    $succeeded = $ExitCode -eq 0 -and $status -eq $script:DoneStatus

    return [pscustomobject]@{
        Number    = $Ticket.Number
        Title     = $Ticket.Title
        Status    = $status
        ExitCode  = $ExitCode
        LogPath   = $LogPath
        Succeeded = $succeeded
    }
}

function Invoke-TicketLoop {
    param(
        [Parameter(Mandatory)] [string] $RepositoryRoot,
        [Parameter(Mandatory)] [string] $Feature,
        [Parameter(Mandatory)] [string] $IssuesDirectory,
        [Parameter(Mandatory)] [string] $LogDirectory,
        [Parameter(Mandatory)] [int] $MaxTickets,
        [string] $Model
    )

    $attempted = [System.Collections.Generic.HashSet[string]]::new()
    $outcomes = [System.Collections.Generic.List[object]]::new()

    while ($outcomes.Count -lt $MaxTickets) {
        $ticket = Get-NextTicket -Tickets (Get-Tickets -IssuesDirectory $IssuesDirectory) -ExcludedNumbers $attempted
        if ($null -eq $ticket) {
            break
        }

        [void] $attempted.Add($ticket.Number)
        $logPath = Join-Path $LogDirectory ([System.IO.Path]::ChangeExtension($ticket.FileName, '.log'))
        $exitCode = Invoke-Ticket -RepositoryRoot $RepositoryRoot -Feature $Feature -Ticket $ticket -LogPath $logPath -Model $Model
        $outcome = Get-TicketOutcome -Ticket $ticket -ExitCode $exitCode -LogPath $logPath
        $outcomes.Add($outcome)

        if (-not $outcome.Succeeded) {
            Write-Warning "Ticket $($ticket.Number) ended with status '$($outcome.Status)' and exit code $exitCode. Tickets that depend on it will be skipped."
        }
    }

    return $outcomes
}

function Write-Summary {
    param(
        [Parameter(Mandatory)] [AllowEmptyCollection()] [object[]] $Outcomes,
        [Parameter(Mandatory)] [object[]] $Tickets
    )

    Write-Host ''
    Write-Host 'Summary'
    foreach ($outcome in $Outcomes) {
        $result = if ($outcome.Succeeded) { 'done' } else { 'FAILED' }
        Write-Host ("  {0} {1}: {2} (status: {3}, exit code: {4}, log: {5})" -f $result, $outcome.Number, $outcome.Title, $outcome.Status, $outcome.ExitCode, $outcome.LogPath)
    }

    $attemptedNumbers = @($Outcomes | ForEach-Object { $_.Number })
    $remaining = @($Tickets | Where-Object { $_.Status -ne $script:DoneStatus -and $_.Number -notin $attemptedNumbers })
    foreach ($ticket in $remaining) {
        Write-Host ("  not done {0}: {1} (status: {2})" -f $ticket.Number, $ticket.Title, $ticket.Status)
    }
}

$issuesDirectory = Get-IssuesDirectory -RepositoryRoot $RepositoryRoot -Feature $Feature

if ($DryRun) {
    Write-PlannedOrder -Tickets (Get-Tickets -IssuesDirectory $issuesDirectory)
    return
}

if (-not (Get-Command claude -ErrorAction SilentlyContinue)) {
    throw "The 'claude' CLI was not found on PATH."
}

New-Item -ItemType Directory -Force -Path $LogDirectory | Out-Null

$outcomes = @(Invoke-TicketLoop -RepositoryRoot $RepositoryRoot -Feature $Feature -IssuesDirectory $issuesDirectory -LogDirectory $LogDirectory -MaxTickets $MaxTickets -Model $Model)
$finalTickets = Get-Tickets -IssuesDirectory $issuesDirectory
Write-Summary -Outcomes $outcomes -Tickets $finalTickets

$allDone = @($finalTickets | Where-Object { $_.Status -ne $script:DoneStatus }).Count -eq 0
exit ($allDone ? 0 : 1)
