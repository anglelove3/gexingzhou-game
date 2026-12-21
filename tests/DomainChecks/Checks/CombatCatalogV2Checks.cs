using GeXingzhou.Domain;
using System.Text.Json.Nodes;

namespace GeXingzhou.DomainChecks;

public static class CombatCatalogV2Checks
{
    private static void ThrowsWith(Action action, string message)
    {
        try { action(); }
        catch (ArgumentException ex)
        {
            if (ex.Message == message) return;
            throw new Exception($"Expected \"{message}\" but got \"{ex.Message}\".");
        }
        throw new Exception($"Expected ArgumentException \"{message}\" but nothing was thrown.");
    }

    public static void Register(List<(string, string, Action)> tests)
    {
        tests.Add(("CombatCatalogV2", "CatalogShapeAndGrowth", () =>
        {
            var c = CombatChecks.Catalog();
            Check.Equal("combat-0.2", c.Version);
            Check.Equal("combat-punch-kick-0.2", c.BalanceVersion);
            Check.True(c.SplitControls && c.ImpactFeedback);
            Check.Equal(6, c.Enemies.Count); Check.Equal(8, c.Waves.Count);
            Check.Equal(10, c.Levels.Length); Check.Equal(0, c.Levels[0]); Check.Equal(1170, c.Levels[^1]); Check.Equal(1170, c.ExperienceCap);
            Check.Equal(9, c.Items.Count); Check.Equal(9, c.Moves.Count);
            var p = CombatProgress.New(c);
            foreach (var wave in c.Waves) p = p.Reward(wave.Id, c);
            p = p.Equip("stick", c).Equip("padded", c).Equip("steady", c);
            var full = c.Stats(p);
            Check.Equal(190, full.Health); Check.Equal(28, full.Attack); Check.Equal(35, full.Defense); Check.Equal(136, full.Stamina);
            Check.Equal(22d, full.Recovery);
            Check.True(Math.Abs(full.MoveSpeed - 157.32) < .001);
            Check.True(Math.Abs(full.DodgeSeconds - .28) < 1e-9);
            Check.Equal(16, c.Stats(CombatProgress.New(c)).Defense);
            Check.Equal(-2, c.Item("wraps").Attack);
            Check.Equal(-3, c.Item("gloves").Attack);
            Check.Equal(5, c.Item("stick").Attack);
            Check.Equal(16, c.Item("canvas").Stamina);
            Check.Equal(18, c.Item("padded").Defense);
            Check.Equal(-12, c.Item("light").Health);
            Check.Equal("提高走位速度，最大生命降低12点。", c.Item("light").Description);
        }));
        tests.Add(("CombatCatalogV2", "ExperienceBudgetAndLevels", () =>
        {
            var c = CombatChecks.Catalog();
            Check.Equal(1170, c.Waves.Sum(w => w.Experience));
            Check.Equal("a1,a2,b1,b2,c1,c2,d1,d2", string.Join(",", c.Waves.Select(w => w.Id)));
            Check.Equal("50,60,110,130,220,280,150,170", string.Join(",", c.Waves.Select(w => w.Experience)));
            var p = CombatProgress.New(c); var levels = new List<int>();
            foreach (var wave in c.Waves) { p = p.Reward(wave.Id, c); levels.Add(c.Level(p.Experience)); }
            Check.Equal("2,2,4,5,6,8,9,10", string.Join(",", levels));
            Check.Equal(1170, p.Experience); Check.Equal(10, c.Level(p.Experience));
            Check.Equal(10, c.Level(int.MaxValue)); Check.Equal(1, c.Level(-5));
            var two = c.BaseStats(50);
            Check.Equal(110, two.Health); Check.Equal(15, two.Attack); Check.Equal(9, two.Defense); Check.Equal(104, two.Stamina);
        }));
        tests.Add(("CombatCatalogV2", "DifficultyCatalog", () =>
        {
            var c = CombatChecks.Catalog();
            Check.Equal("story,standard,challenge", string.Join(",", c.Difficulties.Select(d => d.Id)));
            Check.Equal("故事,标准,挑战", string.Join(",", c.Difficulties.Select(d => d.Name)));
            foreach (var d in new[] { c.ResolveDifficulty(null), c.ResolveDifficulty(""), c.ResolveDifficulty("standard") })
                Check.True(d.Id == "standard" && d.DamageTaken == 1 && d.EnemyHealth == 1 && d.EnemyAttack == 1 && d.WarningScale == 1 && d.IntervalScale == 1 && d.GuardFramesScale == 1 && d.PermitGapScale == 1 && d.RetreatScale == 1, "标准档八项必须全为 1");
            var story = c.Difficulty("story");
            Check.True(story.DamageTaken == .6 && story.EnemyHealth == .9 && story.EnemyAttack == .85 && story.WarningScale == 1.3 && story.IntervalScale == 1.25 && story.GuardFramesScale == 1.15 && story.PermitGapScale == 1.2 && story.RetreatScale == 1.1, "故事档初值与规格 §3.2 不一致");
            var challenge = c.Difficulty("challenge");
            Check.True(challenge.DamageTaken == 1.55 && challenge.EnemyHealth == 1.4 && challenge.EnemyAttack == 1.15 && challenge.WarningScale == .85 && challenge.IntervalScale == .85 && challenge.GuardFramesScale == .9 && challenge.PermitGapScale == .8 && challenge.RetreatScale == .9, "挑战档初值与规格 §3.2 不一致");
            ThrowsWith(() => c.Difficulty("x"), "未知难度 x");
            ThrowsWith(() => c.ResolveDifficulty("x"), "未知难度 x");
            void Reject(Action<JsonNode> mutate)
            {
                var node = JsonNode.Parse(c.SourceJson)!; mutate(node);
                ThrowsWith(() => CombatCatalog.Parse(node.ToJsonString()), "难度配置异常。");
            }
            Reject(n => n["difficulties"]!.AsArray().RemoveAt(0));
            Reject(n => n.AsObject().Remove("difficulties"));
            Reject(n => n["difficulties"]![1]!["warningScale"] = 1.01);
            Reject(n => n["difficulties"]![0]!["damageTaken"] = 2.1);
            Reject(n => n["difficulties"]![2]!["id"] = "story");
            Reject(n => n["difficulties"]![0] = null);
        }));
        tests.Add(("CombatCatalogV2", "EncounterCatalog", () =>
        {
            var c = CombatChecks.Catalog();
            var encounter = c.Encounter("field_conflict");
            Check.Equal("围挡前", encounter.Name);
            Check.Equal("guard,grabber", string.Join(",", encounter.Enemies));
            Check.Equal(0, encounter.Experience);
            Check.Equal(0, encounter.Items.Length);
            Check.True(encounter.EnemyNames != null && encounter.EnemyNames.Count == 2 && encounter.EnemyNames["guard"] == "围挡前的工头" && encounter.EnemyNames["grabber"] == "拦路的工友", "遭遇显示名缺失");
            ThrowsWith(() => c.Encounter("x"), "未知遭遇 x");
            var wave = JsonNode.Parse(c.SourceJson)!;
            wave["waves"]![0]!["enemyNames"] = new JsonObject { ["quick"] = "街边快手" };
            ThrowsWith(() => CombatCatalog.Parse(wave.ToJsonString()), "波次配置异常。");
            var clash = JsonNode.Parse(c.SourceJson)!;
            clash["encounters"]![0]!["id"] = "a1";
            ThrowsWith(() => CombatCatalog.Parse(clash.ToJsonString()), "战斗配置ID重复或缺失。");
            var duplicate = JsonNode.Parse(c.SourceJson)!;
            duplicate["encounters"]!.AsArray().Add(duplicate["encounters"]![0]!.DeepClone());
            ThrowsWith(() => CombatCatalog.Parse(duplicate.ToJsonString()), "战斗配置ID重复或缺失。");
            void Reject(Action<JsonNode> mutate)
            {
                var node = JsonNode.Parse(c.SourceJson)!; mutate(node);
                ThrowsWith(() => CombatCatalog.Parse(node.ToJsonString()), "遭遇配置异常。");
            }
            Reject(n => n.AsObject().Remove("encounters"));
            Reject(n => n["encounters"]![0]!["experience"] = 10);
            Reject(n => n["encounters"]![0]!["items"] = new JsonArray("stick"));
            Reject(n => n["encounters"]![0]!["laneBlocking"] = true);
            Reject(n => n["encounters"]![0]!["enemyNames"]!["quick"] = "局外人");
            Reject(n => n["encounters"]![0]!["enemies"] = new JsonArray("guard", "grabber", "quick", "leader"));
            Reject(n => n["encounters"]![0]!["enemies"] = new JsonArray());
            Reject(n => n["encounters"]![0]!["enemies"] = new JsonArray("guard", "nobody"));
            Reject(n => n["encounters"] = new JsonArray());
        }));
        tests.Add(("CombatCatalogV2", "LegacyAndAnyRouting", () =>
        {
            var legacyText = File.ReadAllText("content/combat/compat/combat-0.1.json");
            var currentText = File.ReadAllText("content/combat/combat.json");
            var legacy = CombatCatalog.ParseLegacy(legacyText);
            Check.Equal("combat-0.1", legacy.Version);
            Check.Equal(5, legacy.Levels.Length); Check.Equal(4, legacy.Enemies.Count); Check.Equal(6, legacy.Waves.Count);
            Check.Equal(0, legacy.Difficulties.Count); Check.Equal(0, legacy.Encounters.Count);
            var quick = legacy.Enemies.Single(e => e.Id == "quick").Behavior!;
            Check.Equal("jab", string.Join(",", quick.Attacks.Select(a => a.Kind)));
            Check.True(quick.Counterable && !quick.Guards && !quick.Roams && !quick.LaneDetour && quick.GuardFrames == 48 && quick.RecoveryFrames == 22 && quick.KnockdownThreshold == 1 && quick.StunCapFrames == 0 && quick.Rage == null, "quick 旧行为");
            var guardEnemy = legacy.Enemies.Single(e => e.Id == "guard");
            Check.Equal(72, guardEnemy.GuardFrames); Check.Equal(72, guardEnemy.Behavior!.GuardFrames);
            Check.True(guardEnemy.Behavior!.Guards && guardEnemy.Behavior.RecoveryFrames == 30 && !guardEnemy.Behavior.Counterable);
            Check.Equal("heavy", string.Join(",", guardEnemy.Behavior.Attacks.Select(a => a.Kind)));
            var roamer = legacy.Enemies.Single(e => e.Id == "roamer").Behavior!;
            Check.True(roamer.Roams && roamer.LaneDetour && !roamer.Counterable && !roamer.Guards);
            var leader = legacy.Enemies.Single(e => e.Id == "leader").Behavior!;
            Check.Equal("jab,double,heavy", string.Join(",", leader.Attacks.Select(a => a.Kind)));
            Check.Equal(18, leader.Attacks[1].SecondHitOffset ?? 0);
            Check.Equal(1.5, leader.Attacks[2].Power ?? 0);
            Check.Equal(.85, leader.Attacks[2].WarningScale ?? 0);
            Check.True(leader.KnockdownThreshold == 2 && leader.StunCapFrames == 10 && leader.Rage != null && leader.Rage!.HealthRatio == .4 && leader.Rage.IntervalScale == 1.5, "leader 旧行为");
            ThrowsWith(() => CombatCatalog.Parse(legacyText), "战斗配置结构或版本异常。");
            Check.Equal("combat-0.2", CombatCatalog.ParseAny(currentText).Version);
            Check.Equal("combat-0.1", CombatCatalog.ParseAny(legacyText).Version);
            var future = JsonNode.Parse(currentText)!; future["version"] = "combat-0.3";
            ThrowsWith(() => CombatCatalog.ParseAny(future.ToJsonString()), "战斗配置结构或版本异常。");
            ThrowsWith(() => CombatCatalog.ParseAny("{bad"), "战斗配置无法解析。");
            var missingField = JsonNode.Parse(currentText)!;
            missingField["enemies"]![0]!["behavior"]!.AsObject().Remove("roams");
            ThrowsWith(() => CombatCatalog.ParseAny(missingField.ToJsonString()), "战斗配置无法解析。");
            var missingBehavior = JsonNode.Parse(currentText)!;
            missingBehavior["enemies"]![0]!.AsObject().Remove("behavior");
            ThrowsWith(() => CombatCatalog.ParseAny(missingBehavior.ToJsonString()), "对手行为参数异常。");
        }));
        tests.Add(("CombatCatalogV2", "BehaviorValidation", () =>
        {
            var c = CombatChecks.Catalog();
            var guardEnemy = c.Enemies.Single(e => e.Id == "guard");
            Check.Equal(72, guardEnemy.GuardFrames); Check.Equal(72, guardEnemy.Behavior!.GuardFrames);
            var topWins = JsonNode.Parse(c.SourceJson)!;
            topWins["enemies"]![1]!["guardFrames"] = 48;
            topWins["enemies"]![1]!["behavior"]!["guardFrames"] = 60;
            var topGuard = CombatCatalog.Parse(topWins.ToJsonString()).Enemies.Single(e => e.Id == "guard");
            Check.Equal(60, topGuard.GuardFrames); Check.Equal(60, topGuard.Behavior!.GuardFrames);
            var only = JsonNode.Parse(c.SourceJson)!;
            only["enemies"]![1]!.AsObject().Remove("guardFrames");
            only["enemies"]![1]!["behavior"]!["guardFrames"] = 60;
            var onlyGuard = CombatCatalog.Parse(only.ToJsonString()).Enemies.Single(e => e.Id == "guard");
            Check.Equal(60, onlyGuard.GuardFrames); Check.Equal(60, onlyGuard.Behavior!.GuardFrames);
            void Reject(Action<JsonNode> mutate)
            {
                var node = JsonNode.Parse(c.SourceJson)!; mutate(node);
                ThrowsWith(() => CombatCatalog.Parse(node.ToJsonString()), "对手行为参数异常。");
            }
            Reject(n => n["enemies"]![0]!["behavior"]!["attacks"]![0]!["kind"] = "kick");
            Reject(n => n["enemies"]![0]!["behavior"]!["attacks"] = new JsonArray());
            Reject(n => n["enemies"]![1]!["behavior"]!["guardFrames"] = 0);
            Reject(n => n["enemies"]![0]!["behavior"]!["recoveryFrames"] = 0);
            Reject(n => n["enemies"]![3]!["behavior"]!["knockdownThreshold"] = 4);
            Reject(n => n["enemies"]![3]!["behavior"]!["stunCapFrames"] = 61);
            Reject(n => n["enemies"]![3]!["behavior"]!["rage"]!["healthRatio"] = 0);
            Reject(n => n["enemies"]![3]!["behavior"]!["rage"]!["intervalScale"] = 5);
            Reject(n => n["enemies"]![3]!["behavior"]!["rage"] = new JsonObject { ["healthRatio"] = .4 });
            Reject(n => n["enemies"]![0]!["behavior"]!["attacks"]![0]!["secondHitOffset"] = 10);
            Reject(n => n["enemies"]![3]!["behavior"]!["attacks"]![1]!["secondHitOffset"] = 61);
            Reject(n => n["enemies"]![0]!["behavior"]!["attacks"]![0]!["power"] = 5);
            Reject(n => n["enemies"]![3]!["behavior"]!["attacks"]![2]!["warningScale"] = .2);
            Reject(n => n["enemies"]![0]!["behavior"]!["attacks"] = new JsonArray(
                new JsonObject { ["kind"] = "jab" }, new JsonObject { ["kind"] = "jab" }, new JsonObject { ["kind"] = "jab" },
                new JsonObject { ["kind"] = "jab" }, new JsonObject { ["kind"] = "jab" }));
            foreach (var key in new[] { "attacks", "guards", "guardFrames", "recoveryFrames", "roams", "laneDetour", "counterable", "knockdownThreshold", "stunCapFrames", "rage" })
            {
                var missing = JsonNode.Parse(c.SourceJson)!;
                missing["enemies"]![0]!["behavior"]!.AsObject().Remove(key);
                ThrowsWith(() => CombatCatalog.Parse(missing.ToJsonString()), "战斗配置无法解析。");
            }
        }));
        tests.Add(("CombatCatalogV2", "StructureCountsRejected", () =>
        {
            var c = CombatChecks.Catalog();
            void Reject(Action<JsonNode> mutate)
            {
                var node = JsonNode.Parse(c.SourceJson)!; mutate(node);
                ThrowsWith(() => CombatCatalog.Parse(node.ToJsonString()), "战斗配置结构或版本异常。");
            }
            Reject(n => n["levels"]!.AsArray().RemoveAt(9));
            Reject(n => n["levels"]![5] = n["levels"]![4]!.GetValue<int>());
            Reject(n => n["enemies"]!.AsArray().RemoveAt(5));
            Reject(n => { for (int i = 0; i < 3; i++) n["waves"]!.AsArray().RemoveAt(0); });
            Reject(n => n["items"]!.AsArray().RemoveAt(0));
            ThrowsWith(() => CombatCatalog.Parse("{}"), "战斗配置结构或版本异常。");
            var move = JsonNode.Parse(c.SourceJson)!; move["moves"]![0]!["startup"] = 0;
            ThrowsWith(() => CombatCatalog.Parse(move.ToJsonString()), "招式参数异常。");
            var budget = JsonNode.Parse(c.SourceJson)!;
            budget["waves"]![0]!["experience"] = budget["waves"]![0]!["experience"]!.GetValue<int>() + 1;
            ThrowsWith(() => CombatCatalog.Parse(budget.ToJsonString()), "经验预算异常。");
            ThrowsWith(() => c.Item("x"), "未知装备 x");
            ThrowsWith(() => c.Move("x"), "未知招式 x");
            ThrowsWith(() => c.Wave("x"), "未知波次 x");
        }));
    }
}
