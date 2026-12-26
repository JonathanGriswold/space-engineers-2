# Rebuilds the terminal models: Art\source -> Content (which ships next to the plugin DLL).
# Only needed after changing the art. Needs Blender 5 and the "Space Engineers 2 - Mod SDK" from Steam.
#   build.ps1              everything
#   build.ps1 -SkipMeshes  only repack (the .fbx files from the last run are kept)
param([string]$Blender, [string]$Sdk, [switch]$SkipMeshes)
$ErrorActionPreference = "Stop"
$art = $PSScriptRoot
$work = Join-Path $art "work"
$assets = Join-Path $work "Assets"
$dir = Join-Path $assets "BlueprintTerminal"
$content = Join-Path (Split-Path $art) "Content"
if (-not $Blender) { $Blender = (Get-ChildItem "$env:ProgramFiles\Blender Foundation\*\blender.exe" -ErrorAction SilentlyContinue | Sort-Object FullName | Select-Object -Last 1).FullName }
if (-not $Sdk) { $Sdk = Join-Path ${env:ProgramFiles(x86)} "Steam\steamapps\common\Space Engineers 2 - Mod SDK" }
$builder = Join-Path $Sdk "Editor\VRage.ContentPipeline.Builder.exe"
if (-not $Blender -or -not (Test-Path $Blender)) { throw "Blender not found. Pass -Blender <blender.exe>." }
if (-not (Test-Path $builder)) { throw "Mod SDK not found. Pass -Sdk <folder>." }
$stock = Join-Path $Sdk "GameData\Vanilla\Assets\Blocks"
New-Item -ItemType Directory -Force $dir | Out-Null
$env:SE2_MOD_SDK = $Sdk   # for the Blender scripts

# Every asset has a fixed id; the plugin's definitions refer to these. Never change them.
$g = "b1e9a001-5e2b-4c70-9d1a-3f7c2a6d"
$ids = @{
    project = "${g}1000"; root = "${g}1001"; folder = "${g}1002"
    full0 = "${g}1201"; full1 = "${g}1202"; full2 = "${g}1203"; full3 = "${g}1204"; full4 = "${g}1205"
    fractured0 = "${g}1231"; fractured1 = "${g}1232"; fractured2 = "${g}1233"; fractured3 = "${g}1234"; fractured4 = "${g}1235"
    deformed0 = "${g}1241"; deformed1 = "${g}1242"; deformed2 = "${g}1243"; deformed3 = "${g}1244"; deformed4 = "${g}1245"
    Full = "${g}1210"; FullFractured = "${g}1211"; FullDeformed = "${g}1212"; FullIcon = "${g}1220"
    insert0 = "${g}1301"; insert1 = "${g}1302"; insert2 = "${g}1303"; insert3 = "${g}1304"
    Insert = "${g}1310"; InsertIcon = "${g}1320"
}

function Write-Text($path, $text) { [IO.File]::WriteAllText($path, $text, [Text.UTF8Encoding]::new($false)) }
# $always: put it in the output although nothing in this project refers to it.
function Write-Meta($path, $id, [switch]$always) {
    $items = if ($always) { '{"$Type":"VRage:Keen.VRage.ContentPipeline.Project.Features.AssetProcessing.AssetProcessingMetaDataItem","ProcessorInfo":{"Version":0,"Identifier":""},"ContentFiles":null,"Problems":[],"DependenciesHashes":[],"AssetHash":"","OverrideDetachedState":true,"IgnoredErrors":"None"}' }
    Write-Text "$path.meta" ('{"$Bundles":{"System.Runtime":"1.0.0.0","VRage":"2.3.0.1604"},"$Type":"VRage:Keen.VRage.ContentPipeline.Metafiles.MetaData","$Value":{"AssetID":"' + $id + '","InternalItems":[' + $items + ']}}')
}

# 1. Meshes: Blender, one process per detail level, four at a time.
if (-not $SkipMeshes) {
    foreach ($pair in @(0, 1), @(2, 3)) {
        $jobs = foreach ($kind in "full", "insert") {
            foreach ($d in $pair) {
                $log = Join-Path $work "$kind$d.log"
                $p = Start-Process $Blender -ArgumentList "-b --factory-startup -P `"$art\source\build.py`" -- $kind $d `"$dir\$kind$d.fbx`"" -RedirectStandardOutput $log -RedirectStandardError "$log.err" -WindowStyle Hidden -PassThru
                [pscustomobject]@{ Name = "$kind$d"; Process = $p; Log = $log }
            }
        }
        foreach ($j in $jobs) {
            $j.Process.WaitForExit()
            $line = Select-String -Path $j.Log -Pattern "^BUILT" | Select-Object -Last 1
            if (-not $line) { throw "Mesh $($j.Name) failed, see $($j.Log)" }
            Write-Host ($line.Line -replace ' materials.*', '')
        }
    }
}

# Can a player hit the screen and the drawer? Replays the game's own test.
$shapes = @{ full = "TradeTerminal\250\Models\NonFractured\TradeTerminal250.gltf"; insert = "Walls\Inserts\Conveyor\Models\NonFractured\WallInsertConveyor_collision.gltf" }
$jobs = foreach ($kind in "full", "insert") {
    $log = Join-Path $work "aim_$kind.log"
    $p = Start-Process $Blender -ArgumentList "-b --factory-startup -P `"$art\source\aimcheck.py`" -- `"$dir\${kind}0.fbx`" `"$(Join-Path $stock $shapes[$kind])`" $kind" -RedirectStandardOutput $log -RedirectStandardError "$log.err" -WindowStyle Hidden -PassThru
    [pscustomobject]@{ Process = $p; Log = $log }
}
foreach ($j in $jobs) {
    $j.Process.WaitForExit()
    Select-String -Path $j.Log -Pattern "^ZONE" | ForEach-Object { Write-Host $_.Line }
    if (-not (Select-String -Path $j.Log -Pattern "^AIM OK")) { throw "A click zone can't be hit, see $($j.Log)" }
}

# 2. Model files, based on the stock ones.
$materials = @{}
function Read-Model($file) {
    $m = Get-Content (Join-Path $stock $file) -Raw | ConvertFrom-Json
    foreach ($a in $m.'$Value'.MaterialAssignments) { $script:materials[$a.MaterialName] = $a.MaterialReference }
    $m
}
function Get-Part($id, $used, [double]$x, [double]$y, [double]$z) {
    [ordered]@{
        AssetReference = "{G}$id"; UsedMaterials = @($used)
        Transformations = [ordered]@{ Translation = [ordered]@{ X = $x; Y = $y; Z = $z }; Rotation = [ordered]@{ X = 0; Y = 0; Z = 0 }; Scale = 1 }
    }
}
# The mesh script reports the materials it used at the end of its log.
function Get-Used($mesh) {
    $line = [IO.File]::ReadAllLines((Join-Path $work "$mesh.log")) | Where-Object { $_ -match '^BUILT' } | Select-Object -Last 1
    [regex]::Matches($line, "'([^']+)'") | ForEach-Object { [string]$_.Groups[1].Value }
}
# The builder doesn't import a stock .fbx by its id into another project, so those get copied.
function Copy-Stock($file, $name) {
    Copy-Item (Join-Path $stock $file) (Join-Path $dir "$name.fbx") -Force
    Write-Meta (Join-Path $dir "$name.fbx") $ids[$name]
}
function Write-Model($name, $m) {
    $v = $m.'$Value'
    $names = $v.GeometryAssets | ForEach-Object { $_.UsedMaterials } | Sort-Object -Unique
    $v.MaterialAssignments = @($names | ForEach-Object {
        if (-not $materials[$_]) { throw "No material id for $_" }
        [ordered]@{ MaterialName = $_; MaterialReference = $materials[$_] }
    })
    Write-Text (Join-Path $dir "$name.model") ($m | ConvertTo-Json -Depth 20)
    Write-Meta (Join-Path $dir "$name.model") $ids[$name]
}

$trade = Read-Model "TradeTerminal\250\Models\NonFractured\TradeTerminal250.model"
$conveyor = Read-Model "Walls\Inserts\Conveyor\Models\NonFractured\WallInsertConveyor.model"
# The first level's offset moves every level and the collision. -0.25 is the Contract Terminal's place
# in its grid cells, which terminals already standing in a world expect.
$farthest = $trade.'$Value'.GeometryAssets[4]
Copy-Stock "TradeTerminal\250\Models\NonFractured\TradeTerminal250_LOD4.fbx" full4
$farthest.AssetReference = "{G}$($ids.full4)"
$trade.'$Value'.GeometryAssets = @((Get-Part $ids.full0 (Get-Used full0) 0.125 0.125 -0.25)) +
    @(1..3 | ForEach-Object { Get-Part $ids["full$_"] (Get-Used "full$_") 0 0 0 }) + @($farthest)
Write-Model "Full" $trade
$conveyor.'$Value'.GeometryAssets = @((Get-Part $ids.insert0 (Get-Used insert0) 0.125 0.125 0)) +
    @(1..3 | ForEach-Object { Get-Part $ids["insert$_"] (Get-Used "insert$_") 0 0 0 })
Write-Model "Insert" $conveyor
# Half-built and broken states: the stock Trade Terminal meshes, moved the same way.
foreach ($state in "Fractured", "Deformed") {
    $m = Read-Model "TradeTerminal\250\Models\$state\TradeTerminal250_$state.model"
    $m.'$Value'.GeometryAssets[0].Transformations.Translation.Z = -0.25
    foreach ($level in 0..4) {
        $name = "$state$level".ToLowerInvariant()
        Copy-Stock "TradeTerminal\250\Models\$state\TradeTerminal250_$state$(if ($level) { "_LOD$level" }).fbx" $name
        $m.'$Value'.GeometryAssets[$level].AssetReference = "{G}$($ids[$name])"
    }
    Write-Model "Full$state" $m
}

# 3. The content project around them.
foreach ($k in "full0", "full1", "full2", "full3", "insert0", "insert1", "insert2", "insert3") { Write-Meta (Join-Path $dir "$k.fbx") $ids[$k] }
foreach ($k in "FullIcon", "InsertIcon") {
    Copy-Item (Join-Path $art "source\$k.png") $dir -Force
    Write-Meta (Join-Path $dir "$k.png") $ids[$k] -always
}
Write-Meta $assets $ids.root
Write-Meta $dir $ids.folder
Write-Text (Join-Path $work "BlueprintTerminalArt.vrgproj") (@'
{"$Bundles":{"System.Runtime":"1.0.0.0","VRage":"0.12.9.606"},"$Type":"VRage:Keen.VRage.Core.Project.VRageProjectData","$Value":{
"Name":"BlueprintTerminalArt","Version":null,"Type":"Mod","ProjectID":{"Guid":"PROJECT","ModId":null,"ServiceId":""},"ModSetup":null,
"ProjectDependencies":[{"Guid":"56dacb76-e25e-468a-9432-21964a9a0569","ModId":null,"ServiceId":""}],"ProjectDirectories":[],"UsedBuildStream":"",
"DefinitionSetNames":["World","Core"],"GameExecutable":"","GameExecutableSearchPaths":[],"ReferencedAssemblies":[],"ReferencedAssembliesSearchPaths":[],
"EditorExtensionAssemblies":[],"EditorExtensionAssembliesSearchPaths":[],"SkipContentMounting":false,"EnableIgnoreProcessingErrorFlags":false}}
'@.Replace("PROJECT", $ids.project))

# 4. Keen's builder: first the content, then the index the game reads.
$common = "-p `"$work\BlueprintTerminalArt.vrgproj`" --globalProjectDirs `"$Sdk\GameData`" --globalAssemblyDirs `"$Sdk\Editor`""
$step = 0
foreach ($extra in "", " --generateCaches --metadata") {
    $step++
    $p = Start-Process $builder -ArgumentList ($common + $extra) -WorkingDirectory $work -RedirectStandardOutput "$work\builder$step.log" -RedirectStandardError "$work\builder$step.err" -WindowStyle Hidden -PassThru
    $null = $p.Handle   # keeps ExitCode readable afterwards
    $p.WaitForExit()
    # The exit code alone won't do: 301 can mean "done, with recommendations" (too many materials for
    # the size, say), and a model that couldn't be imported still ends with 0.
    $bad = @(Select-String -Path "$work\builder$step.log" -Pattern "was not successful|\bfail:|Error:|Exception" | ForEach-Object { $_.Line })
    if ($bad.Count -or $p.ExitCode -notin 0, 301) { throw "Content builder failed ($($p.ExitCode)), see $work\builder$step.log`n$($bad | Select-Object -First 5 | Out-String)" }
}

# 5. What the game needs goes to Content.
$built = Join-Path $work "Content"
$want = "contentcache.vrb", "BlueprintTerminal\Full.vrm", "BlueprintTerminal\FullFractured.vrm", "BlueprintTerminal\FullDeformed.vrm",
    "BlueprintTerminal\Insert.vrm", "BlueprintTerminal\FullIcon.png", "BlueprintTerminal\InsertIcon.png"
foreach ($f in $want) { if (-not (Test-Path (Join-Path $built $f))) { throw "The builder made no $f, see $work\builder1.log" } }
New-Item -ItemType Directory -Force (Join-Path $content "BlueprintTerminal") | Out-Null
foreach ($f in $want) {
    Copy-Item (Join-Path $built $f) (Join-Path $content $f) -Force
    Write-Host ("{0,8:N0} KB  {1}" -f ((Get-Item (Join-Path $content $f)).Length / 1KB), $f)
}
