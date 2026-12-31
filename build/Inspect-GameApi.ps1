param(
    [string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Menace',
    [string]$Pattern = '^Il2CppMenace\.(UI\.Menu\.(NewGameWindow|TitleScreenWindow)|Strategy\.GlobalDifficulty|UI\.Labeled(IntSlider|Toggle|Dropdown))$',
    [switch]$NativeMetadata
)
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $GameDir 'MelonLoader/net472/Mono.Cecil.dll')
$assemblyPath = if ($NativeMetadata) { 'MelonLoader/Dependencies/Il2CppAssemblyGenerator/Cpp2IL/cpp2il_out/Assembly-CSharp.dll' } else { 'MelonLoader/Il2CppAssemblies/Assembly-CSharp.dll' }
$assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $GameDir $assemblyPath))
function Write-Type($type) {
    if ($type.FullName -match $Pattern) {
        "TYPE $($type.FullName) : $($type.BaseType)"
        foreach ($field in $type.Fields | Where-Object { -not $_.Name.StartsWith('Native') }) {
            $offset = ($field.CustomAttributes | Where-Object { $_.AttributeType.Name -eq 'FieldOffsetAttribute' }).Fields
            "FIELD $field constant=$($field.Constant) offset=$($offset.Argument.Value)"
        }
        $type.Properties | ForEach-Object { "PROPERTY $_" }
        foreach ($method in $type.Methods | Where-Object { -not $_.IsGetter -and -not $_.IsSetter }) {
            $address = ($method.CustomAttributes | Where-Object { $_.AttributeType.Name -eq 'AddressAttribute' }).Fields
            "METHOD $method $($address | ForEach-Object { "$($_.Name)=$($_.Argument.Value)" })"
        }
    }
    foreach ($nested in $type.NestedTypes) { Write-Type $nested }
}
foreach ($type in $assembly.MainModule.Types) { Write-Type $type }
$assembly.Dispose()
