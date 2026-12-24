# ─────────────────────────────────────────────────────────────────────────────
#  The song or video that is playing, from any app that Windows shows in its
#  volume flyout: Spotify, browsers, Media Player, … Prints nothing otherwise.
#  Works with Windows PowerShell ("powershell.exe"), not with PowerShell 7.
# ─────────────────────────────────────────────────────────────────────────────

if ($PSVersionTable.PSVersion.Major -gt 5) { 'now playing needs "powershell.exe"'; return }

Add-Type -AssemblyName System.Runtime.WindowsRuntime
$manager = [Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager, Windows.Media.Control, ContentType = WindowsRuntime]
$properties = [Windows.Media.Control.GlobalSystemMediaTransportControlsSessionMediaProperties, Windows.Media.Control, ContentType = WindowsRuntime]

# waits for the answer of a Windows function that runs in the background
$asTask = [WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
    $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1'
} | Select-Object -First 1
function Wait-For($operation, $type) {
    $task = $asTask.MakeGenericMethod($type).Invoke($null, @($operation))
    if ($task.Wait(3000)) { $task.Result }
}

$session = (Wait-For ($manager::RequestAsync()) $manager).GetCurrentSession()
if ($session -and $session.GetPlaybackInfo().PlaybackStatus -eq 'Playing') {
    $song = Wait-For ($session.TryGetMediaPropertiesAsync()) $properties
    if ($song.Title) { '♪ ' + (($song.Title, $song.Artist | Where-Object { $_ }) -join ' – ') }
}
