# Runs the commands of all Gklets in one PowerShell process instead of starting a new one every time.
# Talks to Gklets.exe over a named pipe ($PipeName is set by the caller), one line per message:
#   request   id <tab> timeout in ms <tab> command (base64)
#   answer    id <tab> ok | timeout | recycle <tab> output (base64)
$maxParallel = 4
$utf8 = New-Object Text.UTF8Encoding $false
# [Console]::OutputEncoding stays as it is: programs such as ping then behave like in a normal PowerShell window.

$pipe = New-Object IO.Pipes.NamedPipeClientStream '.', $PipeName, 'InOut', 'Asynchronous'
$pipe.Connect(10000)
$reader = New-Object IO.StreamReader $pipe, $utf8
$writer = New-Object IO.StreamWriter $pipe, $utf8
$writer.AutoFlush = $true

$session = [Management.Automation.Runspaces.InitialSessionState]::CreateDefault2()
$idle    = New-Object Collections.Stack
$queue   = New-Object Collections.Queue
$running = New-Object Collections.ArrayList
$clock   = [Diagnostics.Stopwatch]::StartNew()

# *>&1 also catches errors and Write-Host, in the order they appear; errors are reduced to their message
$plainErrors = '& { process { if ($_ -is [Management.Automation.ErrorRecord]) { $_.ToString() } else { $_ } } }'

function Reply($job, $status, $text) {
    $writer.WriteLine("$($job.Id)`t$status`t" + [Convert]::ToBase64String($utf8.GetBytes([string]$text)))
}

function Begin($job) {
    if ($idle.Count) { $space = $idle.Pop() }
    else { $space = [Management.Automation.Runspaces.RunspaceFactory]::CreateRunspace($session); $space.Open() }
    $job.Shell = [PowerShell]::Create()
    $job.Shell.Runspace = $space
    [void]$job.Shell.AddScript("Set-Location -LiteralPath `$HOME`n& {`n$($job.Command)`n} *>&1 | $plainErrors | Out-String -Width 500 -Stream")
    $job.Deadline = $clock.ElapsedMilliseconds + $job.Timeout
    # collected line by line, so that a command ending with "exit" keeps its output
    $job.Output = New-Object Management.Automation.PSDataCollection[psobject]
    $none = New-Object Management.Automation.PSDataCollection[psobject]
    $none.Complete()
    $job.Result = $job.Shell.BeginInvoke($none, $job.Output)
    [void]$running.Add($job)
}

function Complete($job) {
    $running.Remove($job)
    $problem = $null
    try { [void]$job.Shell.EndInvoke($job.Result) } catch { $problem = $_.Exception.GetBaseException().Message }
    if (-not $job.Stopping) { Reply $job 'ok' ((@($job.Output) + $problem) -join "`n") }
    $space = $job.Shell.Runspace
    $job.Shell.Dispose()
    # forget the variables of this command, keep the loaded modules
    try { $space.ResetRunspaceState(); $idle.Push($space) } catch { $space.Dispose() }
}

$read = $reader.ReadLineAsync()
while ($true) {
    while ($queue.Count -and $running.Count -lt $maxParallel) { Begin $queue.Dequeue() }

    # sleep until a request arrives, a command finishes or the next timeout is due
    $wait = -1
    $handles = New-Object Collections.ArrayList
    [void]$handles.Add($read.AsyncWaitHandle)
    foreach ($job in $running) {
        [void]$handles.Add($job.Result.AsyncWaitHandle)
        $left = [int][Math]::Max(0, $job.Deadline - $clock.ElapsedMilliseconds)
        if ($wait -lt 0 -or $left -lt $wait) { $wait = $left }
    }
    [void][Threading.WaitHandle]::WaitAny([Threading.WaitHandle[]]$handles.ToArray(), $wait)

    if ($read.IsCompleted) {
        $line = if ($read.IsFaulted) { $null } else { $read.Result }
        if ($null -eq $line) { [Environment]::Exit(0) }   # Gklets.exe is gone
        $part = $line.Split("`t")
        $queue.Enqueue(@{ Id = $part[0]; Timeout = [int]$part[1]; Stopping = $false
                          Command = $utf8.GetString([Convert]::FromBase64String($part[2])) })
        $read = $reader.ReadLineAsync()
    }
    foreach ($job in @($running)) {
        if ($job.Result.IsCompleted) { Complete $job }
        elseif ($clock.ElapsedMilliseconds -ge $job.Deadline) {
            if (-not $job.Stopping) {
                $job.Stopping = $true
                $job.Deadline += 3000
                Reply $job 'timeout' ''
                [void]$job.Shell.BeginStop($null, $null)
            }
            else {
                # cannot be stopped: ask Gklets.exe to end this process and start a fresh one
                $job.Deadline = $clock.ElapsedMilliseconds + 60000
                Reply $job 'recycle' ''
            }
        }
    }
}
