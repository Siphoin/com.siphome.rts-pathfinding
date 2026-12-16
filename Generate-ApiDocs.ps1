param(
    [string]$RuntimeDir = "Runtime",
    [string]$OutputFile = "docs/API_REFERENCE.md"
)

$ErrorActionPreference = "Stop"

function Clean-XmlText([string]$raw) {
    if ([string]::IsNullOrWhiteSpace($raw)) { return "" }
    $t = $raw -replace '<see\s+cref="([^"]+)"\s*/>', '`$1`'
    $t = $t -replace '<paramref\s+name="([^"]+)"\s*/>', '`$1`'
    $t = $t -replace '<[^>]+>', ''
    $t = ($t -replace '\s+', ' ').Trim()
    return $t
}

$outDir = Split-Path -Parent $OutputFile
if ($outDir -and -not (Test-Path $outDir)) {
    New-Item -ItemType Directory -Path $outDir -Force | Out-Null
}

$sb = [System.Text.StringBuilder]::new()
[void]$sb.AppendLine("# API Reference — `com.siphome.rts-pathfinding`")
[void]$sb.AppendLine("")
[void]$sb.AppendLine("_Auto-generated from XML documentation comments in `Runtime/`._")
[void]$sb.AppendLine("")

$files = Get-ChildItem -Path $RuntimeDir -Recurse -Filter "*.cs" | Sort-Object FullName

foreach ($file in $files) {
    $lines = Get-Content -Path $file.FullName -Encoding UTF8
    $xmlBuffer = [System.Collections.Generic.List[string]]::new()
    $namespace = ""
    $entries = [System.Collections.Generic.List[string]]::new()

    for ($i = 0; $i -lt $lines.Count; $i++) {
        $trimmed = $lines[$i].Trim()

        if ($trimmed -match '^namespace\s+([\w\.]+)') {
            $namespace = $Matches[1]
            $xmlBuffer.Clear()
            continue
        }

        if ($trimmed.StartsWith("///")) {
            $xmlBuffer.Add($trimmed.Substring(3).Trim())
            continue
        }

        if ($trimmed.StartsWith("[")) {
            continue
        }

        if ($trimmed -match '^public\s+') {
            $sig = $trimmed
            while ($sig -notmatch '[\{;]|=>' -and ($i + 1) -lt $lines.Count) {
                $i++
                $sig += " " + $lines[$i].Trim()
            }

            $sig = ($sig -replace '\s*[\{;].*$', '' -replace '\s*=>.*$', '' -replace '\s+', ' ').Trim()
            $xmlJoined = ($xmlBuffer -join " ")
            $summary = ""
            if ($xmlJoined -match '<summary>(.*?)</summary>') {
                $summary = Clean-XmlText $Matches[1]
            }
            elseif ($xmlJoined -match '<inheritdoc') {
                $summary = "_(inherits interface documentation)_"
            }

            if ($sig -match '\b(class|struct|interface|enum)\s+') {
                $entries.Add("### ``$sig``")
                if ($summary) { $entries.Add($summary) }
                $entries.Add("")
            }
            else {
                if ($summary) {
                    $entries.Add("- ``$sig`` — $summary")
                }
                else {
                    $entries.Add("- ``$sig``")
                }
            }

            $xmlBuffer.Clear()
            continue
        }

        $xmlBuffer.Clear()
    }

    if ($entries.Count -gt 0) {
        $relPath = $file.FullName.Substring((Resolve-Path ".").Path.Length + 1).Replace('\', '/')
        [void]$sb.AppendLine("## $namespace — ``$relPath``")
        [void]$sb.AppendLine("")
        foreach ($entry in $entries) {
            [void]$sb.AppendLine($entry)
        }
        [void]$sb.AppendLine("")
    }
}

[System.IO.File]::WriteAllText((Join-Path (Get-Location) $OutputFile), $sb.ToString(), [System.Text.UTF8Encoding]::new($false))
Write-Host "Generated $OutputFile ($($sb.Length) chars)."