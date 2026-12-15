using System.Text.Json;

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
    [System.Text.Json.Serialization.JsonIgnore]
    public string ConfigHash { get; private set; } = "";
    [System.Text.Json.Serialization.JsonIgnore]
    public string SourceJson { get; private set; } = "";
    public int[] Levels { get; init; } = Array.Empty<int>();
    public CombatGrowth? Growth { get; init; }
    public int ExperienceCap => Levels[^1];
    public List<CombatItem> Items { get; init; } = new();
    public List<CombatMove> Moves { get; init; } = new();
    public List<CombatEnemy> Enemies { get; init; } = new();
    public List<CombatWave> Waves { get; init; } = new();

    public static CombatCatalog Parse(string json)
    {
        try
        {
            var c = JsonSerializer.Deserialize<CombatCatalog>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (c == null || c.Version != "combat-0.1" || string.IsNullOrWhiteSpace(c.BalanceVersion) || c.Levels == null || c.Levels.Length != 5 || c.Levels[0] != 0 ||
                c.Levels.Zip(c.Levels.Skip(1)).Any(pair => pair.First >= pair.Second) ||
                c.Growth == null || c.Growth.Health <= 0 || c.Growth.Attack <= 0 || c.Growth.Defense < 0 || c.Growth.Stamina <= 0 ||
                c.Growth.LevelHealth < 0 || c.Growth.LevelAttack < 0 || c.Growth.LevelDefense < 0 || c.Growth.LevelStamina < 0 ||
                new[] { c.Growth.Recovery, c.Growth.MoveSpeed, c.Growth.DodgeSeconds }.Any(v => !double.IsFinite(v) || v <= 0) ||
                c.Items == null || c.Moves == null || c.Enemies == null || c.Waves == null ||
                c.Items.Count != 9 || c.Moves.Count is < 5 or > 9 || c.Enemies.Count != 4 || c.Waves.Count != 6 ||
                c.Items.Any(i => i == null) || c.Moves.Any(m => m == null) || c.Enemies.Any(e => e == null) || c.Waves.Any(w => w == null))
                throw new ArgumentException("战斗配置结构或版本异常。");
            Unique(c.Items.Select(i => i.Id)); Unique(c.Moves.Select(i => i.Id));
            Unique(c.Enemies.Select(i => i.Id)); Unique(c.Waves.Select(i => i.Id));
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
            foreach (var e in c.Enemies)
                if (e.Health <= 0 || e.Attack <= 0 || e.Defense < 0 || e.GuardFrames is < 1 or > 300 ||
                    new[] { e.Speed, e.Warning, e.Interval }.Any(v => !double.IsFinite(v) || v <= 0))
                    throw new ArgumentException("对手参数异常。");
            foreach (var w in c.Waves)
                if (w.Experience <= 0 || w.Enemies == null || w.Items == null || w.Enemies.Length is < 1 or > 3 ||
                    w.SweepEarlyBufferFrames is < 0 or > 4 || !w.Footwork && w.SweepEarlyBufferFrames > 0 ||
                    !double.IsFinite(w.CriticalChance) || w.CriticalChance is < 0 or > 1 ||
                    !double.IsFinite(w.CriticalMultiplier) || w.CriticalMultiplier is < 1 or > 4 ||
                    w.CriticalChance > 0 && w.CriticalMultiplier <= 1 ||
                    !double.IsFinite(w.SweepPowerMultiplier) || w.SweepPowerMultiplier is < 1 or > 2 ||
                    !w.AreaSkill && (w.AdditionalAreaSkills || w.SweepPowerMultiplier != 1) ||
                    w.LaneBlocking && (w.Enemies.Length != 2 || !w.Enemies.Contains("quick") || !w.Enemies.Contains("roamer")) ||
                    w.Enemies.Any(id => !c.Enemies.Any(e => e.Id == id)) || w.Items.Any(id => !c.Items.Any(i => i.Id == id)))
                    throw new ArgumentException("波次配置异常。");
            if (c.Waves.Sum(w => (long)w.Experience) != c.ExperienceCap) throw new ArgumentException("经验预算异常。");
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

    private static void Unique(IEnumerable<string> ids)
    {
        var values = ids.ToArray();
        if (values.Any(string.IsNullOrWhiteSpace) || values.Distinct(StringComparer.Ordinal).Count() != values.Length)
            throw new ArgumentException("战斗配置ID重复或缺失。");
    }

    public CombatItem Item(string id) => Items.FirstOrDefault(i => i.Id == id) ?? throw new ArgumentException("未知装备 " + id);
    public CombatMove Move(string id) => Moves.FirstOrDefault(i => i.Id == id) ?? throw new ArgumentException("未知招式 " + id);
    public CombatWave Wave(string id) => Waves.FirstOrDefault(i => i.Id == id) ?? throw new ArgumentException("未知波次 " + id);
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
