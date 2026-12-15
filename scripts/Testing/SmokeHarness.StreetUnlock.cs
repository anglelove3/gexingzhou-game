using Godot;
using GeXingzhou.Domain;

public partial class SmokeHarness
{
    private async Task StreetUnlockChecks()
    {
        var session = GetNode<GameSession>("/root/GameSession");
        session.SetOptions(session.Options with { TextSpeed = 0, ReducedMotion = true }, false);
        session.NewGame();
        Require(session.Restore(JournalCompletedSnapshot(session.Options) with
        {
            SceneId = "convenience_street", PlayerPosition = new(550, 520)
        }).Success, "Could not initialize a completed story");
        Require(session.SaveCheckpoint().Success, "Could not seed the completed street checkpoint");
        var catalog = CombatCatalog.Parse(Godot.FileAccess.GetFileAsString("res://content/combat/combat.json"));
        var combatDirectory = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(session.SaveDirectory)!, "combat-v1");
        Require(new CombatRepository(combatDirectory, catalog).Save(CombatProgress.New(catalog)).Success,
            "Could not seed an empty independent practice progress");
        var combatPath = System.IO.Path.Combine(combatDirectory, "save.json");
        var main = GD.Load<PackedScene>("res://scenes/Main.tscn").Instantiate<MainView>();
        AddChild(main);
        await Frames(4);
        main.SliceEnd.Close();

        Interactable Node(string id) => main.World.GetTarget(id) ?? throw new Exception("Missing duel node " + id);
        StoryBout Win(string opponentId) => new()
        {
            Mode = "street_duel", OpponentId = opponentId, WaveId = StoryOpponents.WaveId(opponentId),
            WeaponId = "wraps", Result = CombatResult.Won, Seconds = 12.5, Health = 80, Attacks = 7, Hits = 5
        };
        async Task DuelAt(string nodeId, float x, string opponentId, string waveId, string name, float left, float right)
        {
            main.World.Player.Position = new(x, 520);
            await Frames(19);
            Require(main.World.Interactions.SelectedId == nodeId, "The spot must be selectable: " + nodeId);
            KeyPress(Key.E);
            await Frames(3);
            await Choose(main, 0);
            Require(main.Dialogue.IsOpen, "The duel introduction must open: " + nodeId);
            await Finish(main);
            var duel = main.GetNodeOrNull<CombatDemo>("StreetDuel");
            Require(duel?.Match is { } && duel!.Match!.Wave.Id == waveId, "Wrong wave for " + nodeId);
            var match = duel!.Match!;
            Require(match.Enemies[0].Name == name, "Wrong nickname for " + nodeId);
            Require(match.Player.X >= left && match.Player.X <= right && match.Player.Y is >= 458 and <= 552,
                "The duel must start inside its own area: " + nodeId);
            Require(match.Enemies.All(e => e.X >= left && e.X <= right && e.Y is >= 458 and <= 552),
                "Every opponent must start inside the area: " + nodeId);
            KeyPress(Key.Escape);
            await Frames(3);
            Require(main.GetNodeOrNull<CombatDemo>("StreetDuel") == null, "The duel must settle on Escape: " + nodeId);
            await Finish(main);
        }

        Require(Node("street-duel") is { IsActive: true, Visible: true }, "The quick fighter must be available after the ending");
        foreach (var id in new[] { "street-duel-guard", "street-duel-roamer", "street-duel-leader" })
            Require(Node(id) is { IsActive: false, Visible: false }, "Locked opponent must stay hidden: " + id);
        Require(main.World.GetTargets().Count(t => t.ActionId == "street.duel") == 4, "The street must expose four duel spots");

        Require(session.RecordBout(Win(StoryOpponents.Quick)).Success, "Could not record the quick win");
        await Frames(3);
        Require(Node("street-duel-guard") is { IsActive: true, Visible: true }, "Beating the quick fighter must bring the guard");
        Require(Node("street-duel-roamer") is { IsActive: false }, "The roamer must wait for the guard");
        Require(Node("street-duel-leader") is { IsActive: false }, "The leader must wait for the guard");

        Require(session.RecordBout(Win(StoryOpponents.Guard)).Success, "Could not record the guard win");
        await Frames(3);
        Require(Node("street-duel-roamer") is { IsActive: true, Visible: true } && Node("street-duel-leader") is { IsActive: true, Visible: true },
            "Beating the guard must bring the roamer and the leader");
        Require(session.Snapshot.Bouts!.Count == 2 && session.Saves.Load().Snapshot!.Bouts!.Count == 2, "Unlock bouts must be persisted");

        await DuelAt("street-duel-guard", 1010, StoryOpponents.Guard, "b1", "钟不动", 900, 1120);
        var guardBytes = System.IO.File.ReadAllBytes(combatPath);
        await DuelAt("street-duel-roamer", 300, StoryOpponents.Roamer, "b2", "泥鳅", 120, 340);
        await DuelAt("street-duel-leader", 1360, StoryOpponents.Leader, "c2", "周哥", 1240, 1460);
        Require(guardBytes.SequenceEqual(System.IO.File.ReadAllBytes(combatPath)),
            "Escaping without a win must not touch the practice save");

        var unlockedBout = session.Snapshot.Bouts!.Count;
        await Frames(20);
        main.World.Player.Position = new(1010, 520);
        await Frames(19);
        KeyPress(Key.E);
        await Frames(3);
        await Choose(main, 0);
        await Finish(main);
        var guardDuel = main.GetNodeOrNull<CombatDemo>("StreetDuel");
        Require(guardDuel?.Match is { Wave.Id: "b1" }, "The guard bout must start");
        var guardEnemy = guardDuel!.Match!.Enemies[0];
        guardEnemy.Cooldown = 900;
        guardEnemy.ReceiveHit(guardDuel.Match.Player, guardDuel.Catalog.Move("light1") with { Power = 100 });
        Require(guardEnemy.Health == 0, "The locked-wave bout must actually be won");
        await Frames(6);
        await Finish(main);
        Require(session.Snapshot.Bouts!.Count == unlockedBout + 1 && !session.Snapshot.Bouts!.Last().GrowthCredited,
            "A locked wave win must not be credited");
        Require(guardBytes.SequenceEqual(System.IO.File.ReadAllBytes(combatPath)), "A locked wave win must not rewrite the practice save");

        main = await Restart(main);
        Require(main.World.GetTarget("street-duel-leader") is { IsActive: true } && main.GetNodeOrNull<CombatDemo>("StreetDuel") == null,
            "Unlocked spots must survive a reload");
        main.Free();
        await Frames(2);
    }
}
