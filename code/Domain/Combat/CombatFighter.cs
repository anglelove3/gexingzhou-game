namespace GeXingzhou.Domain;

public enum CombatState { Idle, Attack, Charging, Guard, Dodge, Hurt, Down, Rising, Recovery, Dead }
public readonly record struct CombatBounds(double Left, double Top, double Right, double Bottom);
public readonly record struct CombatInput(double MoveX = 0, double MoveY = 0, bool LightPressed = false,
    bool HeavyPressed = false, bool HeavyHeld = false, bool HeavyReleased = false, bool GuardHeld = false, bool DodgePressed = false,
    bool AreaPressed = false, bool GroundStompPressed = false, bool OpeningPalmsPressed = false,
    bool KickPressed = false, bool SweepPressed = false);
public readonly record struct CombatHit(bool Applied, int Damage, bool Blocked, bool GuardBroken, bool KnockedDown,
    bool PerfectGuard = false, bool BreakBonus = false, bool Critical = false);

public sealed class CombatFighter
{
    public string Id { get; }
    public string Name { get; }
    public CombatStats Stats { get; }
    public CombatEnemy? Enemy { get; }
    public double DamageTakenScale { get; }
    public double X { get; set; }
    public double Y { get; set; }
    public int Facing { get; set; } = 1;
    public int Health { get; private set; }
    public double Stamina { get; private set; }
    public CombatState State { get; private set; }
    public int StateFrame { get; private set; }
    public int AttackFrame => StateFrame;
    public CombatMove? Attack { get; private set; }
    public int SecondHitOffset { get; private set; }
    public int LastActiveOffset => SecondHitOffset + (Attack?.Active ?? 0);
    public int AttackSequence { get; private set; }
    public bool FinishedAttack { get; private set; }
    public bool FinishedRecovery { get; private set; }
    public int Cooldown { get; set; }
    public int WaitingFrames { get; set; }
    public int AttackCount { get; set; }
    public int RoamSide { get; set; } = 1;
    public bool IsMoving { get; private set; }
    internal CombatBounds MovementBounds { get; set; } = new(92, 390, 1188, 624);
    public int RiposteRemaining { get; private set; }
    public bool AttackHasRiposte { get; private set; }
    public bool Protected => protectionFrames > 0 || State is CombatState.Down or CombatState.Rising or CombatState.Dead ||
        State == CombatState.Dodge && StateFrame >= 4 && StateFrame < 11;
    public bool CanAct => State is CombatState.Idle or CombatState.Guard;
    internal int RecoveryFramesRemaining => State == CombatState.Recovery ? remainingFrames : 0;
    public bool DodgeReady => dodgeCooldown == 0 && Stamina >= 24;
    internal bool ConfirmedAttack => State == CombatState.Attack && confirmedHit;
    public bool CanDodgeCancel => Enemy == null && State == CombatState.Attack && confirmedHit &&
        Attack is { IsLight: true, DodgeCancelRecoveryFrames: > 0 } &&
        StateFrame >= Attack.Startup + LastActiveOffset + Attack.DodgeCancelRecoveryFrames;
    public int ActivePulse
    {
        get
        {
            if (State != CombatState.Attack || Attack == null) return -1;
            var elapsed = StateFrame - Attack.Startup;
            if (elapsed >= 0 && elapsed < Attack.Active) return 0;
            return SecondHitOffset > 0 && elapsed >= SecondHitOffset && elapsed < SecondHitOffset + Attack.Active ? 1 : -1;
        }
    }

    private int remainingFrames, protectionFrames, staminaDelay, dodgeCooldown, continuousStun, knockdownCount;
    private double dodgeX, dodgeY;
    private int riposteCooldown;
    private bool confirmedHit;
    private readonly HashSet<string> struck = new(StringComparer.Ordinal);

    public CombatFighter(string id, string name, CombatStats stats, double x, double y, CombatEnemy? enemy = null,
        int? initialHealth = null, double? initialStamina = null, double damageTakenScale = 1)
    {
        Id = id; Name = name; Stats = stats; X = x; Y = y; Enemy = enemy;
        if (!double.IsFinite(damageTakenScale) || damageTakenScale <= 0)
            throw new ArgumentOutOfRangeException(nameof(damageTakenScale));
        DamageTakenScale = damageTakenScale;
        Health = initialHealth ?? stats.Health; Stamina = initialStamina ?? stats.Stamina;
        if (Health <= 0 || Health > stats.Health) throw new ArgumentOutOfRangeException(nameof(initialHealth));
        if (!double.IsFinite(Stamina) || Stamina < 0 || Stamina > stats.Stamina)
            throw new ArgumentOutOfRangeException(nameof(initialStamina));
    }

    public static CombatFighter FromEnemy(string id, CombatEnemy enemy, double x, double y, string? name = null) =>
        new(id, string.IsNullOrWhiteSpace(name) ? enemy.Name : name, new(enemy.Health, enemy.Attack, enemy.Defense, 100, 24, enemy.Speed, .34, new CombatItem()), x, y, enemy);

    public void Move(double x, double y, double factor = 1, bool turn = true)
    {
        var length = Math.Sqrt(x * x + y * y);
        if (length > 1) { x /= length; y /= length; }
        X += x * Stats.MoveSpeed * factor / 60; Y += y * Stats.MoveSpeed * factor / 60;
        IsMoving = Math.Abs(x) + Math.Abs(y) > .01;
        if (turn && Math.Abs(x) > .01) Facing = Math.Sign(x);
        ClampPosition();
    }

    public void ClampPosition()
    {
        X = Math.Clamp(X, MovementBounds.Left, MovementBounds.Right);
        Y = Math.Clamp(Y, MovementBounds.Top, MovementBounds.Bottom);
    }

    public bool TryAttack(CombatMove move, int secondHitOffset = 0)
    {
        if (State is not (CombatState.Idle or CombatState.Guard or CombatState.Charging) || Stamina < move.Cost) return false;
        BeginAttack(move, secondHitOffset);
        return true;
    }

    internal bool TryLinkAttack(CombatMove move)
    {
        if (State != CombatState.Attack || Enemy != null || Stamina < move.Cost) return false;
        BeginAttack(move, 0);
        return true;
    }

    private void BeginAttack(CombatMove move, int secondHitOffset)
    {
        AttackHasRiposte = Enemy == null && move.Id == "light1" && RiposteRemaining > 0;
        if (AttackHasRiposte)
        {
            move = move with { Power = move.Power * Stats.Weapon.RipostePower };
            RiposteRemaining = 0;
        }
        Spend(move.Cost); Attack = move; SecondHitOffset = secondHitOffset;
        AttackSequence++; struck.Clear(); confirmedHit = false; Enter(CombatState.Attack);
    }

    public void Charge() { if (CanAct) Enter(CombatState.Charging); }
    public void CancelCharge() { if (State == CombatState.Charging) Recover(11); }
    public void SetGuard(bool held)
    {
        if (held && State == CombatState.Idle) Enter(CombatState.Guard);
        else if (!held && State == CombatState.Guard) Enter(CombatState.Idle);
    }

    public bool TryDodge(double x, double y)
    {
        if (!(CanAct || CanDodgeCancel) || !DodgeReady) return false;
        if (Math.Abs(x) + Math.Abs(y) < .01) x = Facing;
        var length = Math.Sqrt(x * x + y * y);
        dodgeX = x / length; dodgeY = y / length;
        Spend(24); dodgeCooldown = 39; remainingFrames = Math.Max(11, (int)Math.Round(Stats.DodgeSeconds * 60));
        Enter(CombatState.Dodge); return true;
    }

    public bool InRange(CombatFighter target, CombatMove move)
    {
        var dx = target.X - X;
        var dy = target.Y - Y;
        if (move.IsAreaSkill)
        {
            if (move.Id == CombatMove.OpeningPalmsId && dx * Facing < 0) return false;
            var x = dx / move.Reach;
            var y = dy / move.Depth;
            return x * x + y * y <= 1;
        }
        var forward = dx * Facing;
        return forward >= 0 && forward <= move.Reach && Math.Abs(dy) <= move.Depth;
    }

    public bool RegisterTarget(CombatFighter target) => struck.Add(target.Id + ":" + ActivePulse);
    public void ConfirmHit() { if (State == CombatState.Attack) confirmedHit = true; }

    public CombatHit ReceiveHit(CombatFighter source, CombatMove move, Func<double>? rollCriticalPower = null)
    {
        if (Protected) return default;
        bool front = (source.X - X) * Facing >= 0;
        bool breakBonus = source.Enemy == null && Enemy != null && move.Id == "charged" && State == CombatState.Guard && front && source.Stats.Weapon.GuardBreakPower > 1;
        bool blocking = State == CombatState.Guard && front && !move.GuardPiercing && !(Enemy != null && move.Id == "charged");
        var criticalPower = blocking ? 1 : rollCriticalPower?.Invoke() ?? 1;
        int damage = CombatCatalog.Damage(source.Stats.Attack,
            move.Power * (breakBonus ? source.Stats.Weapon.GuardBreakPower : 1) * criticalPower, Stats.Defense);
        if (Enemy == null) damage = Math.Max(1, (int)Math.Floor(damage * DamageTakenScale + .5));
        if (blocking && Enemy != null)
        {
            damage = (int)Math.Floor(damage * .2); Health = Math.Max(0, Health - damage);
            if (Health == 0) Enter(CombatState.Dead);
            return new(true, damage, true, false, false);
        }
        bool broken = false;
        if (blocking)
        {
            int cost = (int)Math.Ceiling(damage * 1.5);
            broken = Stamina < cost;
            Spend(Math.Min(Stamina, cost));
            if (!broken)
            {
                damage = (int)Math.Floor(damage * .2); Health = Math.Max(0, Health - damage);
                if (Health == 0) Enter(CombatState.Dead);
                bool perfect = State == CombatState.Guard && StateFrame < Stats.Weapon.PerfectGuardFrames && riposteCooldown == 0 && Health > 0;
                if (perfect) { RiposteRemaining = Stats.Weapon.RiposteFrames; riposteCooldown = Stats.Weapon.RiposteCooldown; }
                return new(true, damage, true, false, false, perfect);
            }
        }
        Health = Math.Max(0, Health - damage);
        RiposteRemaining = 0;
        if (Health == 0) { Enter(CombatState.Dead); return new(true, damage, false, broken, false, BreakBonus: breakBonus, Critical: criticalPower > 1); }
        bool knocked = move.Id == "charged" || move.Id == "sweep" && Enemy != null;
        if (Enemy?.Behavior is { KnockdownThreshold: > 1 } behavior)
        {
            if (move.Id is "heavy" or "charged") knockdownCount++;
            knocked = knockdownCount >= behavior.KnockdownThreshold;
            if (knocked) knockdownCount = 0;
        }
        X += source.Facing * move.Push; ClampPosition();
        if (knocked) { remainingFrames = move.Id == "sweep" ? 28 : 42; Enter(CombatState.Down); continuousStun = 0; }
        else
        {
            var stun = broken ? 39 : (int)Math.Ceiling(move.Stun * 60);
            if (Enemy?.Behavior is { StunCapFrames: > 0 } cap) stun = Math.Min(stun, cap.StunCapFrames);
            if (broken) { remainingFrames = stun; continuousStun = 0; }
            else
            {
                var added = Math.Min(stun, 36 - continuousStun);
                continuousStun += added;
                var previousStun = State == CombatState.Hurt ? remainingFrames : 0;
                remainingFrames = Math.Max(previousStun, added);
                if (continuousStun >= 36) protectionFrames = remainingFrames + 21;
            }
            Enter(CombatState.Hurt);
        }
        return new(true, damage, false, broken, knocked, BreakBonus: breakBonus, Critical: criticalPower > 1);
    }

    private void Spend(double amount) { Stamina -= amount; staminaDelay = 42; }
    public double RestoreStamina(double amount)
    {
        if (!double.IsFinite(amount) || amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
        var before = Stamina; Stamina = Math.Min(Stats.Stamina, Stamina + amount); return Stamina - before;
    }
    public void Recover(int frames) { remainingFrames = frames; Enter(CombatState.Recovery); }
    private void Enter(CombatState state) { State = state; StateFrame = 0; IsMoving = false; }

    public void Tick()
    {
        FinishedAttack = false; FinishedRecovery = false; IsMoving = false;
        if (State == CombatState.Dead) return;
        if (RiposteRemaining > 0) RiposteRemaining--;
        if (riposteCooldown > 0) riposteCooldown--;
        if (protectionFrames > 0) protectionFrames--;
        if (dodgeCooldown > 0) dodgeCooldown--;
        if (staminaDelay > 0) staminaDelay--;
        if (Cooldown > 0) Cooldown--;
        StateFrame++;
        switch (State)
        {
            case CombatState.Attack:
                if (StateFrame >= Attack!.Total + SecondHitOffset)
                { FinishedAttack = true; Enter(CombatState.Idle); }
                break;
            case CombatState.Dodge:
                var ticks = Math.Max(11, (int)Math.Round(Stats.DodgeSeconds * 60));
                X += dodgeX * 72 / ticks; Y += dodgeY * 72 / ticks; ClampPosition();
                if (--remainingFrames <= 0) Enter(CombatState.Idle);
                break;
            case CombatState.Hurt:
            case CombatState.Recovery:
                if (--remainingFrames <= 0)
                {
                    FinishedRecovery = State == CombatState.Recovery;
                    Enter(CombatState.Idle); continuousStun = 0;
                }
                break;
            case CombatState.Down:
                if (--remainingFrames <= 0) { Enter(CombatState.Rising); remainingFrames = 21; }
                break;
            case CombatState.Rising:
                if (--remainingFrames <= 0) { Enter(CombatState.Idle); protectionFrames = 21; }
                break;
        }
        if (staminaDelay == 0 && State is CombatState.Idle or CombatState.Guard)
            Stamina = Math.Min(Stats.Stamina, Stamina + Stats.Recovery / 60 * (State == CombatState.Guard ? .5 : 1));
    }
}
