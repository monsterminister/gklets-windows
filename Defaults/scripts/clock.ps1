# ─────────────────────────────────────────────────────────────────────────────
#  Clock, date and weather in one Gklet – one item per line, each line styled
#  via "lineStyles" in config.json. Date names follow the language of Windows.
#
#  Customize: remove the leading "# " of a variant to enable it (and comment out
#  the line above it).
# ─────────────────────────────────────────────────────────────────────────────

$timeFormat = 'HH:mm'                    # 24-hour clock
# $timeFormat = 'HH:mm:ss'               # variant: with seconds (set "interval" to 1)
# $timeFormat = 'h:mm tt'                # variant: 12-hour clock with AM/PM

$dateFormat = ''                         # automatic, matching the language
# $dateFormat = 'dddd, d. MMMM yyyy'     # variant: "Freitag, 4. Dezember 2026"
# $dateFormat = 'dddd, MMMM d, yyyy'     # variant: "Friday, December 4, 2026"
# $dateFormat = 'd.MM.yyyy'              # variant: numeric

$showWeather = $true                     # weather below the date (see weather.ps1)
# $showWeather = $false                  # variant: clock and date only

# ─────────────────────────────────────────────────────────────────────────────

if (-not $dateFormat) {
    $dateFormat = switch ((Get-Culture).TwoLetterISOLanguageName) {
        'de'    { 'dddd, d. MMMM yyyy' }   # Freitag, 4. Dezember 2026
        'en'    { 'dddd, MMMM d, yyyy' }   # Friday, December 4, 2026
        default { 'dddd d MMMM yyyy' }     # vendredi 4 décembre 2026
    }
}
$now = Get-Date
$now.ToString($timeFormat)
$now.ToString($dateFormat)
if ($showWeather) { & "$PSScriptRoot\weather.ps1" }
