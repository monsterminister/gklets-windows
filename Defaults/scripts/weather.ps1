# ─────────────────────────────────────────────────────────────────────────────
#  Weather for Gklets, from wttr.in – no API key needed.
#  Results are cached, so the script can be called every few seconds.
#
#  Customize: remove the leading "# " of a variant to enable it (and comment out
#  the line above it).
# ─────────────────────────────────────────────────────────────────────────────

$location = 'Wien'          # place name (most cities work, e.g. 'Graz', 'Berlin')
# $location = ''            # variant: automatic location by IP address

$cacheMinutes = 15          # fetch new data at most every 15 minutes

$units = 'm'                # metric: °C, km/h
# $units = 'u'              # variant: US units: °F, mph

$language = (Get-Culture).TwoLetterISOLanguageName   # condition text in the language of Windows
# $language = 'en'                                   # variant: always English

# Output lines. wttr.in placeholders: %c icon, %C condition, %t temperature,
# %f feels like, %w wind, %h humidity, %p precipitation, %S sunrise, %s sunset,
# %m moon phase, %l location
$line1 = '%c %t  %C'
$line2 = '💨 %w   💧 %h   🌅 %S   🌇 %s'
# $line1 = '%l: %c %t'                    # variant: compact, with the place name
# $line2 = ''                             # variant: no second line
# $line2 = '🌡 %f   💨 %w   🌙 %m'         # variant: feels like, wind, moon phase

# ─────────────────────────────────────────────────────────────────────────────

$ProgressPreference = 'SilentlyContinue'
$format = if ($line2) { "$line1`n$line2" } else { $line1 }
$sha = [Security.Cryptography.SHA1]::Create()
$key = [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes("$location|$units|$language|$format"))).Replace('-', '')
$cache = Join-Path ([IO.Path]::GetTempPath()) "gklets-weather-$key.txt"

$known = Get-Item -LiteralPath $cache -ErrorAction SilentlyContinue
if ($known -and $known.LastWriteTime -gt (Get-Date).AddMinutes(-$cacheMinutes)) {
    Get-Content -LiteralPath $cache -Encoding UTF8
    return
}

$text = ''
try {
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    $url = 'https://wttr.in/{0}?format={1}&lang={2}&{3}' -f [Uri]::EscapeDataString($location), [Uri]::EscapeDataString($format), $language, $units
    $answer = Invoke-WebRequest -Uri $url -UseBasicParsing -TimeoutSec 6 -UserAgent 'curl'
    $text = [Text.Encoding]::UTF8.GetString($answer.RawContentStream.ToArray()).Trim()
} catch { }

# tidy up: 07:27:34 → 07:27, "↘5km/h" → "↘ 5 km/h"
$text = $text -replace '(\d{2}:\d{2}):\d{2}', '$1' -replace '(\d)(km/h|mph)', '$1 $2' -replace '([↖↗↘↙←→↑↓])(\d)', '$1 $2'

if ($text -and $text -notmatch 'not found|unknown location|sorry|error|<html') {
    Set-Content -LiteralPath $cache -Value $text -Encoding UTF8
    $text
}
elseif ($known) {
    # offline or wttr.in unavailable: show the last known weather and try again in two minutes
    $known.LastWriteTime = (Get-Date).AddMinutes(2 - $cacheMinutes)
    Get-Content -LiteralPath $cache -Encoding UTF8
}
else { '–' }
