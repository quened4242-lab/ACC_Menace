param([string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Menace')
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $GameDir 'MelonLoader/net472/Mono.Cecil.dll')
function Fingerprint([string]$path) {
    $asm = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path -LiteralPath $path).Path)
    $methods = @{}
    foreach ($type in $asm.MainModule.GetTypes()) {
        foreach ($method in $type.Methods) {
            $parts = @("$($method.Attributes)")
            if ($method.HasBody) {
                $parts += "InitLocals=$($method.Body.InitLocals)"
                $parts += @($method.Body.Variables | ForEach-Object { "$($_.VariableType)" })
                $parts += @($method.Body.Instructions | ForEach-Object { $_.ToString() })
                $parts += @($method.Body.ExceptionHandlers | ForEach-Object { "$($_.HandlerType):$($_.CatchType):$($_.TryStart):$($_.TryEnd):$($_.HandlerStart):$($_.HandlerEnd):$($_.FilterStart)" })
            }
            $methods[$method.FullName] = $parts -join "`n"
        }
    }
    $resources = @{}
    $sha = [Security.Cryptography.SHA256]::Create()
    foreach ($resource in $asm.MainModule.Resources) {
        if ($resource -is [Mono.Cecil.EmbeddedResource]) {
            $resources[$resource.Name] = [BitConverter]::ToString($sha.ComputeHash($resource.GetResourceData())).Replace('-','')
        }
    }
    $asm.Dispose()
    $sha.Dispose()
    return @{ Methods=$methods; Resources=$resources; Sha256=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
}
$baseline = Fingerprint 'build/legacy-source-check/provided.dll'
$comparisons = foreach ($path in @('build/legacy-source-check/bin/Release/StartWithEverything.dll', '../StartWithEverything/compiled/code/StartWithEverything.dll')) {
    $other = Fingerprint $path
    $missing = @($baseline.Methods.Keys | Where-Object { -not $other.Methods.ContainsKey($_) })
    $extra = @($other.Methods.Keys | Where-Object { -not $baseline.Methods.ContainsKey($_) })
    $changed = @($baseline.Methods.Keys | Where-Object { $other.Methods.ContainsKey($_) -and $baseline.Methods[$_] -cne $other.Methods[$_] })
    $resourceDiff = @($baseline.Resources.Keys | Where-Object { $baseline.Resources[$_] -cne $other.Resources[$_] })
    [ordered]@{ path=$path; sha256=$other.Sha256; baselineMethods=$baseline.Methods.Count; comparedMethods=$other.Methods.Count; missing=$missing; extra=$extra; changed=$changed; resourceDifferences=$resourceDiff }
}
$report = [ordered]@{ baselineSha256=$baseline.Sha256; scope='Method IL, local types, exception handlers and baseline embedded resources. Not a byte-identical or exhaustive assembly metadata comparison.'; comparisons=@($comparisons) }
$report | ConvertTo-Json -Depth 8 | Set-Content -Encoding UTF8 docs/research/evidence/legacy-comparison.json
$report | ConvertTo-Json -Depth 8
