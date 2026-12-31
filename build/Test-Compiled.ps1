param([Parameter(Mandatory)][ValidateSet('release','development')][string]$Variant)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$out = Join-Path $root 'compiled'
$manifest = Get-Content -Raw -Encoding UTF8 (Join-Path $out 'jiangyu.json') | ConvertFrom-Json
$source = Get-Content -Raw -Encoding UTF8 (Join-Path $root 'jiangyu.json') | ConvertFrom-Json
foreach ($key in 'name','version','depends','conflicts') {
    if (($manifest.$key -join ',') -cne ($source.$key -join ',')) { throw "Manifest mismatch: $key" }
}
$dlls = @(Get-ChildItem -LiteralPath $out -Filter '*.dll' -File -Recurse)
if ($dlls.Count -ne 1 -or $dlls[0].Name -ne 'CampaignCustomization.dll') { throw 'Unexpected compiled DLL inventory' }
[xml]$props = Get-Content -Raw -Encoding UTF8 (Join-Path $root 'code/local.props')
Add-Type -Path (Join-Path $props.Project.PropertyGroup.GameDir 'MelonLoader/net472/Mono.Cecil.dll')
$assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($dlls[0].FullName)
try {
    $types = @($assembly.MainModule.Types | ForEach-Object FullName)
    $resources = @($assembly.MainModule.Resources | Where-Object { $_.Name -like 'CampaignCustomization.*.json' })
    if ($Variant -eq 'release' -and $resources.Count) { throw 'Unexpected DEV catalog in Release' }
    if ($Variant -eq 'development') {
        foreach ($file in 'catalog','ccs-supplemental','ccs-metadata','wiki-aliases','gameplay-fields') {
            $resource = $resources | Where-Object Name -eq "CampaignCustomization.$file.json"
            if (!$resource) { throw "Missing embedded $file" }
            $stream = $resource.GetResourceStream()
            try { $embedded = (Get-FileHash -InputStream $stream).Hash } finally { $stream.Dispose() }
            if ($embedded -ne (Get-FileHash (Join-Path $root "code/src/Loadouts/Data/$file.json")).Hash) { throw "Invalid embedded $file" }
        }
    }
} finally { $assembly.Dispose() }
if ('CampaignCustomization.Core.FoundationSystem' -notin $types) { throw 'Missing foundation system' }
if (('CampaignCustomization.Patches.NewGameProbe' -in $types) -ne ($Variant -eq 'development')) { throw "Unexpected probe for $Variant" }
foreach ($type in 'CampaignCustomization.UI.NativeCampaignSettings','CampaignCustomization.UI.StartingIntelligenceEditor','CampaignCustomization.UI.BaseMaxAuthorityEditor','CampaignCustomization.UI.StartingNumberInputs','CampaignCustomization.Diagnostics.CampaignSettingsProbe','CampaignCustomization.UI.CampaignRuleEditor','CampaignCustomization.Campaign.CampaignRuleLaunch','CampaignCustomization.Campaign.CampaignRuleValues','CampaignCustomization.Campaign.CampaignRules','CampaignCustomization.Campaign.StartingAmounts','CampaignCustomization.Campaign.AmountMode','CampaignCustomization.UI.StartingAmountsEditor','CampaignCustomization.Campaign.StartingLeaders','CampaignCustomization.Campaign.LeaderStartOptions','CampaignCustomization.UI.LoadoutEditor','CampaignCustomization.UI.NativeDifficultyPreset','CampaignCustomization.Loadouts.ItemGrant','CampaignCustomization.Loadouts.DifficultyOverrides','CampaignCustomization.Loadouts.PresetStore') {
    if (($type -in $types) -ne ($Variant -eq 'development')) { throw "Unexpected $type for $Variant" }
}
$path = Join-Path $PSScriptRoot 'validation.json'
$record = Get-Content -Raw -Encoding UTF8 $path | ConvertFrom-Json
$details = [ordered]@{ checkedAt=(Get-Date -Format o); dllSha256=(Get-FileHash $dlls[0].FullName).Hash; types=$types; dllCount=$dlls.Count; manifest=$manifest }
$record | Add-Member -Force -NotePropertyName $Variant -NotePropertyValue $details
$record | ConvertTo-Json -Depth 8 | Set-Content -Encoding UTF8 $path
"PASS $Variant $($details.dllSha256)"
