param([string]$Asm="Assembly-CSharp",[string]$Types=".",[string]$Members=".",[switch]$Names,[switch]$Native,[string]$GameDir="D:\SteamLibrary\steamapps\common\Schedule I")
Add-Type -Path "$GameDir\MelonLoader\net6\Mono.Cecil.dll"
$dir=if($Native){"$GameDir\MelonLoader\Dependencies\Il2CppAssemblyGenerator\Cpp2IL\cpp2il_out"}else{"$GameDir\MelonLoader\Il2CppAssemblies"}
$path=if(Test-Path -LiteralPath $Asm){$Asm}else{"$dir\$Asm.dll"}
$m=[Mono.Cecil.ModuleDefinition]::ReadModule($path)
foreach($t in $m.GetTypes()){
 if($t.FullName -notmatch $Types){continue}
 if($Names){$t.FullName; continue}
 $t.FullName+" : "+$t.BaseType
 foreach($f in $t.Fields){if($f.Name -notlike 'Native*' -and $f.Name -match $Members){'  '+$f.FieldType+' '+$f.Name}}
 foreach($v in $t.Properties){if($v.Name -match $Members){'  '+$v.PropertyType+' '+$v.Name}}
 foreach($v in $t.Methods){if(!$v.IsGetter -and !$v.IsSetter -and !$v.IsConstructor -and $v.Name -match $Members){'  '+$v.ReturnType+' '+$v.Name+'('+[string]::Join(', ',@($v.Parameters|%{[string]$_.ParameterType+' '+$_.Name}))+')'}}
}
