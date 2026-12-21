using Godot;
using GeXingzhou.Domain;
using System.Security.Cryptography;

public partial class SmokeHarness
{
    private static string PracticeRoot(GameSession s) => ProjectSettings.GlobalizePath("res://test-output/");
    private static void RequireTestPath(GameSession s, string path)
    {
        Require(path.StartsWith(PracticeRoot(s), StringComparison.OrdinalIgnoreCase), "PracticeV6 fixture outside test-output: " + path);
    }
    private static void ClearPracticeDirs(GameSession s)
    {
        foreach (var dir in new[] { s.SaveDirectory, s.V5Directory, s.CombatSaveDirectory })
        {
            RequireTestPath(s, dir);
            if (System.IO.Directory.Exists(dir)) System.IO.Directory.Delete(dir, true);
        }
    }
    private static void SeedLegacyCombat(GameSession s)
    {
        var legacyCatalog = s.LegacyCombatCatalog ?? throw new Exception("Legacy combat catalog missing");
        var legacy = CombatProgress.New(legacyCatalog);
        foreach (var wave in legacyCatalog.Waves) legacy = legacy.Reward(wave.Id, legacyCatalog);
        Require(new CombatRepository(s.CombatSaveDirectory, legacyCatalog).Save(legacy).Success, "Legacy combat seed failed");
    }
    private async Task<BootMenu> PracticeBoot()
    {
        var boot = GD.Load<PackedScene>("res://scenes/Boot.tscn").Instantiate<BootMenu>();
        AddChild(boot); await Frames(2); return boot;
    }
    private async Task ClickCombatFromBoot(BootMenu boot, bool expectScene)
    {
        var button = boot.GetNode<Button>("MenuScroll/Menu/CombatButton");
        Require(button.Visible && !button.Disabled, "Combat button unavailable from boot");
        GetTree().CurrentScene = null;
        button.EmitSignal(Button.SignalName.Pressed);
        await Frames(8);
        if (expectScene) Require(GetTree().CurrentScene is CombatDemo, "Independent practice did not enter CombatDemo");
        else Require(GetTree().CurrentScene == null, "Blocked independent practice changed scene");
    }

    private async Task PracticeV6Checks()
    {
        var session = GetNode<GameSession>("/root/GameSession");
        Require(session.SaveDirectory.Replace('\\', '/').EndsWith("/v6", StringComparison.Ordinal), "Runtime save root is not v6");
        Require(session.V5Directory.Replace('\\', '/').EndsWith("/v5", StringComparison.Ordinal), "Runtime v5 directory missing");
        Require(session.CombatSaveDirectory.Replace('\\', '/').EndsWith("/combat-v1", StringComparison.Ordinal), "Runtime legacy combat directory missing");
        ClearPracticeDirs(session);

        // A. 存在旧 v5 自动档、没有 v6：独立练习入口必须阻断且不改旧档
        RequireTestPath(session, session.V5Directory);
        System.IO.Directory.CreateDirectory(session.V5Directory);
        var v5Snapshot = SaveV5Codec.CreateNew(session.Options, session.Navigation);
        var v5Repo = new SaveRepository(session.V5Directory, "auto", new SaveV5Codec(session.Navigation));
        Require(v5Repo.Save(v5Snapshot).Success, "V5 auto seed failed");
        var v5Path = System.IO.Path.Combine(session.V5Directory, "save.json");
        var v5Bytes = System.IO.File.ReadAllBytes(v5Path);
        var boot = await PracticeBoot();
        await ClickCombatFromBoot(boot, false);
        var bootMessage = boot.GetNode<Label>("MenuScroll/Menu/Message");
        Require(bootMessage.Text == "主菜单先复制升级旧进度，再进入独立练习。", "Blocked old-save message wrong: " + bootMessage.Text);
        Require(session.Saves.Load().Status == LoadStatus.NotFound && System.IO.File.ReadAllBytes(v5Path).SequenceEqual(v5Bytes), "Blocked practice wrote v6 or changed v5");
        Require(!System.IO.File.Exists(System.IO.Path.Combine(session.SaveDirectory, "growth-import.json")), "Blocked practice wrote marker");
        boot.Free(); await Frames(2);
        GD.Print("PRACTICE_V6_PASS BlockedOld");

        // A2. 存在损坏旧 v5 自动档、没有 v6：独立练习入口阻断并沿用损坏旧档自己的读取错误
        session.EnterMainMenu();
        ClearPracticeDirs(session);
        System.IO.Directory.CreateDirectory(session.V5Directory);
        var corruptV5Path = System.IO.Path.Combine(session.V5Directory, "save.json");
        System.IO.File.WriteAllText(corruptV5Path, "{corrupt v5");
        var corruptV5Bytes = System.IO.File.ReadAllBytes(corruptV5Path);
        boot = await PracticeBoot();
        await ClickCombatFromBoot(boot, false);
        bootMessage = boot.GetNode<Label>("MenuScroll/Menu/Message");
        Require(bootMessage.Text == "存档无法解析，原档已保留。", "Blocked corrupt old-save message wrong: " + bootMessage.Text);
        Require(session.Saves.Load().Status == LoadStatus.NotFound && System.IO.File.ReadAllBytes(corruptV5Path).SequenceEqual(corruptV5Bytes), "Blocked corrupt practice wrote v6 or changed v5");
        Require(!System.IO.File.Exists(System.IO.Path.Combine(session.SaveDirectory, "growth-import.json")), "Blocked corrupt practice wrote marker");
        boot.Free(); await Frames(2);
        GD.Print("PRACTICE_V6_PASS BlockedCorrupt");

        // B. 全新状态从 BootMenu 进入独立练习：首波前不写槽，首次成长保存写 v6 自动槽
        ClearPracticeDirs(session);
        boot = await PracticeBoot();
        await ClickCombatFromBoot(boot, true);
        var demo = (CombatDemo)GetTree().CurrentScene!;
        Require(session.Saves.Load().Status == LoadStatus.NotFound, "Fresh practice wrote save before first wave");
        Require(demo.Screen == "prepare" && demo.Progress.Experience == 0 && demo.Progress.Completed.Count == 0, "Fresh practice progress wrong");
        var freshMessage = demo.GetNode<Label>("Prepare/Footer/Content/Message");
        Require(freshMessage.Text == "", "Fresh practice showed unexpected notice: " + freshMessage.Text);
        Require(session.TakeGrowthImportNotice() is null or "", "Unexpected growth notice in fresh practice");
        var markerPath = System.IO.Path.Combine(session.SaveDirectory, "growth-import.json");
        Require(!System.IO.File.Exists(markerPath), "Fresh practice wrote marker before first save");
        Require(demo.StartWave(), "Fresh practice could not start");
        demo.Match!.Enemies[0].ReceiveHit(demo.Match.Player, demo.Catalog.Move("light1") with { Power = 1000 });
        await WaitUntil(() => demo.Screen == "result", "Fresh practice result");
        var saved = session.Saves.Load();
        Require(saved.Status == LoadStatus.Loaded && saved.Snapshot!.SchemaVersion == 6 && saved.Snapshot.ContentVersion == "vs01-0.6" &&
            saved.Snapshot.Growth!.ContentVersion == "combat-0.2" && saved.Snapshot.Growth.Completed.SequenceEqual(new[] { "a1" }) &&
            saved.Snapshot.Growth.Experience == 50, "Fresh practice did not save v6 growth");
        Require(System.IO.File.Exists(markerPath), "Fresh practice did not write import marker");
        using (var marker = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(markerPath)))
            Require(marker.RootElement.GetProperty("result").GetString() == "none", "Fresh practice marker should be none");
        GetTree().CurrentScene = null; demo.Free(); boot.Free(); await Frames(2);
        GD.Print("PRACTICE_V6_PASS FreshFirstSave");

        // C. v5 自动档 + 旧 combat-v1 完整六波：主菜单确认升级，成长导入，旧文件只读
        session.EnterMainMenu();
        ClearPracticeDirs(session);
        System.IO.Directory.CreateDirectory(session.V5Directory);
        Require(v5Repo.Save(v5Snapshot).Success, "V5 upgrade seed failed");
        v5Bytes = System.IO.File.ReadAllBytes(v5Path);
        SeedLegacyCombat(session);
        var legacyPath = System.IO.Path.Combine(session.CombatSaveDirectory, "save.json");
        var legacyBytes = System.IO.File.ReadAllBytes(legacyPath);
        var legacyHash = Convert.ToHexString(SHA256.HashData(legacyBytes)).ToLowerInvariant();
        boot = await PracticeBoot();
        var upgrade = boot.GetNode<Button>("MenuScroll/Menu/LegacyAutoUpgradeButton");
        Require(upgrade.Visible && !upgrade.Disabled && upgrade.Text.Contains("v5"), "V5 auto upgrade button not shown");
        upgrade.EmitSignal(Button.SignalName.Pressed); await Frames(2);
        var choices = boot.GetNode<ChoiceController>("Choices");
        Require(choices.IsOpen && choices.GetNode<Label>("Panel/Content/Title").Text == "将v5进度复制到探索与战斗成长v6？旧文件只读保留，独立练习成长会并入副本。", "V5 upgrade prompt wrong");
        GetTree().CurrentScene = null; choices.HandleKey(Key.E); await Frames(10);
        Require(GetTree().CurrentScene is MainView, "V5 upgrade did not enter MainView");
        var upgraded = session.Saves.Load();
        Require(upgraded.Status == LoadStatus.Loaded && upgraded.Snapshot!.SchemaVersion == 6 && upgraded.Snapshot.ContentVersion == "vs01-0.6", "Upgraded save not v6");
        var growth = upgraded.Snapshot!.Growth!;
        var catalog = session.CombatCatalog!;
        Require(growth.Completed.SequenceEqual(new[] { "a1", "a2", "b1", "b2", "c1", "c2" }) && growth.Experience == 850 &&
            catalog.Level(growth.Experience) == 8 && !growth.CompletedRun && growth.LastWave == "d1" &&
            growth.Validate(catalog) == null, "Upgraded growth import wrong");
        Require(System.IO.File.ReadAllBytes(v5Path).SequenceEqual(v5Bytes), "V5 upgrade changed old v5 file");
        Require(System.IO.File.ReadAllBytes(legacyPath).SequenceEqual(legacyBytes), "V5 upgrade changed old combat file");
        Require(System.IO.File.Exists(markerPath), "Import marker missing after upgrade");
        using (var marker = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(markerPath)))
        {
            var root = marker.RootElement;
            Require(root.GetProperty("schema_version").GetInt32() == 1 && root.GetProperty("source").GetString() == "combat-v1" &&
                root.GetProperty("source_sha256").GetString() == legacyHash && root.GetProperty("content_version").GetString() == "combat-0.1" &&
                root.GetProperty("result").GetString() == "imported" && root.GetProperty("completed_count").GetInt32() == 6 &&
                root.GetProperty("experience").GetInt32() == 850, "Import marker fields wrong");
        }
        Require(session.TakeGrowthImportNotice() == "", "MainView did not consume growth import notice");
        var mainView = (MainView)GetTree().CurrentScene!;
        Require(mainView.GetNode<Label>("Notice").Text == "成长：" + CombatGrowthImporter.ImportedNotice, "MainView did not show growth import notice: " + mainView.GetNode<Label>("Notice").Text);
        GetTree().CurrentScene = null; mainView.Free(); boot.Free(); await Frames(2);
        GD.Print("PRACTICE_V6_PASS UpgradeImport");

        // D. 非法旧 combat-v1 + v5 升级：不阻断，初始成长，提示无效，标记 invalid
        session.EnterMainMenu();
        ClearPracticeDirs(session);
        System.IO.Directory.CreateDirectory(session.V5Directory);
        Require(v5Repo.Save(v5Snapshot).Success, "Invalid import v5 seed failed");
        System.IO.Directory.CreateDirectory(session.CombatSaveDirectory);
        var invalidPath = System.IO.Path.Combine(session.CombatSaveDirectory, "save.json");
        System.IO.File.WriteAllText(invalidPath, "{broken legacy combat");
        var invalidBytes = System.IO.File.ReadAllBytes(invalidPath);
        boot = await PracticeBoot();
        upgrade = boot.GetNode<Button>("MenuScroll/Menu/LegacyAutoUpgradeButton");
        upgrade.EmitSignal(Button.SignalName.Pressed); await Frames(2);
        choices = boot.GetNode<ChoiceController>("Choices");
        GetTree().CurrentScene = null; choices.HandleKey(Key.E); await Frames(10);
        Require(GetTree().CurrentScene is MainView, "Invalid import upgrade blocked MainView");
        upgraded = session.Saves.Load();
        Require(upgraded.Status == LoadStatus.Loaded && upgraded.Snapshot!.Growth!.Completed.Count == 0 && upgraded.Snapshot.Growth.Experience == 0, "Invalid import did not fall back to initial growth");
        Require(System.IO.File.ReadAllBytes(invalidPath).SequenceEqual(invalidBytes), "Invalid import changed old corrupt file");
        using (var marker = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(markerPath)))
            Require(marker.RootElement.GetProperty("result").GetString() == "invalid" && marker.RootElement.GetProperty("completed_count").GetInt32() == 0, "Invalid import marker wrong");
        Require(session.TakeGrowthImportNotice() == "", "MainView did not consume invalid import notice");
        mainView = (MainView)GetTree().CurrentScene!;
        Require(mainView.GetNode<Label>("Notice").Text == "成长：" + CombatGrowthImporter.InvalidNotice, "MainView did not show invalid import notice: " + mainView.GetNode<Label>("Notice").Text);
        GetTree().CurrentScene = null; mainView.Free(); boot.Free(); await Frames(2);
        GD.Print("PRACTICE_V6_PASS InvalidImport");

        // D2. 旧 combat-v1 暂时读不出来：不阻断、本次用初始成长并提示，下次存档重试导入并写标记
        session.EnterMainMenu();
        ClearPracticeDirs(session);
        SeedLegacyCombat(session);
        var retryLegacyPath = System.IO.Path.Combine(session.CombatSaveDirectory, "save.json");
        var retryLegacyBytes = System.IO.File.ReadAllBytes(retryLegacyPath);
        const string retryMessage = "旧独立练习档暂时读不出来，本次先用初始成长，下次保存重试。";
        var retryLock = new System.IO.FileStream(retryLegacyPath, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.None);
        try
        {
            boot = await PracticeBoot();
            await ClickCombatFromBoot(boot, true);
            demo = (CombatDemo)GetTree().CurrentScene!;
            Require(demo.Screen == "prepare" && demo.Progress.Experience == 0 && demo.Progress.Completed.Count == 0, "Retry practice did not start with initial growth");
            Require(demo.GetNode<Label>("Prepare/Footer/Content/Message").Text == retryMessage, "Retry practice notice wrong: " + demo.GetNode<Label>("Prepare/Footer/Content/Message").Text);
            Require(session.TakeGrowthImportNotice() == "", "CombatDemo did not consume retry notice");
            Require(session.Saves.Load().Status == LoadStatus.NotFound, "Retry practice wrote v6 save before first wave");
            Require(!System.IO.File.Exists(markerPath), "Retry practice wrote marker before first save");
            Require(demo.StartWave(), "Retry practice could not start wave while legacy file locked");
            var firstRetrySave = session.Saves.Load();
            Require(firstRetrySave.Status == LoadStatus.Loaded && firstRetrySave.Snapshot!.Growth!.Experience == 0 && firstRetrySave.Snapshot.Growth.Completed.Count == 0, "Retry first save did not write initial growth");
            Require(!System.IO.File.Exists(markerPath), "Retry first save wrote marker while legacy file locked");
            retryLock.Dispose();
            demo.Match!.Enemies[0].ReceiveHit(demo.Match.Player, demo.Catalog.Move("light1") with { Power = 1000 });
            await WaitUntil(() => demo.Screen == "result", "Retry import result");
        }
        finally
        {
            retryLock.Dispose();
        }
        Require(session.TakeGrowthImportNotice() == "", "CombatDemo did not consume retry import notice");
        Require(demo.GetNode<Label>("Result/Panel/Scroll/Content/Message").Text == CombatGrowthImporter.ImportedNotice, "Retry import result notice wrong: " + demo.GetNode<Label>("Result/Panel/Scroll/Content/Message").Text);
        Require(demo.Progress.Experience == 850, "Retry import did not refresh demo progress: " + demo.Progress.Experience);
        var retriedSave = session.Saves.Load();
        var retriedGrowth = retriedSave.Snapshot!.Growth!;
        Require(retriedSave.Status == LoadStatus.Loaded && retriedGrowth.Completed.SequenceEqual(new[] { "a1", "a2", "b1", "b2", "c1", "c2" }) &&
            retriedGrowth.Experience == 850 && catalog.Level(retriedGrowth.Experience) == 8, "Retry import growth wrong");
        Require(System.IO.File.ReadAllBytes(retryLegacyPath).SequenceEqual(retryLegacyBytes), "Retry import changed old combat file");
        Require(System.IO.File.Exists(markerPath), "Retry import marker missing");
        using (var marker = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(markerPath)))
        {
            var root = marker.RootElement;
            Require(root.GetProperty("result").GetString() == "imported" && root.GetProperty("completed_count").GetInt32() == 6 &&
                root.GetProperty("experience").GetInt32() == 850, "Retry import marker fields wrong");
        }
        GetTree().CurrentScene = null; demo.Free(); boot.Free(); await Frames(2);
        session.EnterMainMenu();

        // D3. 延迟重试读到 0 波旧档：不得用旧成长回退当前已保存的 a1/50，保留当前成长后仅写标记并提示
        session.EnterMainMenu();
        ClearPracticeDirs(session);
        var keepLegacyCatalog = session.LegacyCombatCatalog ?? throw new Exception("Legacy combat catalog missing");
        Require(new CombatRepository(session.CombatSaveDirectory, keepLegacyCatalog).Save(CombatProgress.New(keepLegacyCatalog)).Success, "Empty legacy combat seed failed");
        var keepLegacyPath = System.IO.Path.Combine(session.CombatSaveDirectory, "save.json");
        var keepLegacyBytes = System.IO.File.ReadAllBytes(keepLegacyPath);
        var keepLock = new System.IO.FileStream(keepLegacyPath, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.None);
        BootMenu? keepBoot = null;
        CombatDemo? keepDemo = null;
        try
        {
            keepBoot = await PracticeBoot();
            await ClickCombatFromBoot(keepBoot, true);
            keepDemo = (CombatDemo)GetTree().CurrentScene!;
            Require(keepDemo.Screen == "prepare" && keepDemo.Progress.Experience == 0 && keepDemo.Progress.Completed.Count == 0, "Deferred retry practice did not start with initial growth");
            Require(keepDemo.GetNode<Label>("Prepare/Footer/Content/Message").Text == retryMessage, "Deferred retry practice notice wrong: " + keepDemo.GetNode<Label>("Prepare/Footer/Content/Message").Text);
            Require(session.TakeGrowthImportNotice() == "", "CombatDemo did not consume retry notice");
            Require(session.Saves.Load().Status == LoadStatus.NotFound, "Deferred retry practice wrote v6 save before first wave");
            Require(!System.IO.File.Exists(markerPath), "Deferred retry practice wrote marker before first save");
            Require(keepDemo.StartWave(), "Deferred retry practice could not start wave while legacy file locked");
            keepDemo.Match!.Enemies[0].ReceiveHit(keepDemo.Match.Player, keepDemo.Catalog.Move("light1") with { Power = 1000 });
            await WaitUntil(() => keepDemo.Screen == "result", "Deferred retry result");
            Require(keepDemo.Progress.Completed.SequenceEqual(new[] { "a1" }) && keepDemo.Progress.Experience == 50, "Deferred retry first wave progress wrong: " + keepDemo.Progress.Experience);
            var lockedSave = session.Saves.Load();
            Require(lockedSave.Status == LoadStatus.Loaded && lockedSave.Snapshot!.Growth!.Completed.SequenceEqual(new[] { "a1" }) && lockedSave.Snapshot.Growth.Experience == 50, "Deferred retry first wave did not save a1/50");
            Require(!System.IO.File.Exists(markerPath), "Deferred retry wrote marker while legacy file locked");
            keepLock.Dispose();
            keepDemo.ReturnToPreparation();
            Require(keepDemo.StartWave(), "Deferred retry could not start next wave");
            Require(keepDemo.Progress.Completed.SequenceEqual(new[] { "a1" }) && keepDemo.Progress.Experience == 50, "Deferred retry regressed demo progress: " + keepDemo.Progress.Experience);
            var mergedSave = session.Saves.Load();
            Require(mergedSave.Status == LoadStatus.Loaded && mergedSave.Snapshot!.Growth!.Completed.SequenceEqual(new[] { "a1" }) && mergedSave.Snapshot.Growth.Experience == 50, "Deferred retry regressed saved growth");
            Require(System.IO.File.Exists(markerPath), "Deferred retry marker missing");
            using (var marker = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(markerPath)))
            {
                var root = marker.RootElement;
                Require(root.GetProperty("result").GetString() == "imported" && root.GetProperty("completed_count").GetInt32() == 0 &&
                    root.GetProperty("experience").GetInt32() == 0, "Deferred retry marker fields wrong");
            }
            Require(System.IO.File.ReadAllBytes(keepLegacyPath).SequenceEqual(keepLegacyBytes), "Deferred retry changed old combat file");
            keepDemo.ReturnToPreparation();
            Require(keepDemo.GetNode<Label>("Prepare/Footer/Content/Message").Text == CombatGrowthImporter.ImportedNotice, "Deferred retry notice not shown in preparation: " + keepDemo.GetNode<Label>("Prepare/Footer/Content/Message").Text);
            Require(session.TakeGrowthImportNotice() == "", "CombatDemo did not consume deferred retry notice");
        }
        finally
        {
            keepLock.Dispose();
            GetTree().CurrentScene = null; keepDemo?.Free(); keepBoot?.Free(); await Frames(2);
            session.EnterMainMenu();
        }
        GD.Print("PRACTICE_V6_PASS RetryImport");

        // E. 已有 v6 / 手动档时再次进入独立练习：读取现有 v6 自动槽，不重写自动槽或保留副本
        session.EnterMainMenu();
        ClearPracticeDirs(session);
        var existing = CombatProgress.New(catalog);
        foreach (var wave in catalog.Waves.Take(4)) existing = existing.Reward(wave.Id, catalog);
        Require(session.EnsurePracticeSnapshot() == null, "Existing snapshot fixture failed");
        Require(session.SaveCombatGrowth(existing).Success, "Existing v6 seed save failed");
        session.EnterMainMenu();
        var existingSavePath = System.IO.Path.Combine(session.SaveDirectory, "save.json");
        var existingSaveBytes = System.IO.File.ReadAllBytes(existingSavePath);
        var preservedBefore = System.IO.Directory.GetFiles(session.SaveDirectory, "preserved-*").Select(System.IO.Path.GetFileName).OrderBy(name => name, StringComparer.Ordinal).ToArray();
        boot = await PracticeBoot();
        await ClickCombatFromBoot(boot, true);
        demo = (CombatDemo)GetTree().CurrentScene!;
        Require(demo.Progress.Experience == existing.Experience && demo.Progress.Completed.SequenceEqual(existing.Completed), "Independent practice did not read existing v6 growth");
        Require(System.IO.File.ReadAllBytes(existingSavePath).SequenceEqual(existingSaveBytes), "Independent practice rewrote existing v6 auto save");
        var preservedAfter = System.IO.Directory.GetFiles(session.SaveDirectory, "preserved-*").Select(System.IO.Path.GetFileName).OrderBy(name => name, StringComparer.Ordinal).ToArray();
        Require(preservedAfter.SequenceEqual(preservedBefore), "Independent practice created or changed preserved copies");
        GetTree().CurrentScene = null; demo.Free(); boot.Free(); await Frames(2);
        GD.Print("PRACTICE_V6_PASS ExistingSave");

        // F. 已有 v6 自动槽时 BootMenu 仍提供继续入口
        boot = await PracticeBoot();
        var resume = boot.GetNode<Button>("MenuScroll/Menu/AutoResumeButton");
        Require(resume.Visible && !resume.Disabled, "Existing v6 auto resume unavailable");
        boot.Free(); await Frames(2);
        session.EnterMainMenu();
        GD.Print("PRACTICE_V6_PASS BlockedOld BlockedCorrupt FreshFirstSave UpgradeImport InvalidImport RetryImport ExistingSave");
    }
}
