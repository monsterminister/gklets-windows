# ─────────────────────────────────────────────────────────────────────────────
#  Month calendar for Gklets.
#
#  Customize: each setting below lists variants. To enable one, remove the
#  leading "# " and comment out the line above it.
#  Optional argument: a date to show another month, e.g. calendar.ps1 2027-04-15
# ─────────────────────────────────────────────────────────────────────────────
param([datetime]$Date = (Get-Date))

$weekStart = 1              # week starts on Monday
# $weekStart = 0            # variant: week starts on Sunday (US style)

$todayStyle = '7'           # today shown inverse (highlighted)
# $todayStyle = '1;31'      # variant: today bold red
# $todayStyle = '1;4'       # variant: today bold and underlined
# $todayStyle = '30;103'    # variant: today black on yellow

$dimWeekend = $true         # weekend dimmed
# $dimWeekend = $false      # variant: weekend not dimmed

$showWeek = $false          # no week numbers
# $showWeek = $true         # variant: show ISO week numbers on the left

$holidaysAT = $false        # no public holidays
# $holidaysAT = $true       # variant: mark Austrian public holidays in red

$culture = Get-Culture      # month and day names in the language of Windows
# $culture = [Globalization.CultureInfo]'en-US'   # variant: always English
# $culture = [Globalization.CultureInfo]'de-AT'   # variant: always German

# ─────────────────────────────────────────────────────────────────────────────

$esc = [char]27
function Style($text, $code) { "$esc[${code}m$text$esc[0m" }

$first = Get-Date -Year $Date.Year -Month $Date.Month -Day 1 -Hour 0 -Minute 0 -Second 0 -Millisecond 0
$days = [DateTime]::DaysInMonth($Date.Year, $Date.Month)

# Austrian public holidays (Easter via the Gauss/Meeus algorithm)
$holidays = @()
if ($holidaysAT) {
    $y = $Date.Year
    $a = $y % 19; $b = [Math]::Floor($y / 100); $c = $y % 100; $d = [Math]::Floor($b / 4); $e = $b % 4
    $f = [Math]::Floor(($b + 8) / 25); $g = [Math]::Floor(($b - $f + 1) / 3); $h = (19 * $a + $b - $d - $g + 15) % 30
    $i = [Math]::Floor($c / 4); $k = $c % 4; $l = (32 + 2 * $e + 2 * $i - $h - $k) % 7
    $m = [Math]::Floor(($a + 11 * $h + 22 * $l) / 451); $n = $h + $l - 7 * $m + 114
    $easter = [datetime]::new($y, [Math]::Floor($n / 31), $n % 31 + 1)
    $holidays = @('01-01', '01-06', '05-01', '08-15', '10-26', '11-01', '12-08', '12-25', '12-26') +
        @(1, 39, 50, 60 | ForEach-Object { $easter.AddDays($_).ToString('MM-dd') })   # Easter Monday, Ascension, Whit Monday, Corpus Christi
}

$indent = if ($showWeek) { '   ' } else { '' }
$title = $first.ToString('MMMM yyyy', $culture)
(' ' * [Math]::Max(0, [Math]::Floor((20 + $indent.Length - $title.Length) / 2))) + $title

$names = foreach ($i in 0..6) {
    $weekday = ($weekStart + $i) % 7
    $name = $culture.DateTimeFormat.AbbreviatedDayNames[$weekday].PadRight(2).Substring(0, 2)
    $name = $name.Substring(0, 1).ToUpper($culture) + $name.Substring(1)
    if ($dimWeekend -and $weekday -in 0, 6) { Style $name 2 } else { $name }
}
$indent + ($names -join ' ')

$offset = ([int]$first.DayOfWeek - $weekStart + 7) % 7
for ($day = 1 - $offset; $day -le $days; $day += 7) {
    $cells = foreach ($i in $day..($day + 6)) {
        if ($i -lt 1) { '  '; continue }
        if ($i -gt $days) { continue }
        $this = $first.AddDays($i - 1)
        $cell = '{0,2}' -f $i
        if ($i -eq $Date.Day) { Style $cell $todayStyle }
        elseif ($this.ToString('MM-dd') -in $holidays) { Style $cell 31 }
        elseif ($dimWeekend -and [int]$this.DayOfWeek -in 0, 6) { Style $cell 2 }
        else { $cell }
    }
    $line = $cells -join ' '
    if ($showWeek) {
        # the Thursday of a week decides which ISO week it is
        $monday = $first.AddDays($day - 1 + (1 - $weekStart))
        $week = [Math]::Floor(($monday.AddDays(3).DayOfYear - 1) / 7) + 1
        $line = (Style ('{0,2}' -f $week) 2) + ' ' + $line
    }
    $line
}
