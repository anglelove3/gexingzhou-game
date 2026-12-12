param([string]$Destination)
. "$PSScriptRoot/Common.ps1"
try {
    $resources=@(Get-PublicResources)
    if(!$Destination){$Destination=Join-Path $script:ProjectRoot ('builds/editor-vs01-'+[Guid]::NewGuid().ToString('N'))}
    if(Test-Path -LiteralPath $Destination){throw 'DESTINATION_EXISTS: choose a fresh path; existing packages are not overwritten'}
    $destinationPath=[IO.Path]::GetFullPath($Destination)
    $buildsPath=[IO.Path]::GetFullPath((Join-Path $script:ProjectRoot 'builds'))+[IO.Path]::DirectorySeparatorChar
    if(!$destinationPath.StartsWith($buildsPath,[StringComparison]::OrdinalIgnoreCase)){throw 'DESTINATION_OUTSIDE_BUILDS'}
    [IO.Directory]::CreateDirectory($buildsPath)|Out-Null
    $ignoreFile=Join-Path $buildsPath '.gdignore'
    if(!(Test-Path -LiteralPath $ignoreFile)){[IO.File]::WriteAllText($ignoreFile,'')}
    $files=$resources+@('project.godot','GeXingzhou.csproj','GeXingzhou.sln','global.json','export_presets.cfg','README.md','.gitignore','code/Domain/GeXingzhou.Domain.csproj')
    $files+=@('00_阅读与协作说明.md','docs/superpowers/specs/2026-10-04-Godot可编辑场景与坐下互动设计.md','docs/superpowers/plans/2026-10-04-VS01可编辑场景与表现润色实施计划.md','docs/project/2026-10-04_场景润色资源记录.json')
    $experienceDocs=@('docs/reviews/2026-10-05_首段润色验收记录.md','docs/superpowers/specs/2026-10-05-首段玩家体验润色-design.md','docs/superpowers/plans/2026-10-05-首段润色-实施入口.md','docs/superpowers/plans/2026-10-05-润色-P1-引导与对白.md','docs/superpowers/plans/2026-10-05-润色-P2-汤店动作.md','docs/superpowers/plans/2026-10-05-润色-P3-桌面硬币.md','docs/superpowers/plans/2026-10-05-润色-P4-音频氛围.md','docs/superpowers/plans/2026-10-05-润色-P5-暂停收尾.md')
    $files+=$experienceDocs
    $explorationDocs=@('docs/superpowers/specs/2026-10-09-二维探索汤店样板-design.md','docs/superpowers/plans/2026-10-09-二维探索汤店样板-实施计划.md','docs/reviews/2026-10-09_二维探索汤店样板验收记录.md','docs/project/2026-10-09_探索资源记录.json')
    $files+=$explorationDocs
    $journalDocs=@('docs/superpowers/specs/2026-10-10-今日记事任务日志-design.md','docs/superpowers/plans/2026-10-10-今日记事任务日志-实施计划.md')
    $files+=$journalDocs
    $communityDocs=@('docs/superpowers/specs/2026-10-10-安置小区四向探索-design.md','docs/superpowers/plans/2026-10-10-安置小区四向探索-实施计划.md','docs/project/2026-10-10_小区探索资源记录.json')
    $files+=$communityDocs
    $polishDocs=@('docs/project/2026-10-11_试玩润色资源记录.json','docs/reviews/2026-10-11_首段试玩反馈与诊断记录.md')
    $files+=$polishDocs
    $streetDocs=@('docs/project/2026-10-14_便利店街探索资源记录.json','docs/superpowers/specs/2026-10-14-便利店街环形探索-design.md','docs/superpowers/plans/2026-10-14-便利店街环形探索-实施计划.md')
    $files+=$streetDocs
    $refinementDocs=@('docs/project/2026-10-15_场景精修资源记录.json')
    $refinementDocs+='docs/project/2026-10-16_街区生活与叙事资源记录.json'
    $refinementDocs+='docs/project/2026-10-17_操作与表现精修资源记录.json'
    $files+=$refinementDocs
    $combatDocs=@('docs/superpowers/specs/2026-11-13-战斗成长试玩-design.md','docs/superpowers/plans/2026-11-13-combat-growth.md','docs/design/06_战斗数值与调优记录.md','docs/project/2026-11-13_战斗试玩资源记录.json')
    $files+=$combatDocs
    $combatBuildDocs=@('docs/superpowers/specs/2026-11-16-combat-builds-challenges-design.md','docs/superpowers/plans/2026-11-17-combat-builds-challenges.md','docs/design/07_装备流派连战对照与调优记录.md')
    $files+=$combatBuildDocs
    $combatImpactDocs=@('docs/superpowers/specs/2026-11-18-combat-impact-design.md','docs/superpowers/plans/2026-11-18-combat-impact.md','docs/design/08_战斗打击感与取消窗口调优.md','docs/design/09_拳脚对练动作与招式设计.md')
    $files+=$combatImpactDocs
    $showcaseImages=@('docs/media/shot-01-菜单.png','docs/media/shot-03-便利店街.png','docs/media/shot-08-回忆.png','docs/media/shot-10-战斗.png')
    $files+=$showcaseImages
    foreach($folder in @('code/Domain','tests','tools','docs/development','.vscode')) {
        foreach($item in Get-ChildItem -LiteralPath (Join-Path $script:ProjectRoot $folder) -File -Recurse -Force) {
            $relative=$item.FullName.Substring($script:ProjectRoot.Length+1).Replace('\','/')
            if($relative -match '(^|/)(bin|obj)(/|$)|environment\.local\.json$'){continue}
            $files+=$relative
        }
    }
    # Test harness is intentional in the editor source bundle, never in the public runtime resources.
    foreach($item in Get-ChildItem -LiteralPath (Join-Path $script:ProjectRoot 'scripts/Testing') -File){$files+=$item.FullName.Substring($script:ProjectRoot.Length+1).Replace('\','/')}
    $explicit=@('project.godot','GeXingzhou.csproj','GeXingzhou.sln','global.json','export_presets.cfg','README.md','.gitignore','00_阅读与协作说明.md','docs/superpowers/specs/2026-10-04-Godot可编辑场景与坐下互动设计.md','docs/superpowers/plans/2026-10-04-VS01可编辑场景与表现润色实施计划.md','docs/project/2026-10-04_场景润色资源记录.json')
    $explicit+=$experienceDocs+$explorationDocs+$journalDocs+$communityDocs+@('tools/audio/generate-vs01-audio.mjs','tools/audio/check-vs01-audio.mjs')
    $explicit+=@('tools/audio/generate-vs02-audio.mjs','tools/audio/check-vs02-audio.mjs','tools/build-walk-atlas.mjs')
    $files+=@('tools/audio/generate-vs03-audio.mjs','tools/audio/check-vs03-audio.mjs')
    $explicit+=@('tools/audio/generate-vs03-audio.mjs','tools/audio/check-vs03-audio.mjs')
    $explicit+=$polishDocs
    $explicit+=$streetDocs
    $explicit+=$refinementDocs
    $explicit+=$combatDocs
    $explicit+=$combatBuildDocs
    $explicit+=$combatImpactDocs
    $explicit+=$showcaseImages
    foreach($relative in $files|Select-Object -Unique) {
        if($relative -notin $resources -and $relative -notin $explicit -and
           $relative -notmatch '^(code/Domain/.*\.(cs|csproj|uid)|tests/.*\.(cs|csproj|json|tscn|uid|ps1|gd)|tools/[^/]+\.ps1|docs/development/[^/]+\.md|\.vscode/[^/]+\.json|scripts/Testing/[^/]+\.(cs|uid))$') {throw "PRIVATE_SOURCE_REJECTED $relative"}
        $sourceInfo=Get-Item -LiteralPath (Join-Path $script:ProjectRoot $relative)
        if(($sourceInfo.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0){throw "PRIVATE_SOURCE_REJECTED link $relative"}
    }
    foreach($relative in $files|Select-Object -Unique) {
        $source=Join-Path $script:ProjectRoot $relative;$target=Join-Path $destinationPath $relative
        [IO.Directory]::CreateDirectory((Split-Path -Parent $target))|Out-Null
        Copy-Item -LiteralPath $source -Destination $target
        if((Get-FileHash -LiteralPath $source).Hash -ne (Get-FileHash -LiteralPath $target).Hash){throw "PACKAGE_HASH_MISMATCH $relative"}
    }
    Write-Output "EDITOR_SOURCE_PACKAGE_NOT_STANDALONE $destinationPath"
    exit 0
} catch {Write-Output "PACKAGE_FAIL $_";exit 1}
