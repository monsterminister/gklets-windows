# ─────────────────────────────────────────────────────────────────────────────
#  System info for Gklets – works on any PC, with or without Wi-Fi/battery.
#
#  Customize: lines starting with "# " below a "Variants" heading are
#  ready-made alternatives. Remove the leading "# " to enable one; put "# "
#  in front of a line to hide it.
#  Colors: $esc[1;31m = bold red, $esc[2m = dim, $esc[0m = reset.
# ─────────────────────────────────────────────────────────────────────────────

$ProgressPreference = 'SilentlyContinue'
$esc = [char]27
$os = Get-CimInstance Win32_OperatingSystem
$windows = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'

# ── Machine ──────────────────────────────────────────────────────────────────
" Machine : $env:COMPUTERNAME"
"Platform : $((Get-ItemProperty 'HKLM:\HARDWARE\DESCRIPTION\System\CentralProcessor\0').ProcessorNameString.Trim())"
"      OS : $($os.Caption -replace '^Microsoft ') $($windows.DisplayVersion) (Build $($os.BuildNumber).$($windows.UBR))"
"    User : $env:USERNAME"
#  Variants:
# "   Model : $((Get-CimInstance Win32_ComputerSystem).Model)"
# "  Serial : $((Get-CimInstance Win32_BIOS).SerialNumber)"
# "  Domain : $env:USERDOMAIN"

''

# ── Network ──────────────────────────────────────────────────────────────────
function Address($card) {
    ($card.GetIPProperties().UnicastAddresses | Where-Object { $_.Address.AddressFamily -eq 'InterNetwork' } | Select-Object -First 1).Address
}
$cards = [Net.NetworkInformation.NetworkInterface]::GetAllNetworkInterfaces()
$wifi = $cards | Where-Object { $_.NetworkInterfaceType -eq 'Wireless80211' -and $_.Description -notmatch 'Virtual' } | Sort-Object OperationalStatus | Select-Object -First 1
if (-not $wifi) { ' Wifi IP : none' }
elseif ($wifi.OperationalStatus -eq 'Up') { " Wifi IP : $(Address $wifi)" }
else { ' Wifi IP : INACTIVE' }

# LAN: every other connection that leads to a router
foreach ($card in $cards) {
    if ($card.OperationalStatus -ne 'Up' -or $card.NetworkInterfaceType -eq 'Wireless80211') { continue }
    if ($card.GetIPProperties().GatewayAddresses | Where-Object { $_.Address.ToString() -ne '0.0.0.0' }) { "  LAN IP : $(Address $card) ($($card.Name))" }
}

# External IP (https, with timeout) – queries api.ipify.org on every run
$external = try {
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    Invoke-RestMethod https://api.ipify.org -TimeoutSec 5
} catch { 'OFFLINE' }
" Ext. IP : $external"
#  Variants:
# " Gateway : $(($cards.GetIPProperties().GatewayAddresses.Address | Select-Object -First 1))"
# "     DNS : $(($cards | Where-Object OperationalStatus -eq 'Up' | ForEach-Object { $_.GetIPProperties().DnsAddresses } | Select-Object -First 1))"

''

# ── Resources ────────────────────────────────────────────────────────────────
$total = $os.TotalVisibleMemorySize / 1MB
$free = $os.FreePhysicalMemory / 1MB
'     RAM : {0:n0} GB total, {1:n1} GB ({2:p0}) used' -f $total, ($total - $free), (($total - $free) / $total)

$drive = New-Object IO.DriveInfo $env:SystemDrive
'     SSD : {0:n0} GB total, {1:n0} GB ({2:p0}) used' -f ($drive.TotalSize / 1GB), (($drive.TotalSize - $drive.TotalFreeSpace) / 1GB), (1 - $drive.TotalFreeSpace / $drive.TotalSize)
#  Variant: free space instead of used
# '     SSD : {0:n0} GB free of {1:n0} GB' -f ($drive.TotalFreeSpace / 1GB), ($drive.TotalSize / 1GB)

# Battery – only if present, bold red below 20 %
$battery = Get-CimInstance Win32_Battery -ErrorAction SilentlyContinue | Select-Object -First 1
if ($battery) {
    $text = "$($battery.EstimatedChargeRemaining)%; " + $(if ($battery.BatteryStatus -eq 1) { 'discharging' } else { 'plugged in' })
    if ($battery.EstimatedChargeRemaining -lt 20) { $text = "$esc[1;31m$text$esc[0m" }
    " Battery : $text"
}

# CPU load – left out if the performance counters of this PC do not work
$cpu = Get-CimInstance Win32_PerfFormattedData_PerfOS_Processor -Filter "Name='_Total'" -ErrorAction SilentlyContinue
if ($cpu) { "    Load : $($cpu.PercentProcessorTime)% on $env:NUMBER_OF_PROCESSORS cores" }
#  Variants:
# "   Procs : $(@(Get-Process).Count) processes"

''

# ── Uptime ───────────────────────────────────────────────────────────────────
$up = (Get-Date) - $os.LastBootUpTime
$text = if ($up.Days -gt 0) { "$($up.Days) days, $($up.Hours) hours" } else { "$($up.Hours) hours" }
"    Boot : $($os.LastBootUpTime.ToString('dd.MM.yyyy, HH:mm')) ($text)"
