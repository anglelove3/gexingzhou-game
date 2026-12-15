namespace GeXingzhou.Domain;

public sealed class CombatMatch
{
    public CombatCatalog Catalog { get; }
    public CombatWave Wave { get; }
    public CombatFighter Player { get; }
    public List<CombatFighter> Enemies { get; } = new();
    public List<CombatEvent> Events { get; } = new();
    public CombatStatistics Statistics { get; } = new();
    public CombatResult Result { get; private set; }
    public int TickCount { get; private set; }
    public int AreaCooldownRemaining => AreaCooldownRemainingFor(CombatMove.AreaSkillId);
    public int AreaCooldownRemainingFor(string moveId) => Math.Max(0, areaReadyTicks.GetValueOrDefault(moveId) - TickCount);
    public bool HitStopped => hitstop > 0;
    private const int LinkRecoveryFrames = 4;
    private const int EnemyRecoveryFrames = 22;
    private const double EnemyRetreatFactor = .55;
    private const int LanePauseFrames = 12;
    private const int LaneRepeatFrames = 60;
    private const double LaneDetourDepth = 44;
    public bool FootworkEnabled => Catalog.SplitControls || Wave.Footwork;
    public bool SweepCanBuffer => FootworkEnabled && Player.Attack is { Id: "light2" } move && Player.ConfirmedAttack &&
        Player.AttackFrame < move.Total - 1 && Player.Stamina >= Catalog.Move("sweep").Cost;
    private int hitstop, nextPermit, queueFrames;
    private int earlySweepUntilFrame;
    private readonly Dictionary<string, int> areaReadyTicks = new(StringComparer.Ordinal);
    private int areaHitsThisCast;
    private int laneMoveAt, laneReadyAt;
    private double? laneTargetY;
    private readonly Func<double>? rollCriticalPower;
    private string? permitOwner, queued;
    private int restoredSequence = -1, riposteHitSequence = -1, breakHitSequence = -1, linkedKickSequence = -1;

    public bool IsSidestepping(CombatFighter fighter) => laneTargetY.HasValue && TickCount >= laneMoveAt &&
        fighter.Enemy?.Id == "roamer" && fighter.State == CombatState.Idle;

    public bool CanCounterQuickOpponent(CombatFighter opponent)
    {
        var light = Catalog.EquippedMove("light1", Player.Stats);
        if (opponent.Enemy?.Id != "quick" || opponent.Protected || !Player.CanAct ||
            Player.Stamina < light.Cost || !Player.InRange(opponent, light)) return false;

        int stillFrames = 0, retreatFrames;
        if (opponent.State == CombatState.Recovery)
            retreatFrames = opponent.RecoveryFramesRemaining - 1;
        else if (opponent.State == CombatState.Attack && opponent.Attack is { } attack &&
            opponent.AttackFrame >= attack.Startup + opponent.LastActiveOffset)
        {
            stillFrames = attack.Total + opponent.SecondHitOffset - opponent.AttackFrame - 1;
            retreatFrames = EnemyRecoveryFrames;
        }
        else return false;

        // The next input starts the punch at frame zero. Check where it can land after startup.
        int framesToContact = light.Startup + 1;
        if (framesToContact > stillFrames + retreatFrames) return false;
        var retreat = Math.Max(0, framesToContact - stillFrames) * opponent.Stats.MoveSpeed * EnemyRetreatFactor / 60;
        var contactX = Math.Clamp(opponent.X - opponent.Facing * retreat, opponent.MovementBounds.Left, opponent.MovementBounds.Right);
        var forward = (contactX - Player.X) * Player.Facing;
        return forward >= 0 && forward <= light.Reach;
    }

    public CombatMatch(CombatCatalog catalog, CombatProgress progress, string waveId, int? initialHealth = null, int? randomSeed = null,
        CombatBounds? movementBounds = null)
        : this(catalog, ResolveWave(catalog, progress, waveId), catalog.Stats(progress), initialHealth, randomSeed, movementBounds)
    { }

    private static CombatWave ResolveWave(CombatCatalog catalog, CombatProgress progress, string waveId)
    {
        if (progress.Validate(catalog) is { } error) throw new ArgumentException(error);
        if (!progress.CanEnter(waveId, catalog)) throw new ArgumentException("波次尚未解锁。");
        return catalog.Wave(waveId);
    }

    public static CombatMatch CreateStory(CombatCatalog catalog, CombatProgress progress, string waveId, CombatBounds? movementBounds = null)
    {
        if (progress.Validate(catalog) is { } error) throw new ArgumentException(error);
        return new(catalog, catalog.Wave(waveId), catalog.Stats(progress), null, null, movementBounds);
    }

    public static CombatMatch CreateEvening(CombatCatalog catalog, EveningFight fight, CombatProgress progress, CombatBounds? movementBounds = null)
    {
        var stats = catalog.EveningStats(fight, progress);
        return new(catalog, catalog.Wave(fight.WaveId), stats, null, null, movementBounds, fight.OpeningStamina(stats));
    }

    public static CombatMatch CreateStreetPair(CombatCatalog catalog, CombatBounds bounds, CombatProgress progress, int? randomSeed = null)
    {
        var wave = catalog.Wave("b2") with { AdditionalAreaSkills = true };
        var match = new CombatMatch(catalog, wave, catalog.Stats(progress), null, randomSeed, bounds);
        var mid = (bounds.Top + bounds.Bottom) / 2;
        match.Player.X = bounds.Left + 64;
        match.Player.Y = mid;
        foreach (var enemy in match.Enemies)
        {
            var roamer = enemy.Enemy!.Id == "roamer";
            enemy.X = bounds.Right - (roamer ? 34 : 64);
            enemy.Y = mid + (roamer ? 18 : -12);
        }
        return match;
    }

    private CombatMatch(CombatCatalog catalog, CombatWave wave, CombatStats stats, int? initialHealth, int? randomSeed,
        CombatBounds? movementBounds, double? initialStamina = null)
    {
        Catalog = catalog; Wave = wave;
        if (Wave.AreaSkill)
        {
            Statistics.AreaDoubleHits = 0;
            Statistics.AreaDamage = 0;
        }
        if (Wave.AdditionalAreaSkills)
        {
            Statistics.GroundStomp = new AreaMoveStatistics();
            Statistics.OpeningPalms = new AreaMoveStatistics();
        }
        if (Wave.CriticalChance > 0)
        {
            var random = randomSeed.HasValue ? new Random(randomSeed.Value) : new Random();
            rollCriticalPower = () => random.NextDouble() < Wave.CriticalChance ? Wave.CriticalMultiplier : 1;
        }
        Player = new("player", "葛行舟", stats, 360, 480, initialHealth: initialHealth, initialStamina: initialStamina);
        for (int i = 0; i < Wave.Enemies.Length; i++)
        {
            var type = catalog.Enemies.First(e => e.Id == Wave.Enemies[i]);
            var e = CombatFighter.FromEnemy("enemy" + i, type, 790 + i * 105, 480 + (i % 2 == 0 ? -24 : 36));
            e.Facing = -1; e.RoamSide = i % 2 == 0 ? 1 : -1;
            if (type.Id == "guard") e.SetGuard(true);
            Enemies.Add(e);
        }
        if (movementBounds is { } bounds)
        {
            foreach (var fighter in Enemies.Append(Player))
            {
                fighter.MovementBounds = bounds;
                fighter.ClampPosition();
            }
        }
    }

    public void Step(CombatInput input)
    {
        Events.Clear();
        if (Result != CombatResult.Running) return;
        Statistics.TotalFrames++;
        if (hitstop > 0) { hitstop--; BufferInput(input); return; }
        TickCount++; Statistics.ActiveFrames++;
        BufferInput(input);
        Player.Tick();
        foreach (var enemy in Enemies) enemy.Tick();
        PlayerAction(input);
        UpdateEnemies();
        ApplyAttack(Player, Enemies);
        foreach (var enemy in Enemies) ApplyAttack(enemy, new[] { Player });
        if (Player.Health == 0) Result = CombatResult.Lost;
        else if (Enemies.All(e => e.Health == 0)) Result = CombatResult.Won;
        if (Result != CombatResult.Running) Events.Add(new(Result == CombatResult.Won ? "win" : "loss", "player", "", 0, Player.X, Player.Y));
    }

    public void SuspendInput()
    {
        queued = null; queueFrames = 0; earlySweepUntilFrame = 0; Player.CancelCharge();
    }

    private void BufferInput(CombatInput input)
    {
        var active = Player.State == CombatState.Attack ? Player.Attack : null;
        var frame = Player.AttackFrame;
        if (earlySweepUntilFrame > 0 && (active is not { Id: "light2" } || frame >= earlySweepUntilFrame))
            earlySweepUntilFrame = 0;
        if (Catalog.SplitControls) BufferSplitStrike(input, active, frame);
        else BufferLegacyStrike(input, active, frame);
        if (!input.LightPressed && !input.HeavyPressed && !input.KickPressed && !input.SweepPressed && Player.State != CombatState.Charging)
        {
            var area = input.AreaPressed && Wave.AreaSkill ? CombatMove.AreaSkillId :
                input.GroundStompPressed && Wave.AdditionalAreaSkills ? CombatMove.GroundStompId :
                input.OpeningPalmsPressed && Wave.AdditionalAreaSkills ? CombatMove.OpeningPalmsId : null;
            if (area != null && AreaCooldownRemainingFor(area) == 0)
            { queued = area; queueFrames = 6; }
        }
        if (input.DodgePressed) { queued = "dodge"; queueFrames = 6; earlySweepUntilFrame = 0; }
    }

    private void BufferSplitStrike(CombatInput input, CombatMove? active, int frame)
    {
        if (input.LightPressed && active?.Id != "light2")
        {
            if (active is { Id: "light1" } && frame >= active.Startup - 1) QueueStrike("light2", active);
            else { queued = "light1"; queueFrames = 6; }
        }
        if (input.KickPressed)
        {
            earlySweepUntilFrame = 0;
            if (active is { Id: "light2" } && frame >= active.Startup - 1 && frame < active.Total - 1)
                QueueStrike("light3", active);
            else if (active?.Id != "light2" || frame >= active.Total - 1)
            { queued = "light3"; queueFrames = 6; }
        }
        if (input.SweepPressed && active is { Id: "light2" }) BufferSweep(active, frame, 4);
        if (input.HeavyPressed) { queued = "charge"; queueFrames = 6; earlySweepUntilFrame = 0; }
    }

    private void BufferLegacyStrike(CombatInput input, CombatMove? active, int frame)
    {
        if (input.LightPressed)
        {
            queued = "light1"; queueFrames = 6;
            if (active is { IsLight: true } attack && (attack.Total - Player.AttackFrame <= 8 ||
                Wave.Footwork && attack.Id is "light1" or "light2" && Player.AttackFrame >= attack.Startup - 1))
            {
                queued = attack.Id switch { "light1" => "light2", "light2" => "light3", _ => "light1" };
                queueFrames = attack.Total - Player.AttackFrame + 2;
                if (queued == "light3") earlySweepUntilFrame = 0;
            }
        }
        if (input.HeavyPressed)
        {
            if (Wave.Footwork && active is { Id: "light2" })
                BufferSweep(active, frame, Wave.SweepEarlyBufferFrames);
            else { queued = "charge"; queueFrames = 6; }
        }
    }

    private void BufferSweep(CombatMove active, int frame, int window)
    {
        if (Player.ConfirmedAttack)
        {
            if (frame < active.Total - 1) QueueStrike("sweep", active);
            return;
        }
        var lastActiveFrame = active.Startup + active.Active - 1;
        if (window > 0 && frame >= active.Startup - window && frame < lastActiveFrame)
            earlySweepUntilFrame = Math.Min(frame + window, lastActiveFrame);
    }

    private void QueueStrike(string id, CombatMove attack)
    {
        queued = id;
        queueFrames = attack.Total - Player.AttackFrame + 2;
    }

    private void PlayerAction(CombatInput input)
    {
        if (Player.State is CombatState.Hurt or CombatState.Down or CombatState.Rising or CombatState.Dead)
        { queued = null; queueFrames = 0; return; }
        if (Player.State == CombatState.Charging)
        {
            if (input.DodgePressed || input.GuardHeld) { Player.CancelCharge(); queued = null; return; }
            Player.Move(input.MoveX, input.MoveY, .4, false);
            if (input.HeavyReleased || !input.HeavyHeld || Player.StateFrame >= 45)
            {
                var charged = Catalog.EquippedMove("charged", Player.Stats);
                var id = Player.StateFrame >= 27 && Player.Stamina >= charged.Cost ? "charged" : "heavy";
                if (!StartPlayerAttack(id)) Player.CancelCharge();
            }
            return;
        }
        if (FootworkEnabled && queueFrames > 0 && Player.State == CombatState.Attack && Player.Attack is { } active &&
            Player.AttackFrame >= active.Startup + active.Active + LinkRecoveryFrames &&
            (active.Id == "light1" && queued == "light2" || active.Id == "light2" &&
                (queued == "light3" || queued == "sweep" && Player.ConfirmedAttack)))
        {
            StartPlayerAttack(queued!, linked: true);
            queued = null;
            queueFrames = 0;
            return;
        }
        if (Player.CanAct || Player.CanDodgeCancel && queued == "dodge" && queueFrames > 0)
        {
            if (Player.State == CombatState.Idle && Math.Abs(input.MoveX) > .01) Player.Facing = Math.Sign(input.MoveX);
            Player.SetGuard(input.GuardHeld);
            if (queueFrames > 0 && queued != null)
            {
                switch (queued)
                {
                    case "dodge":
                        bool cancelled = Player.CanDodgeCancel;
                        if (Player.TryDodge(input.MoveX, input.MoveY))
                        {
                            Statistics.Dodges++; if (cancelled) Statistics.DodgeCancels++;
                            Events.Add(new(cancelled ? "cancel" : "dodge", Player.Id, "", 0, Player.X, Player.Y));
                        }
                        else if (Player.Stamina < 24) EmptyStamina();
                        break;
                    case "charge": Player.Charge(); break;
                    default: if (queued != "sweep") StartPlayerAttack(queued); break;
                }
                queued = null; queueFrames = 0;
            }
            if (Player.CanAct) Player.Move(input.MoveX, input.MoveY, input.GuardHeld ? .4 : 1, !input.GuardHeld);
        }
        if (queueFrames > 0 && --queueFrames == 0) queued = null;
    }

    private bool StartPlayerAttack(string id, bool linked = false)
    {
        var move = Catalog.EquippedMove(id, Player.Stats);
        if (id == CombatMove.AreaSkillId && Wave.SweepPowerMultiplier != 1)
            move = move with { Power = move.Power * Wave.SweepPowerMultiplier };
        if (!(linked ? Player.TryLinkAttack(move) : Player.TryAttack(move))) { EmptyStamina(); return false; }
        if (linked && id == "light3") linkedKickSequence = Player.AttackSequence;
        if (move.IsAreaSkill)
        {
            areaReadyTicks[id] = TickCount + move.CooldownFrames;
            if (id == CombatMove.AreaSkillId)
            {
                areaHitsThisCast = 0;
                Statistics.AreaCasts++;
            }
            else Statistics.RecordAdditionalArea(id, casts: 1, hits: 0, damage: 0);
        }
        else if (move.IsLight) Statistics.LightAttacks++;
        else Statistics.HeavyAttacks++;
        if (Player.AttackHasRiposte) Statistics.RiposteAttacks++;
        if (id == "charged" && Player.Stats.Weapon.GuardBreakPower > 1) Statistics.BreakAttacks++;
        Events.Add(new("attack", Player.Id, "", 0, Player.X, Player.Y, id, Player.Facing)); return true;
    }

    private void EmptyStamina()
    {
        Statistics.EmptyStamina++; Events.Add(new("tired", Player.Id, "", 0, Player.X, Player.Y));
    }

    private void UpdateEnemies()
    {
        var owner = Enemies.FirstOrDefault(e => e.Id == permitOwner);
        if (owner != null && (owner.State != CombatState.Attack || owner.AttackFrame >= owner.Attack!.Startup + owner.LastActiveOffset))
        { permitOwner = null; nextPermit = TickCount + 15; }
        CombatFighter? yieldingRoamer = null;
        foreach (var e in Enemies)
        {
            if (laneTargetY.HasValue && e.Enemy?.Id == "roamer" && e.State != CombatState.Idle)
                laneTargetY = null;
            if (e.Health <= 0) continue;
            if (e.FinishedRecovery && e.Enemy!.Id == "guard") e.SetGuard(true);
            if (e.FinishedAttack)
            {
                e.RoamSide *= -1; e.Recover(e.Enemy!.Id == "guard" ? 30 : EnemyRecoveryFrames);
            }
            if (e.State == CombatState.Recovery)
            {
                e.Move(-e.Facing, e.Enemy!.Id == "roamer" ? e.RoamSide * .4 : 0, EnemyRetreatFactor, false);
                continue;
            }
            if (e.State == CombatState.Guard)
            {
                if (e.StateFrame >= e.Enemy!.GuardFrames) e.SetGuard(false);
                else continue;
            }
            if (e.State == CombatState.Attack)
            {
                if (e.AttackFrame < e.Attack!.Startup && Math.Abs(Player.X - e.X) > .1) e.Facing = Math.Sign(Player.X - e.X);
                continue;
            }
            if (e.State != CombatState.Idle) continue;
            e.WaitingFrames++;
            if (Wave.LaneBlocking && e.Enemy!.Id == "roamer" && AdvanceLaneDetour(e))
            {
                yieldingRoamer = e;
                continue;
            }
            if (permitOwner != null && permitOwner != e.Id)
            {
                var side = Enemies.IndexOf(e) % 2 == 0 ? -1 : 1;
                var bounds = e.MovementBounds;
                var goalX = Math.Clamp(Player.X + (e.X >= Player.X ? 64 : -64), bounds.Left, bounds.Right);
                var goalY = Math.Clamp(Player.Y + side * 44, bounds.Top, bounds.Bottom);
                var gapX = goalX - e.X; var gapY = goalY - e.Y;
                var gap = Math.Sqrt(gapX * gapX + gapY * gapY);
                if (gap > 4) e.Move(gapX / gap, gapY / gap, .6);
                continue;
            }
            var dx = Player.X - e.X; var dy = Player.Y - e.Y;
            if (Math.Abs(dx) > .1) e.Facing = Math.Sign(dx);
            if (Math.Abs(dx) > 48 || Math.Abs(dy) > 16)
            {
                var aimY = dy;
                if (e.Enemy!.Id == "roamer" && Math.Abs(dx) > 130) aimY += e.RoamSide * 48;
                var length = Math.Sqrt(dx * dx + aimY * aimY);
                if (length > 0) e.Move(dx / length, aimY / length);
            }
        }
        if (permitOwner != null || TickCount < nextPermit) return;
        var ready = Enemies.Where(e => e != yieldingRoamer && e.State == CombatState.Idle && e.Cooldown == 0 &&
            Math.Abs(e.X - Player.X) <= 58 && Math.Abs(e.Y - Player.Y) <= 22)
            .OrderByDescending(e => e.WaitingFrames).ThenBy(e => e.Id, StringComparer.Ordinal).FirstOrDefault();
        if (ready == null) return;
        StartEnemyAttack(ready);
    }

    private bool AdvanceLaneDetour(CombatFighter roamer)
    {
        if (laneTargetY is double targetY)
        {
            if (TickCount < laneMoveAt) roamer.Move(0, 0, turn: false);
            else
            {
                var dy = targetY - roamer.Y;
                var speedFactor = Math.Abs(dy) * 60 / roamer.Stats.MoveSpeed;
                roamer.Move(0, Math.Sign(dy), Math.Min(.8, speedFactor), false);
                if (speedFactor <= .8) laneTargetY = null;
            }
            return true;
        }

        var dx = roamer.X - Player.X;
        var length = Math.Abs(dx);
        if (TickCount < laneReadyAt || length is < 24 or > 116) return false;
        var front = Enemies.FirstOrDefault(e => e.Enemy?.Id == "quick" && !e.Protected);
        if (front == null) return false;
        var offset = (front.X - Player.X) * Math.Sign(dx);
        if (offset < 12 || offset > length - 12) return false;
        var laneY = Player.Y + (roamer.Y - Player.Y) * offset / length;
        if (Math.Abs(front.Y - laneY) > 14) return false;

        var preferredY = roamer.Y + roamer.RoamSide * LaneDetourDepth;
        var bounds = roamer.MovementBounds;
        laneTargetY = preferredY >= bounds.Top && preferredY <= bounds.Bottom
            ? preferredY : Math.Clamp(roamer.Y - roamer.RoamSide * LaneDetourDepth, bounds.Top, bounds.Bottom);
        laneMoveAt = TickCount + LanePauseFrames;
        laneReadyAt = TickCount + LaneRepeatFrames;
        roamer.Move(0, 0, turn: false);
        return true;
    }

    private void StartEnemyAttack(CombatFighter e)
    {
        var type = e.Enemy!; var index = e.AttackCount % 3; bool leader = type.Id == "leader";
        bool heavy = type.Id == "guard" || leader && index == 2;
        int second = leader && index == 1 ? 18 : 0;
        var power = heavy ? (leader ? 1.5 : 1.3) : second > 0 ? .8 : 1;
        var move = new CombatMove
        {
            Id = heavy ? "enemy_heavy" : "enemy_jab", Name = heavy ? "重击预警" : second > 0 ? "二连预警" : "出拳预警",
            Power = power, Startup = (int)Math.Round((leader && heavy ? .85 : type.Warning) * 60),
            Active = heavy ? 6 : 4, Recovery = heavy ? 30 : 20, Cost = 0,
            Reach = 58, Depth = 22, Stun = heavy ? .32 : .2, Push = heavy ? 22 : 10,
            HitstopFrames = Catalog.ImpactFeedback ? heavy ? 4 : 2 : 0
        };
        if (!e.TryAttack(move, second)) return;
        e.AttackCount++; e.WaitingFrames = 0;
        e.Cooldown = (int)Math.Round((leader && e.Health <= type.Health * .4 ? 1.5 : type.Interval) * 60);
        permitOwner = e.Id; Events.Add(new("warning", e.Id, "player", 0, e.X, e.Y, move.Id, e.Facing));
    }

    private void ApplyAttack(CombatFighter source, IEnumerable<CombatFighter> targets)
    {
        if (source.ActivePulse < 0) return;
        var move = source.Attack!;
        foreach (var target in targets)
        {
            if (!source.InRange(target, move) || !source.RegisterTarget(target)) continue;
            int beforeHealth = target.Health; double beforeX = target.X;
            var hit = target.ReceiveHit(source, move, source == Player && move.IsLight ? rollCriticalPower : null);
            if (!hit.Applied) continue;
            Events.Add(new(hit.Blocked ? "block" : hit.GuardBroken ? "break" : hit.KnockedDown ? "down" : "hit", source.Id, target.Id, hit.Damage, beforeX, target.Y,
                move.Id, source.Facing, target.X - beforeX, hit.Critical));
            int stop = move.HitstopFrames > 0 ? move.HitstopFrames : move.IsLight || move.Id == "enemy_jab" ? 2 : 4;
            hitstop = Math.Max(hitstop, hit.Blocked && move.HitstopFrames > 0 ? Math.Min(stop, 2) : stop);
            if (source == Player)
            {
                int effectiveDamage = beforeHealth - target.Health;
                Statistics.DamageDealt += hit.Damage;
                Statistics.EffectiveDamage += effectiveDamage;
                bool effectiveHit = hit.Damage > 0 && !hit.Blocked;
                if (move.Id == CombatMove.AreaSkillId) Statistics.AreaDamage += effectiveDamage;
                else if (move.IsAreaSkill)
                    Statistics.RecordAdditionalArea(move.Id, casts: 0, hits: effectiveHit ? 1 : 0, damage: effectiveDamage);
                if (effectiveHit)
                {
                    if (hit.Critical) Statistics.CriticalHits++;
                    if (move.Id == CombatMove.AreaSkillId)
                    {
                        Statistics.AreaHits++;
                        if (++areaHitsThisCast == 2)
                        {
                            Statistics.AreaDoubleHits++;
                            Events.Add(new("area-double-hit", source.Id, "", 0, source.X, source.Y, move.Id));
                        }
                    }
                    source.ConfirmHit();
                    if (move.Id == "light2" && source.AttackFrame <= earlySweepUntilFrame &&
                        (Catalog.SplitControls || SweepCanBuffer))
                        QueueStrike("sweep", move);
                    if (move.Id == "light3" && (!Catalog.SplitControls || source.AttackSequence == linkedKickSequence) &&
                        Player.Stats.Weapon.ComboStaminaRestore > 0 && restoredSequence != source.AttackSequence)
                    {
                        restoredSequence = source.AttackSequence;
                        Statistics.StaminaReturns++;
                        Statistics.StaminaRestored += Player.RestoreStamina(Player.Stats.Weapon.ComboStaminaRestore);
                        Events.Add(new("restore", Player.Id, "", 0, Player.X, Player.Y));
                    }
                    if (Player.AttackHasRiposte && riposteHitSequence != source.AttackSequence)
                    { riposteHitSequence = source.AttackSequence; Statistics.RiposteHits++; Events.Add(new("riposte", Player.Id, target.Id, hit.Damage, target.X, target.Y)); }
                    if (hit.BreakBonus && breakHitSequence != source.AttackSequence)
                    { breakHitSequence = source.AttackSequence; Statistics.BreakHits++; Events.Add(new("break-bonus", Player.Id, target.Id, hit.Damage, target.X, target.Y)); }
                }
                if (move.Id == "light2") earlySweepUntilFrame = 0;
            }
            if (target == Player)
            {
                Statistics.DamageTaken += hit.Damage;
                if (hit.Blocked) Statistics.Blocks++; else Statistics.HitsTaken++;
                if (hit.PerfectGuard) { Statistics.PerfectGuards++; Events.Add(new("perfect", Player.Id, source.Id, 0, Player.X, Player.Y)); }
            }
        }
    }
}
