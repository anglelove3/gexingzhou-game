param([string]$Suite,[string]$GodotExe)
. "$PSScriptRoot/Common.ps1"
$known=@('Movement','Invitation','Hey','Soup','Memory','Slice','Resume','ResumeSeed','ResumeRead','Accessibility','Recovery','Narrative','Art','EditableWorld','EditableUi','ResponsiveUi','PolishedUi','Rest','ExperienceDialogue','ExperienceGuidance','ExperienceSoupSeat','ExperienceCoins','ExperienceAudio','ExperiencePause','ExperienceEnd','DepthMovement')
try {
    $known+=@('Community','CommunityUpgrade','CommunityRest','CommunityObservation','Street','StreetUpgrade')
    $known+='SaveUpgrade'
    $known+='DepthSeat'
    $known+='ExplorationUi'
    $known+='FinalBoundaries'
    $known+='PhoneChat'
    $known+='Journal'
    $known+=@('UiPolish','MovementPolish','CommunityPolish')
    $known+='SceneRefinement'
    $known+='StreetObservation'
    $known+='StreetLife'
    $known+='NarrativeReflection'
    $known+='RecruitDemo'
    $known+='PlaytestFeedback'
    $known+='PhoneAudio'
    $known+='MemoryInterruption'
    $known+='ModalFocus'
    $known+='Combat'
    $known+='CombatTiming'
    $known+='CombatChallenge'
    $known+='CombatImpact'
    $known+='CombatFootwork'
    $known+='CombatArea'
    $known+='StorySpar'
    $known+='StreetDuel'
    $known+='NeighborhoodEvening'
    $known+='EveningResume'
    $known+='StreetUnlock'
    $known+='CalendarUi'
    $known+='PhoneApps'
    $known+='HotelSample'
    $known+='CombatTelemetry'
    $known+='PracticeV6'
    if($Suite -and $Suite -notin $known){throw "UNKNOWN_SUITE $Suite"}
    $context=Get-ToolContext $GodotExe
    Push-Location $script:ProjectRoot
    try {
        $version=& $context.GodotExe --version
        if($LASTEXITCODE -ne 0 -or "$version" -notmatch '^4\.7\.2\.stable\.mono'){throw "GODOT_VERSION_MISMATCH $version"}
        $restore=@('restore','GeXingzhou.csproj')
        if($context.NugetSource){$restore+=@('--source',$context.NugetSource)}
        Invoke-Checked $context.DotnetExe $restore 'restore'
        Invoke-Checked $context.DotnetExe @('run','--project','tests/DomainChecks') 'domain'
        Invoke-Checked $context.DotnetExe @('build','GeXingzhou.csproj','--no-restore') 'build'
        Invoke-Checked $context.GodotExe @('--headless','--editor','--path',$script:ProjectRoot,'--import') 'import'
        if($Suite){$suites=@($Suite)}else{$suites=@('Movement','Invitation','Hey','Soup','Memory','Slice','ResumeSeed','ResumeRead','Accessibility','Recovery','Narrative','Art','EditableWorld','EditableUi','ResponsiveUi','PolishedUi','Rest','ExperienceDialogue','ExperienceGuidance','ExperienceSoupSeat','ExperienceCoins','ExperienceAudio','ExperiencePause','ExperienceEnd','DepthMovement')}
        $resumeRoot='res://test-output/verify-resume-'+[Guid]::NewGuid().ToString('N')
        if(!$Suite){$suites+='SaveUpgrade'}
        if(!$Suite){$suites+='DepthSeat'}
        if(!$Suite){$suites+='ExplorationUi'}
        if(!$Suite){$suites+='FinalBoundaries'}
        if(!$Suite){$suites+='PhoneChat'}
        if(!$Suite){$suites+='Journal'}
        if(!$Suite){$suites+=@('UiPolish','MovementPolish','CommunityPolish')}
        if(!$Suite){$suites+=@('Community','CommunityUpgrade','CommunityRest','CommunityObservation','Street','StreetUpgrade')}
        if(!$Suite){$suites+='SceneRefinement'}
        if(!$Suite){$suites+='StreetObservation'}
        if(!$Suite){$suites+='StreetLife'}
        if(!$Suite){$suites+='NarrativeReflection'}
        if(!$Suite){$suites+='RecruitDemo'}
        if(!$Suite){$suites+='PlaytestFeedback'}
        if(!$Suite){$suites+='PhoneAudio'}
        if(!$Suite){$suites+='MemoryInterruption'}
        if(!$Suite){$suites+='ModalFocus'}
        if(!$Suite){$suites+='Combat'}
        if(!$Suite){$suites+='CombatTiming'}
        if(!$Suite){$suites+='CombatChallenge'}
        if(!$Suite){$suites+='CombatImpact'}
        if(!$Suite){$suites+='CombatFootwork'}
        if(!$Suite){$suites+='CombatArea'}
        if(!$Suite){$suites+='StorySpar'}
        if(!$Suite){$suites+='StreetDuel'}
        if(!$Suite){$suites+='NeighborhoodEvening'}
        if(!$Suite){$suites+='EveningResume'}
        if(!$Suite){$suites+='StreetUnlock'}
        if(!$Suite){$suites+='CalendarUi'}
        if(!$Suite){$suites+='PhoneApps'}
        if(!$Suite){$suites+='HotelSample'}
        if(!$Suite){$suites+='CombatTelemetry'}
        if(!$Suite){$suites+='PracticeV6'}
        foreach($name in $suites) {
            $arguments=@('--headless','--fixed-fps','60','--path',$script:ProjectRoot,'res://tests/integration/Smoke.tscn','--',"--suite=$name")
            if($name -in @('ResumeSeed','ResumeRead')){$arguments+="--test-save-root=$resumeRoot"}
            if($name -in @('Combat','CombatChallenge','CombatImpact','CombatFootwork','CombatArea','StorySpar','StreetDuel','NeighborhoodEvening','EveningResume','StreetUnlock','CombatTelemetry','PracticeV6')){$arguments+="--test-save-root=$resumeRoot/$name"}
            Invoke-Checked $context.GodotExe $arguments ('suite-'+$name)
        }
        $resources=@(Get-PublicResources)
        Write-Output "VERIFY_PASS suites=$($suites.Count) public_resources=$($resources.Count)"
    } finally {Pop-Location}
    exit 0
} catch {Write-Output "VERIFY_FAIL $_";exit 1}
