using System.Text.Json;
using System.Text.Json.Serialization;

namespace GeXingzhou.Domain;

public sealed record CombatItem
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Slot { get; init; } = "";
    public string Description { get; init; } = "";
    public int Attack { get; init; }
    public int Defense { get; init; }
    public int Health { get; init; }
    public int Stamina { get; init; }
    public double Recovery { get; init; }
    public double Move { get; init; } = 1;
    public double LightTime { get; init; } = 1;
    public double AttackTime { get; init; } = 1;
    public double LightCost { get; init; } = 1;
    public double AttackCost { get; init; } = 1;
    public double Reach { get; init; } = 1;
    public double HeavyPower { get; init; } = 1;
    public double DodgeAdjustment { get; init; }
    public int ComboStaminaRestore { get; init; }
    public double GuardBreakPower { get; init; } = 1;
    public int ChargedExtraCost { get; init; }
    public int PerfectGuardFrames { get; init; }
    public int RiposteFrames { get; init; }
    public int RiposteCooldown { get; init; }
    public double RipostePower { get; init; } = 1;
}

public sealed record CombatMove
{
    public const string AreaSkillId = "round_sweep";
    public const string GroundStompId = "ground_stomp";
    public const string OpeningPalmsId = "opening_palms";
    public static bool IsAreaMoveId(string id) => id is AreaSkillId or GroundStompId or OpeningPalmsId;
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public double Power { get; init; }
    public int Startup { get; init; }
    public int Active { get; init; }
    public int Recovery { get; init; }
    public int Cost { get; init; }
    public double Reach { get; init; }
    public double Depth { get; init; }
    public double Stun { get; init; }
    public double Push { get; init; }
    public int HitstopFrames { get; init; }
    public int DodgeCancelRecoveryFrames { get; init; }
    public int CooldownFrames { get; init; }
    public bool GuardPiercing { get; init; }
    public bool IsLight => Id.StartsWith("light", StringComparison.Ordinal);
    public bool IsAreaSkill => IsAreaMoveId(Id);
    public int Total => Startup + Active + Recovery;
}

public sealed record CombatEnemy
{
    public int GuardFrames { get; init; } = 48;
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public int Health { get; init; }
    public int Attack { get; init; }
    public int Defense { get; init; }
    public double Speed { get; init; }
    public double Warning { get; init; }
    public double Interval { get; init; }
    public CombatEnemyBehavior? Behavior { get; init; }
}

public sealed record CombatWave
{
    public bool Footwork { get; init; }
    public int SweepEarlyBufferFrames { get; init; }
    public double CriticalChance { get; init; }
    public double CriticalMultiplier { get; init; } = 1;
    public bool AreaSkill { get; init; }
    public bool AdditionalAreaSkills { get; init; }
    public double SweepPowerMultiplier { get; init; } = 1;
    public bool LaneBlocking { get; init; }
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Hint { get; init; } = "";
    public string[] Enemies { get; init; } = Array.Empty<string>();
    public int Experience { get; init; }
    public string[] Items { get; init; } = Array.Empty<string>();
    public Dictionary<string, string>? EnemyNames { get; init; }
}

public sealed record CombatAttackSpec
{
    public string Kind { get; init; } = "";
    public double? Power { get; init; }
    public double? WarningScale { get; init; }
    public int? SecondHitOffset { get; init; }
}

public sealed record CombatRage
{
    public double HealthRatio { get; init; }
    public double IntervalScale { get; init; }
}

public sealed record CombatEnemyBehavior
{
    [JsonRequired] public CombatAttackSpec[] Attacks { get; init; } = Array.Empty<CombatAttackSpec>();
    [JsonRequired] public bool Guards { get; init; }
    [JsonRequired] public int GuardFrames { get; init; } = 48;
    [JsonRequired] public int RecoveryFrames { get; init; } = 22;
    [JsonRequired] public bool Roams { get; init; }
    [JsonRequired] public bool LaneDetour { get; init; }
    [JsonRequired] public bool Counterable { get; init; }
    [JsonRequired] public int KnockdownThreshold { get; init; } = 1;
    [JsonRequired] public int StunCapFrames { get; init; }
    [JsonRequired] public CombatRage? Rage { get; init; }
}

public sealed record CombatDifficulty
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public double DamageTaken { get; init; }
    public double EnemyHealth { get; init; }
    public double EnemyAttack { get; init; }
    public double WarningScale { get; init; }
    public double IntervalScale { get; init; }
    public double GuardFramesScale { get; init; }
    public double PermitGapScale { get; init; }
    public double RetreatScale { get; init; }
}

public sealed record CombatStats(int Health, int Attack, int Defense, int Stamina,
    double Recovery, double MoveSpeed, double DodgeSeconds, CombatItem Weapon);

public sealed record CombatGrowth(int Health, int Attack, int Defense, int Stamina, double Recovery,
    double MoveSpeed, double DodgeSeconds, int LevelHealth, int LevelAttack, int LevelDefense, int LevelStamina);

public sealed class CombatCatalog
{
    public string Version { get; init; } = "";
    public string BalanceVersion { get; init; } = "combat-base-0.1";
    public bool ImpactFeedback { get; init; }
    public bool SplitControls { get; init; }
    [JsonIgnore]
    public string ConfigHash { get; private set; } = "";
    [JsonIgnore]
    public string SourceJson { get; private set; } = "";
    public int[] Levels { get; init; } = Array.Empty<int>();
    public CombatGrowth? Growth { get; init; }
    public int ExperienceCap => Levels[^1];
    public List<CombatItem> Items { get; init; } = new();
    public List<CombatMove> Moves { get; init; } = new();
    public List<CombatEnemy> Enemies { get; init; } = new();
    public List<CombatWave> Waves { get; init; } = new();
    public List<CombatDifficulty> Difficulties { get; init; } = new();
    public List<CombatWave> Encounters { get; init; } = new();

    public static CombatCatalog Parse(string json) => Parse(json, false);
    public static CombatCatalog ParseLegacy(string json) => Parse(json, true);

    public static CombatCatalog ParseAny(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) throw new ArgumentException("战斗配置结构或版本异常。");
            string? version = null;
            foreach (var property in root.EnumerateObject())
                if (string.Equals(property.Name, "version", StringComparison.OrdinalIgnoreCase) && property.Value.ValueKind == JsonValueKind.String)
                    version = property.Value.GetString();
            return version switch
            {
                "combat-0.2" => Parse(json, false),
                "combat-0.1" => Parse(json, true),
                _ => throw new ArgumentException("战斗配置结构或版本异常。")
            };
        }
        catch (JsonException ex) { throw new ArgumentException("战斗配置无法解析。", ex); }
    }

    private static CombatCatalog Parse(string json, bool legacy)
    {
        try
        {
            var c = JsonSerializer.Deserialize<CombatCatalog>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (c == null || c.Version != (legacy ? "combat-0.1" : "combat-0.2") || string.IsNullOrWhiteSpace(c.BalanceVersion) || c.Levels == null ||
                c.Levels.Length != (legacy ? 5 : 10) || c.Levels[0] != 0 ||
                c.Levels.Zip(c.Levels.Skip(1)).Any(pair => pair.First >= pair.Second) ||
                c.Growth == null || c.Growth.Health <= 0 || c.Growth.Attack <= 0 || c.Growth.Defense < 0 || c.Growth.Stamina <= 0 ||
                c.Growth.LevelHealth < 0 || c.Growth.LevelAttack < 0 || c.Growth.LevelDefense < 0 || c.Growth.LevelStamina < 0 ||
                new[] { c.Growth.Recovery, c.Growth.MoveSpeed, c.Growth.DodgeSeconds }.Any(v => !double.IsFinite(v) || v <= 0) ||
                c.Items == null || c.Moves == null || c.Enemies == null || c.Waves == null ||
                c.Items.Count != 9 || c.Moves.Count is < 5 or > 9 ||
                (legacy ? c.Enemies.Count != 4 || c.Waves.Count != 6 : c.Enemies.Count is < 6 or > 8 || c.Waves.Count is < 6 or > 10) ||
                c.Items.Any(i => i == null) || c.Moves.Any(m => m == null) || c.Enemies.Any(e => e == null) || c.Waves.Any(w => w == null))
                throw new ArgumentException("战斗配置结构或版本异常。");
            Unique(c.Items.Select(i => i.Id)); Unique(c.Moves.Select(m => m.Id));
            Unique(c.Enemies.Select(e => e.Id)); Unique(c.Waves.Select(w => w.Id));
            if (!legacy)
            {
                if (c.Encounters == null || c.Encounters.Any(w => w == null)) throw new ArgumentException("遭遇配置异常。");
                Unique(c.Encounters.Select(w => w.Id));
                if (c.Encounters.Any(w => c.Waves.Any(v => v.Id == w.Id))) throw new ArgumentException("战斗配置ID重复或缺失。");
            }
            foreach (var i in c.Items)
            {
                var values = new[] { i.Move, i.LightTime, i.AttackTime, i.LightCost, i.AttackCost, i.Reach, i.HeavyPower };
                if (!new[] { "weapon", "coat", "shoes" }.Contains(i.Slot) || string.IsNullOrWhiteSpace(i.Name) ||
                    values.Any(v => !double.IsFinite(v) || v <= 0 || v > 4) ||
                    !double.IsFinite(i.Recovery) || !double.IsFinite(i.DodgeAdjustment) || .34 + i.DodgeAdjustment < .18)
                    throw new ArgumentException("装备参数异常。");
                if (i.ComboStaminaRestore is < 0 or > 100 || i.ChargedExtraCost is < 0 or > 100 ||
                    i.PerfectGuardFrames is < 0 or > 60 || i.RiposteFrames is < 0 or > 600 || i.RiposteCooldown is < 0 or > 600 ||
                    !double.IsFinite(i.GuardBreakPower) || i.GuardBreakPower is < 1 or > 4 ||
                    !double.IsFinite(i.RipostePower) || i.RipostePower is < 1 or > 4 ||
                    i.PerfectGuardFrames > 0 && (i.RiposteFrames == 0 || i.RiposteCooldown == 0))
                    throw new ArgumentException("武器机制参数异常。");
            }
            foreach (var m in c.Moves)
                if (m.Startup < 1 || m.Active < 1 || m.Recovery < 1 || m.Cost < 1 ||
                    m.HitstopFrames is < 0 or > 12 || m.DodgeCancelRecoveryFrames is < 0 or > 60 ||
                    new[] { m.Power, m.Reach, m.Depth, m.Stun }.Any(v => !double.IsFinite(v) || v <= 0) ||
                    !double.IsFinite(m.Push) || m.Push < 0 || !m.IsAreaSkill && m.Push == 0 ||
                    (m.IsAreaSkill ? m.CooldownFrames is < 1 or > 600 : m.CooldownFrames != 0))
                    throw new ArgumentException("招式参数异常。");
            for (int index = 0; index < c.Enemies.Count; index++)
            {
                var e = c.Enemies[index];
                if (e.Health <= 0 || e.Attack <= 0 || e.Defense < 0 || legacy && e.GuardFrames is < 1 or > 300 ||
                    new[] { e.Speed, e.Warning, e.Interval }.Any(v => !double.IsFinite(v) || v <= 0))
                    throw new ArgumentException("对手参数异常。");
                if (!legacy && !ValidBehavior(e.Behavior)) throw new ArgumentException("对手行为参数异常。");
                c.Enemies[index] = legacy ? e with { Behavior = LegacyBehavior(e) } : e with { GuardFrames = e.Behavior!.GuardFrames };
            }
            foreach (var w in c.Waves)
                if (w.Experience <= 0 || w.Enemies == null || w.Items == null || w.Enemies.Length is < 1 or > 3 ||
                    w.SweepEarlyBufferFrames is < 0 or > 4 || !w.Footwork && w.SweepEarlyBufferFrames > 0 ||
                    !double.IsFinite(w.CriticalChance) || w.CriticalChance is < 0 or > 1 ||
                    !double.IsFinite(w.CriticalMultiplier) || w.CriticalMultiplier is < 1 or > 4 ||
                    w.CriticalChance > 0 && w.CriticalMultiplier <= 1 ||
                    !double.IsFinite(w.SweepPowerMultiplier) || w.SweepPowerMultiplier is < 1 or > 2 ||
                    !w.AreaSkill && (w.AdditionalAreaSkills || w.SweepPowerMultiplier != 1) ||
                    w.LaneBlocking && (w.Enemies.Length != 2 || !w.Enemies.Contains("quick") || !w.Enemies.Contains("roamer")) ||
                    w.Enemies.Any(id => !c.Enemies.Any(e => e.Id == id)) || w.Items.Any(id => !c.Items.Any(i => i.Id == id)) ||
                    w.EnemyNames != null)
                    throw new ArgumentException("波次配置异常。");
            if (c.Waves.Sum(w => (long)w.Experience) != c.ExperienceCap) throw new ArgumentException("经验预算异常。");
            if (!legacy)
            {
                if (c.Difficulties == null || c.Difficulties.Count != 3 || c.Difficulties.Any(d => d == null) ||
                    !c.Difficulties.Select(d => d.Id).OrderBy(id => id, StringComparer.Ordinal).SequenceEqual(new[] { "challenge", "standard", "story" }))
                    throw new ArgumentException("难度配置异常。");
                foreach (var d in c.Difficulties)
                    if (string.IsNullOrWhiteSpace(d.Name) ||
                        !InRange(d.DamageTaken, .4, 2) || !InRange(d.EnemyHealth, .6, 1.6) || !InRange(d.EnemyAttack, .6, 1.6) ||
                        !InRange(d.WarningScale, .6, 1.5) || !InRange(d.IntervalScale, .6, 1.5) || !InRange(d.GuardFramesScale, .6, 1.5) ||
                        !InRange(d.PermitGapScale, .5, 2) || !InRange(d.RetreatScale, .5, 1.5) ||
                        d.Id == "standard" && new[] { d.DamageTaken, d.EnemyHealth, d.EnemyAttack, d.WarningScale, d.IntervalScale, d.GuardFramesScale, d.PermitGapScale, d.RetreatScale }.Any(v => v != 1d))
                        throw new ArgumentException("难度配置异常。");
                if (c.Encounters == null || c.Encounters.Count is < 1 or > 4) throw new ArgumentException("遭遇配置异常。");
                foreach (var w in c.Encounters)
                    if (w == null || w.Experience != 0 || w.Enemies == null || w.Items == null || w.Items.Length != 0 ||
                        w.Enemies.Length is < 1 or > 3 || w.LaneBlocking || w.SweepEarlyBufferFrames is < 0 or > 4 ||
                        !w.Footwork && w.SweepEarlyBufferFrames > 0 ||
                        !double.IsFinite(w.CriticalChance) || w.CriticalChance is < 0 or > 1 ||
                        !double.IsFinite(w.CriticalMultiplier) || w.CriticalMultiplier is < 1 or > 4 ||
                        w.CriticalChance > 0 && w.CriticalMultiplier <= 1 ||
                        !double.IsFinite(w.SweepPowerMultiplier) || w.SweepPowerMultiplier is < 1 or > 2 ||
                        !w.AreaSkill && (w.AdditionalAreaSkills || w.SweepPowerMultiplier != 1) ||
                        w.Enemies.Any(id => !c.Enemies.Any(e => e.Id == id)) ||
                        w.EnemyNames != null && w.EnemyNames.Any(pair => !w.Enemies.Contains(pair.Key) || string.IsNullOrWhiteSpace(pair.Value)))
                        throw new ArgumentException("遭遇配置异常。");
            }
            foreach (var id in new[] { "wraps", "jacket", "trainers" }) c.Item(id);
            foreach (var id in new[] { "light1", "light2", "light3", "heavy", "charged" }) c.Move(id);
            var hasSweep = c.SplitControls || c.Waves.Any(w => w.Footwork);
            var hasArea = c.Waves.Any(w => w.AreaSkill);
            var hasAdvancedArea = c.Waves.Any(w => w.AdditionalAreaSkills);
            if (hasSweep != c.Moves.Any(m => m.Id == "sweep") ||
                hasArea != c.Moves.Any(m => m.Id == CombatMove.AreaSkillId) ||
                hasAdvancedArea != c.Moves.Any(m => m.Id == CombatMove.GroundStompId) ||
                hasAdvancedArea != c.Moves.Any(m => m.Id == CombatMove.OpeningPalmsId) ||
                c.Moves.Count != 5 + (hasSweep ? 1 : 0) + (hasArea ? 1 : 0) + (hasAdvancedArea ? 2 : 0))
                throw new ArgumentException("波次缺少招式配置或包含未知招式。");
            c.ConfigHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(json))).ToLowerInvariant();
            c.SourceJson = json;
            return c;
        }
        catch (JsonException ex) { throw new ArgumentException("战斗配置无法解析。", ex); }
    }

    private static bool InRange(double value, double low, double high) => double.IsFinite(value) && value >= low && value <= high;
    private static bool FiniteBetween(double value, double low, double high) => double.IsFinite(value) && value > low && value <= high;

    private static bool ValidBehavior(CombatEnemyBehavior? b) =>
        b != null && b.Attacks != null && b.Attacks.Length is >= 1 and <= 4 &&
        b.Attacks.All(a => a != null && a.Kind is "jab" or "heavy" or "double" or "grab" or "feint" &&
            (a.Power == null || FiniteBetween(a.Power.Value, 0, 4)) &&
            (a.WarningScale == null || InRange(a.WarningScale.Value, .25, 2)) &&
            (a.Kind == "double" ? a.SecondHitOffset == null || a.SecondHitOffset.Value is >= 1 and <= 60 : a.SecondHitOffset == null)) &&
        b.GuardFrames is >= 1 and <= 300 && b.RecoveryFrames is >= 1 and <= 120 &&
        b.KnockdownThreshold is >= 1 and <= 3 && b.StunCapFrames is >= 0 and <= 60 &&
        (b.Rage == null || FiniteBetween(b.Rage.HealthRatio, 0, 1) && FiniteBetween(b.Rage.IntervalScale, 0, 4));

    private static CombatEnemyBehavior LegacyBehavior(CombatEnemy e) => e.Id switch
    {
        "quick" => new() { Attacks = new[] { new CombatAttackSpec { Kind = "jab" } }, GuardFrames = e.GuardFrames, Counterable = true },
        "guard" => new() { Attacks = new[] { new CombatAttackSpec { Kind = "heavy" } }, Guards = true, GuardFrames = e.GuardFrames, RecoveryFrames = 30 },
        "roamer" => new() { Attacks = new[] { new CombatAttackSpec { Kind = "jab" } }, GuardFrames = e.GuardFrames, Roams = true, LaneDetour = true },
        "leader" => new()
        {
            Attacks = new[] { new CombatAttackSpec { Kind = "jab" }, new CombatAttackSpec { Kind = "double", SecondHitOffset = 18 }, new CombatAttackSpec { Kind = "heavy", Power = 1.5, WarningScale = .85 } },
            GuardFrames = e.GuardFrames, KnockdownThreshold = 2, StunCapFrames = 10,
            Rage = new CombatRage { HealthRatio = .4, IntervalScale = 1.5 }
        },
        _ => new() { Attacks = new[] { new CombatAttackSpec { Kind = "jab" } }, GuardFrames = e.GuardFrames }
    };

    private static void Unique(IEnumerable<string> ids)
    {
        var values = ids.ToArray();
        if (values.Any(string.IsNullOrWhiteSpace) || values.Distinct(StringComparer.Ordinal).Count() != values.Length)
            throw new ArgumentException("战斗配置ID重复或缺失。");
    }

    public CombatItem Item(string id) => Items.FirstOrDefault(i => i.Id == id) ?? throw new ArgumentException("未知装备 " + id);
    public CombatMove Move(string id) => Moves.FirstOrDefault(i => i.Id == id) ?? throw new ArgumentException("未知招式 " + id);
    public CombatWave Wave(string id) => Waves.FirstOrDefault(i => i.Id == id) ?? throw new ArgumentException("未知波次 " + id);
    public CombatDifficulty Difficulty(string id) => Difficulties.FirstOrDefault(d => d.Id == id) ?? throw new ArgumentException("未知难度 " + id);

    public static CombatDifficulty Standard { get; } = new()
    {
        Id = "standard", Name = "标准", DamageTaken = 1, EnemyHealth = 1, EnemyAttack = 1,
        WarningScale = 1, IntervalScale = 1, GuardFramesScale = 1, PermitGapScale = 1, RetreatScale = 1
    };

    public CombatDifficulty ResolveDifficulty(string? id)
    {
        var resolved = string.IsNullOrWhiteSpace(id) ? "standard" : id!;
        if (Difficulties.Count == 0)
            return resolved == "standard" ? Standard : throw new ArgumentException("未知难度 " + resolved);
        return Difficulty(resolved);
    }
    public CombatWave Encounter(string id) => Encounters.FirstOrDefault(w => w.Id == id) ?? throw new ArgumentException("未知遭遇 " + id);
    public int Level(int experience) => Math.Clamp(Levels.Count(x => experience >= x), 1, Levels.Length);
    public static int Damage(int attack, double power, int defense) => Math.Max(1, (int)Math.Floor(attack * power * 100 / (100 + defense) + .5));

    public CombatStats Stats(CombatProgress p) => EquippedStats(p.Experience, p.Equipment["weapon"], p.Equipment.Values);
    public CombatStats EveningStats(EveningFight fight, CombatProgress progress) =>
        EquippedStats(progress.Experience, fight.WeaponId, new[] { fight.WeaponId, progress.Equipment["coat"], progress.Equipment["shoes"] });
    private CombatStats EquippedStats(int experience, string weapon, IEnumerable<string> equipment)
    {
        var b = BaseStats(experience);
        var items = equipment.Select(Item).ToArray();
        return new(b.Health + items.Sum(i => i.Health), b.Attack + items.Sum(i => i.Attack),
            b.Defense + items.Sum(i => i.Defense), b.Stamina + items.Sum(i => i.Stamina),
            b.Recovery + items.Sum(i => i.Recovery), b.MoveSpeed * items.Aggregate(1d, (v, i) => v * i.Move),
            b.DodgeSeconds + items.Sum(i => i.DodgeAdjustment), Item(weapon));
    }
    public CombatStats BaseStats(int experience)
    {
        var g = Growth!; var rank = Level(experience) - 1;
        return new(g.Health + rank * g.LevelHealth, g.Attack + rank * g.LevelAttack,
            g.Defense + rank * g.LevelDefense, g.Stamina + rank * g.LevelStamina,
            g.Recovery, g.MoveSpeed, g.DodgeSeconds, new CombatItem());
    }
    public CombatMove EquippedMove(string id, CombatStats stats)
    {
        var m = Move(id); var w = stats.Weapon;
        if (m.Id == "sweep" || m.IsAreaSkill) return m;
        var time = w.AttackTime * (m.IsLight ? w.LightTime : 1);
        return m with
        {
            Startup = Math.Max(1, (int)Math.Round(m.Startup * time, MidpointRounding.AwayFromZero)),
            Active = Math.Max(1, (int)Math.Round(m.Active * time, MidpointRounding.AwayFromZero)),
            Recovery = Math.Max(1, (int)Math.Round(m.Recovery * time, MidpointRounding.AwayFromZero)),
            Cost = (int)Math.Ceiling(m.Cost * w.AttackCost * (m.IsLight ? w.LightCost : 1)) + (id == "charged" ? w.ChargedExtraCost : 0),
            Power = m.Power * (m.IsLight ? 1 : w.HeavyPower), Reach = m.Reach * w.Reach
        };
    }
}
