param(
    [string] $ProjectRoot = (Join-Path $PSScriptRoot '..\AutoDuty'),
    [string] $BuildOutput
)

$ErrorActionPreference = 'Stop'
$failures = [Collections.Generic.List[string]]::new()

function Read-Strings([string] $Path) {
    $values = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::Ordinal)
    $document = [Text.Json.JsonDocument]::Parse([IO.File]::ReadAllText($Path))
    try {
        Add-Strings $document.RootElement '' $values $Path
    }
    finally {
        $document.Dispose()
    }
    return ,$values
}

function Add-Strings($Element, [string] $Prefix, $Values, [string] $Path) {
    if ($Element.ValueKind -ne [Text.Json.JsonValueKind]::Object) {
        $failures.Add("${Path}: expected an object at $Prefix")
        return
    }
    $names = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($property in $Element.EnumerateObject()) {
        $key = if ($Prefix) { "$Prefix.$($property.Name)" } else { $property.Name }
        if (-not $names.Add($property.Name)) {
            $failures.Add("${Path}: duplicate property $key")
        }
        if ($property.Value.ValueKind -eq [Text.Json.JsonValueKind]::String) {
            if (-not $Values.TryAdd($key, $property.Value.GetString())) {
                $failures.Add("${Path}: duplicate flattened key $key")
            }
        }
        else {
            Add-Strings $property.Value $key $Values $Path
        }
    }
}

function Get-Placeholders([string] $Value) {
    $null = [Text.CompositeFormat]::Parse($Value)
    $tokens = [regex]::Matches($Value, '\{\{|\}\}|\{(?<slot>\d+(?:,\s*-?\d+)?(?::[^}]*)?)\}')
    return (@($tokens | Where-Object { $_.Groups['slot'].Success } |
        ForEach-Object { $_.Groups['slot'].Value } | Sort-Object) -join '|')
}

$base = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::Ordinal)
$chinese = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::Ordinal)
$resourceRoot = Join-Path $ProjectRoot 'Localization'
$files = @(Get-ChildItem -LiteralPath (Join-Path $resourceRoot 'en-US') -Filter '*.json' -File)
foreach ($file in $files) {
    foreach ($language in @('en-US', 'zh-CN')) {
        $sourcePath = Join-Path $resourceRoot "$language\$($file.Name)"
        $destination = if ($language -eq 'en-US') { $base } else { $chinese }
        if (-not (Test-Path -LiteralPath $sourcePath)) {
            $failures.Add("Missing resource: $sourcePath")
            continue
        }
        foreach ($entry in (Read-Strings $sourcePath).GetEnumerator()) {
            if (-not $destination.TryAdd($entry.Key, $entry.Value)) {
                $failures.Add("${language}: duplicate key across files: $($entry.Key)")
            }
        }
        if ($BuildOutput) {
            $outputPath = Join-Path $BuildOutput "Localization\$language\$($file.Name)"
            if (-not (Test-Path -LiteralPath $outputPath)) {
                $failures.Add("Missing build resource: $outputPath")
            }
            elseif ((Get-FileHash -LiteralPath $sourcePath).Hash -ne (Get-FileHash -LiteralPath $outputPath).Hash) {
                $failures.Add("Stale build resource: $outputPath")
            }
        }
    }
}

foreach ($key in $base.Keys) {
    if (-not $chinese.ContainsKey($key)) {
        $failures.Add("Missing zh-CN key: $key")
        continue
    }
    if ([string]::IsNullOrWhiteSpace($chinese[$key]) -and -not [string]::IsNullOrWhiteSpace($base[$key])) {
        $failures.Add("Empty zh-CN text: $key")
    }
    try {
        if ((Get-Placeholders $base[$key]) -cne (Get-Placeholders $chinese[$key])) {
            $failures.Add("Placeholder mismatch: $key")
        }
    }
    catch {
        $failures.Add("Invalid composite format: $key ($($_.Exception.Message))")
    }
    $pattern = '/(?:autoduty|ad|xlbranch|ays)\b'
    $englishCommands = @([regex]::Matches($base[$key], $pattern) | ForEach-Object Value) -join '|'
    $chineseCommands = @([regex]::Matches($chinese[$key], $pattern) | ForEach-Object Value) -join '|'
    if ($englishCommands -cne $chineseCommands) {
        $failures.Add("Command mismatch: $key")
    }
}

$sources = Get-ChildItem -LiteralPath $ProjectRoot -Recurse -File -Filter '*.cs' |
    Where-Object { $_.FullName -notmatch '[\\/](?:obj|bin)[\\/]' }
foreach ($source in $sources) {
    $text = [IO.File]::ReadAllText($source.FullName)
    foreach ($match in [regex]::Matches($text, '\bLoc\.Get\("(?<key>[^"]+)"\s*[,)]')) {
        if (-not $base.ContainsKey($match.Groups['key'].Value)) {
            $failures.Add("Missing base key: $($match.Groups['key'].Value) in $($source.Name)")
        }
    }
}

$windowSource = [IO.File]::ReadAllText((Join-Path $ProjectRoot 'Windows\MainWindow.cs'))
$tabList = [regex]::Match($windowSource, '(?s)\bTabList\s*=>\s*\[(?<items>.*?)\];')
$registeredTabs = @([regex]::Matches($tabList.Groups['items'].Value, '\("(?<name>[^"]+)"\s*,') |
    ForEach-Object { $_.Groups['name'].Value })
$expectedTabs = @($base.Keys | Where-Object { $_.StartsWith('MainWindow.Tabs.', [StringComparison]::Ordinal) } |
    ForEach-Object { $_.Substring('MainWindow.Tabs.'.Length) })
if (@(Compare-Object $registeredTabs $expectedTabs).Count) {
    $failures.Add('Tab identifiers must match MainWindow.Tabs keys and remain independent of translated labels.')
}

$enumPrefixes = @{
    ConditionType = 'ConfigTab.Enums.ConditionType'
    ObjectDataProperty = 'ConfigTab.Enums.ObjectDataProperty'
    DistanceLocationTypes = 'ConfigTab.Enums.DistanceLocationTypes'
    CrucibleDegree = 'MainTab.Crucible.Degrees'
    CrucibleStopKind = 'Runtime.Board'
}
$enumSources = @(
    (Join-Path $ProjectRoot 'Data\Enums.cs'),
    (Join-Path $ProjectRoot 'Managers\Crucible\CrucibleBoard.cs')
)
foreach ($source in $enumSources) {
    $text = [IO.File]::ReadAllText($source)
    foreach ($enum in [regex]::Matches($text, '(?s)\benum\s+(?<name>\w+)[^{]*\{(?<body>[^}]*)\}')) {
        $name = $enum.Groups['name'].Value
        if (-not $enumPrefixes.ContainsKey($name)) { continue }
        $body = [regex]::Replace($enum.Groups['body'].Value, '(?s)/\*.*?\*/|//[^\r\n]*', '')
        foreach ($member in $body.Split(',')) {
            $match = [regex]::Match($member, '^\s*(?<member>\w+)')
            if (-not $match.Success) { continue }
            $key = "$($enumPrefixes[$name]).$($match.Groups['member'].Value)"
            if (-not $base.ContainsKey($key) -or -not $chinese.ContainsKey($key)) {
                $failures.Add("Missing dynamic enum key: $key")
            }
        }
    }
}

if ($failures.Count) {
    $failures | ForEach-Object { Write-Output $_ }
    throw "Localization validation failed: $($failures.Count) issue(s)."
}

[pscustomobject]@{
    ResourceFiles = $files.Count
    EnglishKeys = $base.Count
    ChineseKeys = $chinese.Count
    LegacyChineseKeys = @($chinese.Keys | Where-Object { -not $base.ContainsKey($_) }).Count
    Result = 'PASS'
}
