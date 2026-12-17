namespace DeskNest.Core;

/// <summary>A user-facing rule violation. <see cref="Reason"/> is an i18n key.</summary>
public sealed class GameRuleException(string reason) : Exception(reason)
{
    public string Reason { get; } = reason;
}

/// <summary>
/// The single source of truth for game progress. Every mutation goes through a method here,
/// which validates it, updates <see cref="Data"/> and emits <see cref="GameEvent"/>s for the UI.
/// Holds no engine references so it is fully testable.
/// </summary>
public sealed class GameState
{
    public SaveData Data { get; private set; }
    public Catalog Catalog { get; private set; }
    public I18n I18n { get; private set; }
    public IClock Clock { get; }
    public Rng Rng { get; private set; }
    public IReadOnlyList<InspirationDef> Inspirations { get; private set; } = [];
    public Edition Edition { get; }
    /// <summary>Level at which experience stops: lower in the demo.</summary>
    public int LevelCap => Edition == Edition.Demo ? Balance.DemoMaxLevel : Balance.MaxLevel;
    /// <summary>False only for gacha pieces the demo keeps back.</summary>
    public bool IsAvailable(PartDef part) => Edition != Edition.Demo || Balance.AvailableInDemo(part);
    private IEnumerable<PartDef> PullablePool => Edition == Edition.Demo ? Catalog.GachaPool.Where(IsAvailable) : Catalog.GachaPool;

    /// <summary>Raised with the effects of each operation (toasts, floating numbers, lines).</summary>
    public event Action<IReadOnlyList<GameEvent>>? Emitted;
    /// <summary>Raised whenever persisted data changed. The app uses it as an autosave hint.</summary>
    public event Action? Changed;

    private readonly List<GameEvent> _batch = [];
    private readonly Dictionary<string, long> _nextInspiration = [];
    private double _idleCoins;
    private int _keystrokeProgress;
    private long _lastTickMs;
    private long _lastSaveHintMs;
    private bool _dirty;
    private bool _hasLastTick;
    private bool _suppressSaveHint;

    /// <summary>Increments on every persisted change; the UI compares it to know when to rebuild.</summary>
    public int Revision { get; private set; }

    public GameState(SaveData data, Catalog catalog, I18n i18n, IClock clock, Rng rng,
        IReadOnlyList<InspirationDef> inspirations, Edition edition = Edition.Full)
    {
        Edition = edition;
        Data = data;
        Catalog = catalog;
        I18n = i18n;
        Clock = clock;
        Rng = rng;
        foreach (var oc in data.Ocs) ScheduleInspiration(oc, 0.2, 0.6);
        SetCatalog(catalog, inspirations);
    }

    public static SaveData NewSave(Catalog catalog, IClock clock, Func<int, string> defaultName)
    {
        var data = new SaveData
        {
            CreatedAt = clock.NowMs,
            LastSeen = clock.NowMs,
            Currencies = new Currencies { Coins = Balance.StarterCoins, Treats = 3 },
            SelectedOcId = null,
        };
        var look = catalog.StarterLook();
        var oc = new Oc
        {
            Id = Id.New("oc"),
            Name = defaultName(1),
            CreatedAt = clock.NowMs,
            LastInteractAt = clock.NowMs,
            Slots = look,
            UnlockedActs = [Act.Wave, Act.Jump],
            UnlockedExpressions = Catalog.Expressions.Where(e => e.Starter).Select(e => e.Id).ToList(),
        };
        foreach (var t in Catalog.AllTraits) oc.Traits[t] = 50;
        data.Ocs.Add(oc);
        data.SelectedOcId = oc.Id;
        foreach (var p in catalog.StarterParts) data.Discovered.Add(p.Id);
        return data;
    }

    // ---- plumbing ------------------------------------------------------------------

    private void Emit(EventKind kind, long amount = 0, string? itemId = null, string? ocId = null, string? text = null) =>
        _batch.Add(new GameEvent(kind, amount, itemId, ocId, text));

    private void Flush()
    {
        if (_batch.Count == 0) return;
        var events = _batch.ToArray();
        _batch.Clear();
        Emitted?.Invoke(events);
    }

    private void Touch()
    {
        Revision++;
        _dirty = true;
        if (!_suppressSaveHint) Changed?.Invoke();
    }

    /// <summary>High-frequency counters changed (keystrokes, idle drip): persist soon but don't rebuild the UI.</summary>
    private void Dirty() => _dirty = true;

    /// <summary>Run <paramref name="action"/> without firing the save hint (the caller flushes it).</summary>
    private void Quiet(Action action)
    {
        _suppressSaveHint = true;
        try { action(); }
        finally { _suppressSaveHint = false; }
    }

    public Oc RequireOc(string ocId) =>
        Data.Ocs.FirstOrDefault(o => o.Id == ocId) ?? throw new GameRuleException("error.ocNotFound");

    public PartDef RequirePart(string partId) =>
        Catalog.Find(partId) ?? throw new GameRuleException("error.itemNotFound");

    public Oc? SelectedOc => Data.Ocs.FirstOrDefault(o => o.Id == Data.SelectedOcId);

    public string Today => Clock.NowLocal.ToString("yyyy-MM-dd");

    /// <summary>Parts a player can ever discover (everything except their own uploads).</summary>
    public IReadOnlyList<PartDef> DiscoverableParts { get; private set; } = [];

    /// <summary>(Re)load the art catalog, e.g. after a pack was added. Called once from the constructor.</summary>
    public void SetCatalog(Catalog catalog, IReadOnlyList<InspirationDef> inspirations)
    {
        Catalog = catalog;
        Inspirations = inspirations;
        DiscoverableParts = catalog.Parts.Values.Where(p => p.Source != ItemSource.Custom).Where(IsAvailable).OrderBy(p => p.Id).ToList();
        foreach (var oc in Data.Ocs) oc.Colors = Catalog.ResolveColors(oc.Colors);
        // Drop equipped parts that no longer exist (pack removed) and fall back to starter pieces.
        foreach (var oc in Data.Ocs)
        {
            foreach (var slot in oc.Slots.Keys.ToList())
            {
                if (Catalog.Find(oc.Slots[slot]) == null)
                {
                    oc.Slots.Remove(slot);
                    if (Balance.RequiredSlots.Contains(slot) && Catalog.StarterFor(slot) is { } starter)
                        oc.Slots[slot] = starter.Id;
                }
            }
            oc.Colors = Catalog.ResolveColors(oc.Colors);
        }
    }

    public void SetI18n(I18n i18n) => I18n = i18n;

    public void SelectOc(string? ocId)
    {
        Data.SelectedOcId = ocId;
        Touch();
    }

    // ---- characters ----------------------------------------------------------------

    public Oc CreateOc(string name, Mode mode = Mode.Stand)
    {
        if (Data.Ocs.Count >= (Edition == Edition.Demo ? Balance.DemoMaxOcs : Balance.MaxOcs))
            throw new GameRuleException(Edition == Edition.Demo ? "error.demoLimit" : "error.tooManyOcs");
        name = name.Trim();
        if (name.Length == 0) name = I18n.T("oc.defaultName", ("n", Data.Ocs.Count + 1));
        if (name.Length > 16) name = name[..16];

        int active = Data.Ocs.Count(o => o.Active);
        var oc = new Oc
        {
            Id = Id.New("oc"),
            Name = name,
            CreatedAt = Clock.NowMs,
            LastInteractAt = Clock.NowMs,
            Active = active < Balance.MaxActiveOcs,
            Mode = mode,
            X = NextFreeX(),
            Colors = new OcColors
            {
                Skin = Rng.Next(Math.Max(1, Catalog.Palettes.Skin.Count)),
                Hair = Rng.Next(Math.Max(1, Catalog.Palettes.Hair.Count)),
                Eye = Rng.Next(Math.Max(1, Catalog.Palettes.Eye.Count)),
                Accent = Rng.Next(Math.Max(1, Catalog.Palettes.Accent.Count)),
            },
            Slots = Catalog.StarterLook(),
            UnlockedActs = [Act.Wave, Act.Jump],
            UnlockedExpressions = Catalog.Expressions.Where(e => e.Starter).Select(e => e.Id).ToList(),
        };
        foreach (var t in Catalog.AllTraits) oc.Traits[t] = 50;
        Data.Ocs.Add(oc);
        Data.SelectedOcId = oc.Id;
        ScheduleInspiration(oc, 0.3, 0.8);
        Emit(EventKind.Line, ocId: oc.Id, text: I18n.Pick(Rng, oc, "line.create", Mood.Happy, false) ?? "");
        Touch();
        Flush();
        return oc;
    }

    private float NextFreeX()
    {
        // Try a few random spots and keep the one farthest from existing characters.
        float best = 0.5f, bestGap = -1f;
        for (int i = 0; i < 12; i++)
        {
            float x = (float)(0.08 + 0.84 * Rng.NextDouble());
            float gap = Data.Ocs.Count == 0 ? 1f : Data.Ocs.Min(o => Math.Abs(o.X - x));
            if (gap > bestGap) { bestGap = gap; best = x; }
        }
        return best;
    }

    public void DeleteOc(string ocId)
    {
        var oc = RequireOc(ocId);
        Data.Ocs.Remove(oc);
        Data.Pending.Remove(oc.Id);
        _nextInspiration.Remove(oc.Id);
        Data.Inspirations.RemoveAll(r => r.OcId == oc.Id);
        if (Data.SelectedOcId == oc.Id) Data.SelectedOcId = Data.Ocs.FirstOrDefault()?.Id;
        if (Data.Ocs.Count == 0)
        {
            // Never leave the nest empty: a fresh buddy moves in.
            Data.SelectedOcId = null;
            CreateOc("", Mode.Stand);
        }
        Touch();
        Flush();
    }

    public void RenameOc(string ocId, string name)
    {
        var oc = RequireOc(ocId);
        name = (name ?? "").Trim();
        if (name.Length == 0) name = I18n.T("oc.unnamed");
        oc.Name = name.Length > 16 ? name[..16] : name;
        Touch();
    }

    public void SetActive(string ocId, bool active)
    {
        var oc = RequireOc(ocId);
        if (active && Data.Ocs.Count(o => o.Active && o.Id != ocId) >= Balance.MaxActiveOcs)
            throw new GameRuleException("error.tooManyActive");
        oc.Active = active;
        Touch();
    }

    public void SetMode(string ocId, Mode mode)
    {
        RequireOc(ocId).Mode = mode;
        Touch();
    }

    public void SetModeAll(Mode mode)
    {
        foreach (var oc in Data.Ocs.Where(o => o.Active)) oc.Mode = mode;
        Touch();
    }

    public void SetX(string ocId, float x)
    {
        RequireOc(ocId).X = float.IsFinite(x) ? Math.Clamp(x, 0f, 1f) : 0.5f;
        Touch();
    }

    public void SetScreen(string ocId, int screen)
    {
        RequireOc(ocId).Screen = Math.Max(0, screen);
        Touch();
    }

    public void SetSize(string ocId, float size)
    {
        RequireOc(ocId).Size = float.IsFinite(size) ? Math.Clamp(size, 0.5f, 2f) : 1f;
        Touch();
    }

    public void SetFacing(string ocId, int facing)
    {
        RequireOc(ocId).Facing = facing < 0 ? -1 : 1;
        Touch();
    }

    public void SetColors(string ocId, OcColors colors)
    {
        RequireOc(ocId).Colors = Catalog.ResolveColors(colors);
        Touch();
    }

    public void CycleColor(string ocId, TintChannel channel, int delta)
    {
        var oc = RequireOc(ocId);
        int n = Catalog.Palettes.Of(channel).Count;
        if (n == 0) return;
        var c = oc.Colors;
        int Next(int v) => ((v + delta) % n + n) % n;
        oc.Colors = channel switch
        {
            TintChannel.Skin => New(c, Next(c.Skin), c.Hair, c.Eye, c.Accent),
            TintChannel.Hair => New(c, c.Skin, Next(c.Hair), c.Eye, c.Accent),
            TintChannel.Eye => New(c, c.Skin, c.Hair, Next(c.Eye), c.Accent),
            TintChannel.Accent => New(c, c.Skin, c.Hair, c.Eye, Next(c.Accent)),
            _ => c,
        };
        Touch();
    }

    private static OcColors New(OcColors c, int skin, int hair, int eye, int accent) =>
        new() { Skin = skin, Hair = hair, Eye = eye, Accent = accent };

    public void SetTopic(string ocId, TopicFields topic)
    {
        var oc = RequireOc(ocId);
        oc.Topic = new TopicFields
        {
            Claim = Trim(topic.Claim, 12),
            Prefix = Trim(topic.Prefix, 24),
            Suffix = Trim(topic.Suffix, 24),
            UserCall = Trim(topic.UserCall, 16),
            Persona = Trim(topic.Persona, 200),
        };
        Touch();
    }

    private static string Trim(string? s, int max) => (s ?? "").Trim() is { Length: > 0 } t ? t[..Math.Min(t.Length, max)] : "";

    // ---- wardrobe ------------------------------------------------------------------

    public int CountOwned(string partId) => Data.Inventory.GetValueOrDefault(partId, 0);

    public int WearingCount(string partId) => Data.Ocs.Count(o => o.Slots.ContainsValue(partId));

    public bool Owns(PartDef part) =>
        part.Source is ItemSource.Starter or ItemSource.Custom || CountOwned(part.Id) > 0;

    /// <summary>True when at least one spare copy exists for a new wearer.</summary>
    public bool CanEquip(PartDef part) =>
        part.Source is ItemSource.Starter or ItemSource.Custom || WearingCount(part.Id) < CountOwned(part.Id);

    public bool IsEquippedSomewhere(string partId) => WearingCount(partId) > 0;

    public void Equip(string ocId, string partId)
    {
        var oc = RequireOc(ocId);
        var part = RequirePart(partId);
        if (!Owns(part)) throw new GameRuleException("error.notOwned");
        if (!CanEquip(part) && oc.Slots.GetValueOrDefault(part.Slot) != part.Id)
            throw new GameRuleException("error.copyInUse");
        oc.Slots[part.Slot] = part.Id;
        Touch();
        Flush();
    }

    /// <summary>Put back the free starter pieces in every slot.</summary>
    public void ResetLook(string ocId)
    {
        RequireOc(ocId).Slots = Catalog.StarterLook();
        Touch();
    }

    public void Unequip(string ocId, Slot slot)
    {
        var oc = RequireOc(ocId);
        oc.Slots.Remove(slot);
        if (Balance.RequiredSlots.Contains(slot) && Catalog.StarterFor(slot) is { } starter)
            oc.Slots[slot] = starter.Id;
        Touch();
    }

    public void RandomizeLook(string ocId)
    {
        var oc = RequireOc(ocId);
        foreach (var slot in Catalog.AllSlots)
        {
            var options = Catalog.BySlot[slot].Where(p => Owns(p) && (CanEquip(p) || oc.Slots.GetValueOrDefault(slot) == p.Id)).ToList();
            bool required = Balance.RequiredSlots.Contains(slot);
            if (options.Count == 0)
            {
                if (!required) oc.Slots.Remove(slot);
                continue;
            }
            // Optional slots sometimes stay empty so silhouettes stay readable.
            if (!required && Rng.Chance(0.3))
            {
                oc.Slots.Remove(slot);
                continue;
            }
            // Rarer pieces show up less often in a random look.
            var weights = options.Select(p => p.Rarity switch { Rarity.N => 10, Rarity.R => 5, Rarity.S => 2, _ => 1 }).ToList();
            int idx = Rng.PickIndex(weights);
            oc.Slots[slot] = options[Math.Max(0, idx)].Id;
        }
        var pal = Catalog.Palettes;
        oc.Colors = new OcColors
        {
            Skin = Rng.Next(Math.Max(1, pal.Skin.Count)),
            Hair = Rng.Next(Math.Max(1, pal.Hair.Count)),
            Eye = Rng.Next(Math.Max(1, pal.Eye.Count)),
            Accent = Rng.Next(Math.Max(1, pal.Accent.Count)),
        };
        oc.Rerolls++;
        Touch();
    }

    public bool UnlockAct(string ocId, Act act)
    {
        var oc = RequireOc(ocId);
        var def = Catalog.Acts.FirstOrDefault(a => a.Id == act);
        if (def == null || oc.UnlockedActs.Contains(act)) return false;
        if (Data.Currencies.SkillPoints < def.Cost) throw new GameRuleException("error.noSkillPoints");
        Data.Currencies.SkillPoints -= def.Cost;
        oc.UnlockedActs.Add(act);
        Emit(EventKind.Act, ocId: oc.Id, text: Catalog.ActKey(act));
        Touch();
        Flush();
        return true;
    }

    public bool UnlockExpression(string ocId, Emotion expression)
    {
        var oc = RequireOc(ocId);
        var def = Catalog.Expressions.FirstOrDefault(e => e.Id == expression);
        if (def == null || oc.UnlockedExpressions.Contains(expression)) return false;
        if (Data.Currencies.Gems < def.Cost) throw new GameRuleException("error.noGems");
        Data.Currencies.Gems -= def.Cost;
        oc.UnlockedExpressions.Add(expression);
        Emit(EventKind.Expression, ocId: oc.Id, text: Catalog.ExpressionKey(expression));
        Touch();
        Flush();
        return true;
    }

    // ---- items ---------------------------------------------------------------------

    public void AddItem(string partId, int count = 1)
    {
        if (count <= 0) return;
        Data.Inventory[partId] = CountOwned(partId) + count;
        Data.Discovered.Add(partId);
        Emit(EventKind.Item, count, partId);
        CheckMilestones();
    }

    public int Dismantle(string partId, int count = 1)
    {
        var part = RequirePart(partId);
        int available = CountOwned(partId) - WearingCount(partId);
        int take = Math.Min(count, available);
        if (take <= 0) throw new GameRuleException("error.noneToDismantle");
        int left = CountOwned(partId) - take;
        if (left <= 0) Data.Inventory.Remove(partId); else Data.Inventory[partId] = left;
        int shards = Balance.DismantleShards(part.Rarity) * take;
        Data.Currencies.Shards += shards;
        Emit(EventKind.Shards, shards);
        Touch();
        Flush();
        return take;
    }

    public PartDef Craft(string partId)
    {
        var part = RequirePart(partId);
        if (part.Source == ItemSource.Custom) throw new GameRuleException("error.itemNotFound");
        if (!IsAvailable(part)) throw new GameRuleException("error.demoLocked");
        int cost = Balance.CraftCost(part.Rarity);
        if (Data.Currencies.Shards < cost) throw new GameRuleException("error.notEnoughShards");
        Data.Currencies.Shards -= cost;
        AddItem(part.Id);
        Emit(EventKind.Shards, -cost);
        Touch();
        Flush();
        return part;
    }

    /// <summary>Three identical copies become one piece of the next rarity.</summary>
    public PartDef Synthesize(string partId)
    {
        var part = RequirePart(partId);
        if (part.Source != ItemSource.Gacha) throw new GameRuleException("error.cannotSynthesize");
        if (part.Rarity == Rarity.SS) throw new GameRuleException("error.maxRarity");
        int available = CountOwned(partId) - WearingCount(partId);
        if (available < 3) throw new GameRuleException("error.needThree");

        Rarity next = part.Rarity switch { Rarity.N => Rarity.R, Rarity.R => Rarity.S, _ => Rarity.SS };
        if (Edition == Edition.Demo && next > Rarity.R) throw new GameRuleException("error.demoLocked");
        var pool = PullablePool.Where(p => p.Slot == part.Slot && p.Rarity == next).ToList();
        if (pool.Count == 0) pool = PullablePool.Where(p => p.Category == part.Category && p.Rarity == next).ToList();
        if (pool.Count == 0) throw new GameRuleException("error.noUpgrade");

        int left = CountOwned(partId) - 3;
        if (left <= 0) Data.Inventory.Remove(partId); else Data.Inventory[partId] = left;
        var result = Rng.Pick(pool);
        AddItem(result.Id);
        Data.Stats.TotalSynthesis++;
        Emit(EventKind.Capsule, itemId: result.Id, text: "synthesize");
        Touch();
        Flush();
        return result;
    }

    // ---- capsule machine -----------------------------------------------------------

    public void Draw(int count)
    {
        if (count is not (1 or 10)) throw new ArgumentOutOfRangeException(nameof(count));
        int cost = count == 10 ? Balance.CapsuleTenCost : Balance.CapsuleCost;
        if (Data.Currencies.Coins < cost) throw new GameRuleException("error.noCoins");
        Data.Currencies.Coins -= cost;
        Emit(EventKind.Coins, -cost);

        var pulled = new List<PartDef>(count);
        for (int i = 0; i < count; i++)
            pulled.Add(PickFromPool(RollRarity()) ?? throw new InvalidOperationException("The capsule machine has no items."));
        // A ten-pull always contains at least one Rare.
        if (count == 10 && pulled.All(p => p.Rarity == Rarity.N))
        {
            var rare = PickFromPool(Rarity.R);
            if (rare != null) pulled[^1] = rare;
        }

        foreach (var p in pulled)
        {
            AddItem(p.Id);
            Emit(EventKind.Capsule, itemId: p.Id, text: p.Rarity.ToString());
        }
        Touch();
        Flush();
    }

    public Rarity RollRarity()
    {
        var pity = Data.Pity;
        pity.SinceS++;
        pity.SinceSS++;
        pity.Total++;

        Rarity r;
        if (pity.SinceSS >= Balance.PitySS)
        {
            r = Rarity.SS;
        }
        else if (pity.SinceS >= Balance.PityS)
        {
            double s = Balance.Rates.First(x => x.Rarity == Rarity.S).Rate;
            double ss = Balance.Rates.First(x => x.Rarity == Rarity.SS).Rate;
            r = Rng.Chance(ss / (s + ss)) ? Rarity.SS : Rarity.S;
        }
        else
        {
            double roll = Rng.NextDouble();
            r = Rarity.N;
            foreach (var (rarity, rate) in Balance.Rates)
            {
                if (roll < rate) { r = rarity; break; }
                roll -= rate;
            }
        }

        // The pity counters keep ticking in the demo, so a demo player's fiftieth pull still lands in the full game.
        if (Edition == Edition.Demo && r > Rarity.R) r = Rarity.R;
        if (r >= Rarity.S) pity.SinceS = 0;
        if (r == Rarity.SS) pity.SinceSS = 0;
        return r;
    }

    private PartDef? PickFromPool(Rarity rarity)
    {
        for (var r = rarity; r >= Rarity.N; r--)
        {
            var options = PullablePool.Where(p => p.Rarity == r).ToList();
            if (options.Count > 0) return Rng.Pick(options);
            if (r == Rarity.N) break;
        }
        return null;
    }

    private void CheckMilestones()
    {
        int discovered = DiscoverableParts.Count(p => Data.Discovered.Contains(p.Id));
        for (int k = Balance.MilestoneStep; k <= discovered; k += Balance.MilestoneStep)
        {
            string key = "disc" + k;
            if (Data.ClaimedMilestones.Contains(key)) continue;
            Data.ClaimedMilestones.Add(key);
            Data.Currencies.Gems += Balance.MilestoneGems;
            Emit(EventKind.Gems, Balance.MilestoneGems);
            Emit(EventKind.Milestone, k);
        }

        foreach (var group in DiscoverableParts.Where(p => p.Set != null && p.Starter == false).GroupBy(p => p.Set!))
        {
            var list = group.ToList();
            if (list.Count < 3 || list.Any(p => !Data.Discovered.Contains(p.Id))) continue;
            string key = "set:" + group.Key;
            if (Data.ClaimedMilestones.Contains(key)) continue;
            Data.ClaimedMilestones.Add(key);
            Data.Currencies.Gems += 5;
            Emit(EventKind.Gems, 5);
            Emit(EventKind.Milestone, text: key);
        }

        // The demo has a finish line: every piece it offers, discovered at least once.
        if (Edition == Edition.Demo && !Data.ClaimedMilestones.Contains("demoComplete") && DiscoverableParts.All(p => Data.Discovered.Contains(p.Id)))
        {
            Data.ClaimedMilestones.Add("demoComplete");
            Emit(EventKind.Milestone, text: "demoComplete");
        }
    }

    // ---- currencies & progression --------------------------------------------------

    public void AddCoins(long amount)
    {
        if (amount == 0) return;
        Data.Currencies.Coins = Math.Max(0, Data.Currencies.Coins + amount);
        if (amount > 0) Data.Stats.TotalCoinsEarned += amount;
    }

    public void AddGems(int amount)
    {
        Data.Currencies.Gems = Math.Max(0, Data.Currencies.Gems + amount);
        if (amount != 0) Emit(EventKind.Gems, amount);
    }

    public void AddExp(Oc oc, int amount)
    {
        if (amount <= 0 || oc.Level >= LevelCap) return;
        oc.Exp += amount;
        Emit(EventKind.Exp, amount, ocId: oc.Id);
        while (oc.Level < LevelCap)
        {
            int need = Balance.ExpToNext(oc.Level);
            if (oc.Exp < need) break;
            oc.Exp -= need;
            oc.Level++;
            Data.Currencies.SkillPoints++;
            Data.Currencies.Gems += oc.Level % 5 == 0 ? 3 : 1;
            Emit(EventKind.LevelUp, oc.Level, ocId: oc.Id);
            Emit(EventKind.SkillPoints, 1);
            Emit(EventKind.Gems, oc.Level % 5 == 0 ? 3 : 1);
        }
        if (oc.Level >= LevelCap) oc.Exp = 0;
    }

    public void AddFriendship(Oc oc, int amount)
    {
        int before = oc.Friendship;
        oc.Friendship = Math.Clamp(oc.Friendship + amount, 0, 1000);
        if (oc.Friendship != before) Emit(EventKind.Friendship, oc.Friendship - before, ocId: oc.Id);
    }

    private void AddTrait(Oc oc, Trait trait, int delta)
    {
        if (delta == 0) return;
        int before = oc.TraitValue(trait);
        oc.Traits[trait] = Math.Clamp(before + delta, 0, 100);
        Emit(EventKind.Trait, oc.Traits[trait] - before, ocId: oc.Id, text: Catalog.TraitKey(trait));
    }

    private void RollDaily()
    {
        string today = Today;
        var s = Data.Stats;
        if (s.KeystrokeDay != today)
        {
            s.BestKeystrokeDay = Math.Max(s.BestKeystrokeDay, s.KeystrokesToday);
            s.KeystrokesToday = 0;
            s.KeystrokeDay = today;
            _keystrokeProgress = 0;
        }
    }

    // ---- hands-on interaction ------------------------------------------------------

    /// <summary>A pat on the head. Returns false when the daily cap muted the rewards.</summary>
    public bool Pat(string ocId)
    {
        var oc = RequireOc(ocId);
        TouchOc(oc);
        if (oc.PetDay != Today) { oc.PetDay = Today; oc.PetsToday = 0; }
        bool rewarded = oc.PetsToday < Balance.PatDailyCap;
        if (rewarded)
        {
            oc.PetsToday++;
            AddFriendship(oc, Balance.PatFriendship);
            AddExp(oc, Balance.PatExp);
            if (Rng.Chance(0.12))
            {
                long coins = Rng.Next(1, 4);
                AddCoins(coins);
                Emit(EventKind.Coins, coins);
            }
        }
        oc.Pets++;
        Data.Stats.TotalPets++;
        Touch();
        Flush();
        return rewarded;
    }

    /// <summary>One tick of a long press on the head (the UI repeats this while held).</summary>
    public bool Stroke(string ocId)
    {
        var oc = RequireOc(ocId);
        TouchOc(oc);
        if (oc.PetsToday >= Balance.StrokeDailyCap) return false;
        oc.PetsToday++;
        AddFriendship(oc, Balance.StrokeFriendship);
        oc.Pets++;
        Data.Stats.TotalPets++;
        Touch();
        Flush();
        return true;
    }

    public void Poke(string ocId)
    {
        var oc = RequireOc(ocId);
        TouchOc(oc);
        AddFriendship(oc, Balance.PokeFriendship);
        AddExp(oc, Balance.PokeExp);
        Touch();
        Flush();
    }

    public void Feed(string ocId)
    {
        var oc = RequireOc(ocId);
        if (Data.Currencies.Treats <= 0) throw new GameRuleException("error.noTreats");
        TouchOc(oc);
        Data.Currencies.Treats--;
        oc.Fed++;
        AddFriendship(oc, Balance.FeedFriendship);
        AddExp(oc, Balance.FeedExp);
        Emit(EventKind.Treats, -1);
        Touch();
        Flush();
    }

    /// <summary>A random thing to say when clicked or when the mood strikes.</summary>
    public string? Line(Oc oc, string pool, Mood? mood = null)
    {
        var m = mood ?? MoodOf(oc);
        string? text = I18n.Pick(Rng, oc, "line." + pool, m);
        if (text == null) return null;
        Emit(EventKind.Line, ocId: oc.Id, text: text);
        Flush();
        return text;
    }

    private void TouchOc(Oc oc) => oc.LastInteractAt = Clock.NowMs;

    public Mood MoodOf(Oc oc)
    {
        int hour = Clock.NowLocal.Hour;
        if (hour < 6 || hour >= 23) return Mood.Sleepy;
        if (Data.Focus.Running && oc.Mode == Mode.Row) return Mood.Focus;
        double idleHours = (Clock.NowMs - oc.LastInteractAt) / 3_600_000.0;
        if (idleHours > 24) return oc.TraitValue(Trait.Mischief) > 60 ? Mood.Grumpy : Mood.Lonely;
        if (oc.TraitValue(Trait.Shyness) > 72) return Mood.Shy;
        if (oc.Friendship > 600 && oc.TraitValue(Trait.Affection) > 58) return Mood.Happy;
        if (oc.TraitValue(Trait.Energy) > 75) return Mood.Excited;
        return Mood.Neutral;
    }

    // ---- keystrokes ----------------------------------------------------------------

    /// <summary>Called for every physical key press on the keyboard. Only timing is used; the key itself is never seen here.</summary>
    public void OnKeystroke()
    {
        RollDaily();
        Data.Stats.TotalKeystrokes++;
        Data.Stats.KeystrokesToday++;

        var row = Data.Ocs.Where(o => o.Active && o.Mode == Mode.Row).ToList();
        foreach (var oc in row) oc.Keystrokes++;

        if (++_keystrokeProgress >= Balance.KeystrokesPerExpTick)
        {
            _keystrokeProgress = 0;
            foreach (var oc in row) AddExp(oc, Balance.ExpPerKeystrokeTick);
        }

        if (row.Count > 0 && Rng.Chance(Balance.KeystrokeDropChance * Math.Sqrt(row.Count)))
        {
            int idx = Rng.PickIndex(Balance.KeystrokeDrops.Select(d => d.Weight).ToList());
            if (idx >= 0)
            {
                long coins = Balance.KeystrokeDrops[idx].Coins;
                AddCoins(coins);
                Emit(EventKind.Coins, coins, ocId: Rng.Pick(row).Id, text: "typing");
            }
        }
        Dirty();
        Flush();
    }

    public long KeystrokeProgressToNextExp => Balance.KeystrokesPerExpTick - _keystrokeProgress;

    // ---- inspirations --------------------------------------------------------------

    private void ScheduleInspiration(Oc oc, double minFactor = 1.0, double maxFactor = 1.0)
    {
        double curiosity = oc.TraitValue(Trait.Curiosity) / 100.0;
        double factor = (1.4 - 0.8 * curiosity) * (minFactor + (maxFactor - minFactor) * Rng.NextDouble());
        double baseSec = Balance.InspirationIntervalSec[0] + (Balance.InspirationIntervalSec[1] - Balance.InspirationIntervalSec[0]) * Rng.NextDouble();
        _nextInspiration[oc.Id] = Clock.NowMs + (long)(baseSec * factor * 1000);
    }

    public bool HasPendingInspiration(string ocId) => Data.Pending.ContainsKey(ocId);

    public InspirationDef? PendingDef(string ocId) =>
        Data.Pending.TryGetValue(ocId, out var p) ? Inspirations.FirstOrDefault(d => d.Id == p.Id) : null;

    private InspirationDef? PickInspiration(Oc oc)
    {
        string hhmm = Clock.NowLocal.ToString("HH:mm");
        var valid = new List<InspirationDef>();
        foreach (var def in Inspirations)
        {
            if (oc.Level < def.MinLevel || oc.Friendship < def.MinFriendship) continue;
            if (def.Time != null && !InWindow(hhmm, def.Time)) continue;
            var last = Data.Inspirations.FirstOrDefault(r => r.OcId == oc.Id && r.Id == def.Id);
            if (last != null && Clock.NowMs - last.At < def.CooldownSec * 1000L) continue;
            valid.Add(def);
        }
        if (valid.Count == 0) return null;
        int idx = Rng.PickIndex(valid.Select(d => d.Weight).ToList());
        return valid[idx < 0 ? 0 : idx];
    }

    public static bool InWindow(string hhmm, string window)
    {
        if (TimeOnly.TryParse(hhmm, out var now) && window.Split('-') is [var a, var b]
            && TimeOnly.TryParse(a, out var start) && TimeOnly.TryParse(b, out var end))
        {
            return start <= end ? now >= start && now < end : now >= start || now < end; // windows may cross midnight
        }
        return true;
    }

    public void ResolveInspiration(string ocId, int optionIndex)
    {
        var oc = RequireOc(ocId);
        var def = PendingDef(ocId) ?? throw new GameRuleException("error.noInspiration");
        if (optionIndex < 0 || optionIndex >= def.Options.Count) throw new GameRuleException("error.noInspiration");
        var opt = def.Options[optionIndex];

        TouchOc(oc);
        if (opt.Coins > 0)
        {
            long coins = opt.CoinMax > opt.Coins ? Rng.Next(opt.Coins, opt.CoinMax + 1) : opt.Coins;
            AddCoins(coins);
            Emit(EventKind.Coins, coins);
        }
        if (opt.Gems > 0) AddGems(opt.Gems);
        if (opt.Treats > 0) { Data.Currencies.Treats += opt.Treats; Emit(EventKind.Treats, opt.Treats); }
        AddFriendship(oc, opt.Friendship);
        foreach (var (trait, delta) in opt.Traits) AddTrait(oc, trait, delta);
        AddExp(oc, opt.Exp);
        if (opt.Item != null && Catalog.Find(opt.Item) is { } gift && IsAvailable(gift)) AddItem(gift.Id);

        Data.Inspirations.Add(new InspirationRecord { Id = def.Id, OcId = oc.Id, At = Clock.NowMs, Option = optionIndex });
        if (Data.Inspirations.Count > 400) Data.Inspirations.RemoveRange(0, Data.Inspirations.Count - 400);
        Data.Pending.Remove(ocId);
        ScheduleInspiration(oc);
        Emit(EventKind.Line, ocId: oc.Id, text: $"insp.{def.Id}.o{optionIndex}r");
        Touch();
        Flush();
    }

    public void DismissInspiration(string ocId)
    {
        if (Data.Pending.Remove(ocId))
        {
            ScheduleInspiration(RequireOc(ocId), 0.3, 0.6);
            Touch();
        }
    }

    // ---- time ----------------------------------------------------------------------

    /// <summary>Advance the simulation by <paramref name="dtSeconds"/> of real time.</summary>
    public void Tick(double dtSeconds)
    {
        if (dtSeconds <= 0) return;
        long now = Clock.NowMs;
        if (_hasLastTick && now - _lastTickMs > 120_000)
        {
            // The app was asleep or suspended: treat the gap as offline time.
            var gain = OfflineGain(now - _lastTickMs);
            if (gain > 0)
            {
                AddCoins(gain);
                Emit(EventKind.Coins, gain, text: "offline");
            }
            _lastTickMs = now;
            Data.LastSeen = now;
            Flush();
            return;
        }
        _lastTickMs = now;
        _hasLastTick = true;
        Data.LastSeen = now;

        double dt = Math.Min(dtSeconds, 5);
        Data.Stats.PlaySeconds += (long)Math.Round(dt);

        double rate = 0;
        foreach (var oc in Data.Ocs) if (oc.Active) rate += Balance.IdleCoinsPerSec * Balance.IdleMultiplier(oc);
        _idleCoins += rate * dt;
        long whole = (long)_idleCoins;
        if (whole > 0)
        {
            _idleCoins -= whole;
            AddCoins(whole);
        }

        // Inspirations appear while the app is open.
        foreach (var oc in Data.Ocs)
        {
            if (!oc.Active || oc.Mode == Mode.Row) continue;
            bool pending = Data.Pending.ContainsKey(oc.Id);
            if (!pending && _nextInspiration.TryGetValue(oc.Id, out long next) && now >= next)
            {
                var def = PickInspiration(oc);
                if (def != null)
                {
                    Data.Pending[oc.Id] = new PendingInspiration { Id = def.Id, Since = now };
                    Emit(EventKind.Line, ocId: oc.Id, text: "insp.pending");
                    Touch();
                }
                else
                {
                    _nextInspiration[oc.Id] = now + 300_000;
                }
            }
        }
        foreach (var key in Data.Pending.Where(kv => now - kv.Value.Since > Balance.InspirationExpireSec * 1000L).Select(kv => kv.Key).ToList())
        {
            Data.Pending.Remove(key);
            if (Data.Ocs.Any(o => o.Id == key)) ScheduleInspiration(Data.Ocs.First(o => o.Id == key), 0.4, 0.7);
            Touch();
        }

        // Guests go home.
        if (Data.Guests.Any(g => now - g.ArrivedAt > g.Duration * 1000L))
        {
            Data.Guests.RemoveAll(g => now - g.ArrivedAt > g.Duration * 1000L);
            Touch();
        }

        // Focus session finished.
        var focus = Data.Focus;
        if (focus.Running && now >= focus.EndAt)
        {
            focus.Running = false;
            long coins = (long)focus.Minutes * Balance.FocusCoinsPerMinute;
            int exp = focus.Minutes * Balance.FocusExpPerMinute;
            AddCoins(coins);
            Emit(EventKind.Coins, coins, text: "focus");
            foreach (var oc in Data.Ocs.Where(o => o.Active && o.Mode == Mode.Row)) AddExp(oc, exp);
            Emit(EventKind.FocusDone, focus.Minutes);
            Touch();
        }

        if (_dirty && now - _lastSaveHintMs > 10_000)
        {
            _dirty = false;
            _lastSaveHintMs = now;
            Changed?.Invoke();
        }
        if (_batch.Count > 0) Flush();
    }

    /// <summary>Turn the text of a Line event (an i18n key) into final prose for the given character.</summary>
    public string TextFor(Oc oc, string text)
    {
        if (text.StartsWith("insp.") || text.StartsWith("line.")) return I18n.Fill(text, oc, MoodOf(oc));
        return text;
    }

    /// <summary>Coins earned while the app was closed, before applying them.</summary>
    public (long Coins, long Seconds) OfflineGain()
    {
        long gap = Math.Max(0, Clock.NowMs - Data.LastSeen);
        long cap = Math.Max(0, Data.Settings.OfflineCapHours) * 3_600_000L;
        if (cap == 0) return (0, 0);
        long capped = Math.Min(gap, cap);
        double rate = 0;
        foreach (var oc in Data.Ocs) if (oc.Active) rate += Balance.IdleCoinsPerSec * Balance.IdleMultiplier(oc);
        long coins = (long)(rate * capped / 1000.0 * Balance.OfflineEfficiency);
        return (coins, capped / 1000);
    }

    private long OfflineGain(long gapMs)
    {
        long cap = Math.Max(0, Data.Settings.OfflineCapHours) * 3_600_000L;
        long capped = Math.Min(Math.Max(0, gapMs), cap);
        double rate = 0;
        foreach (var oc in Data.Ocs) if (oc.Active) rate += Balance.IdleCoinsPerSec * Balance.IdleMultiplier(oc);
        return (long)(rate * capped / 1000.0 * Balance.OfflineEfficiency);
    }

    public (long Coins, long Seconds) ApplyOfflineGain()
    {
        var (coins, seconds) = OfflineGain();
        if (coins > 0)
        {
            AddCoins(coins);
            Emit(EventKind.Coins, coins, text: "offline");
        }
        Data.LastSeen = Clock.NowMs;
        Flush();
        return (coins, seconds);
    }

    public bool CanClaimDailyGift => Data.Stats.DailyGiftDay != Today;

    public bool ClaimDailyGift()
    {
        if (!CanClaimDailyGift) return false;
        Data.Stats.DailyGiftDay = Today;
        AddCoins(Balance.DailyGiftCoins);
        AddGems(Balance.DailyGiftGems);
        Data.Currencies.Treats += Balance.DailyGiftTreats;
        Emit(EventKind.Coins, Balance.DailyGiftCoins);
        Emit(EventKind.Treats, Balance.DailyGiftTreats);
        Emit(EventKind.DailyGift);
        Touch();
        Flush();
        return true;
    }

    // ---- focus timer ---------------------------------------------------------------

    public void StartFocus(int minutes)
    {
        if (Data.Focus.Running) throw new GameRuleException("error.focusRunning");
        minutes = Math.Clamp(minutes, 5, 120);
        Data.Focus.Running = true;
        Data.Focus.Minutes = minutes;
        Data.Focus.EndAt = Clock.NowMs + minutes * 60_000L;
        Touch();
    }

    public void StopFocus()
    {
        if (!Data.Focus.Running) return;
        Data.Focus.Running = false;
        Touch();
    }

    public int FocusRemainingSeconds => Data.Focus.Running ? (int)Math.Max(0, (Data.Focus.EndAt - Clock.NowMs) / 1000) : 0;

    // ---- visits --------------------------------------------------------------------

    public VisitCard ExportVisitCard(string ocId)
    {
        var oc = RequireOc(ocId);
        return new VisitCard
        {
            Name = oc.Name,
            Message = I18n.T("visit.message", ("name", oc.Name)),
            Slots = new Dictionary<Slot, string>(oc.Slots),
            Colors = new OcColors { Skin = oc.Colors.Skin, Hair = oc.Colors.Hair, Eye = oc.Colors.Eye, Accent = oc.Colors.Accent },
            Traits = new Dictionary<Trait, int>(oc.Traits),
            Level = oc.Level,
            PackId = Catalog.Base.Id,
            ExportedAt = Clock.NowMs,
        };
    }

    public GuestVisit ImportVisitCard(VisitCard card, int durationSec = 1800)
    {
        card.Name = Trim(card.Name, 16) is { Length: > 0 } n ? n : I18n.T("guest.unnamed");
        card.Message = Trim(card.Message, 80);
        // Only parts that exist locally can be worn; the rest fall back to starter pieces.
        foreach (var key in card.Slots.Keys.ToList())
            if (Catalog.Find(card.Slots[key]) == null) card.Slots.Remove(key);
        var visit = new GuestVisit { Card = card, ArrivedAt = Clock.NowMs, Duration = Math.Clamp(durationSec, 60, 86_400) };
        Data.Guests.Add(visit);
        if (Data.Guests.Count > 6) Data.Guests.RemoveAt(0);
        Touch();
        Flush();
        return visit;
    }

    public void SendGuestHome(int index)
    {
        if (index >= 0 && index < Data.Guests.Count)
        {
            Data.Guests.RemoveAt(index);
            Touch();
        }
    }

    // ---- settings ------------------------------------------------------------------

    public void UpdateSettings(Action<Settings> change)
    {
        change(Data.Settings);
        Data.Settings.Opacity = float.IsFinite(Data.Settings.Opacity) ? Math.Clamp(Data.Settings.Opacity, 0.25f, 1f) : 1f;
        Data.Settings.OfflineCapHours = Math.Clamp(Data.Settings.OfflineCapHours, 0, 72);
        Data.Settings.MaxFps = Math.Clamp(Data.Settings.MaxFps, 15, 144);
        Touch();
    }

    public void MarkTutorialDone()
    {
        Data.TutorialDone = true;
        Touch();
    }

    public void AddCustomPart(PartDef part)
    {
        Data.CustomParts.RemoveAll(p => p.Name == part.Name);
        Data.CustomParts.Add(part);
        Data.Discovered.Add(part.Id);
        Touch();
    }

    public void RemoveCustomPart(PartDef part)
    {
        Data.CustomParts.RemoveAll(p => p.Name == part.Name);
        Data.Inventory.Remove(part.Id);
        foreach (var oc in Data.Ocs)
            foreach (var slot in oc.Slots.Where(kv => kv.Value == part.Id).Select(kv => kv.Key).ToList())
                oc.Slots.Remove(slot);
        Touch();
    }

    /// <summary>Re-index every pack plus the custom pieces; custom pieces live in the save, not in a pack folder.</summary>
    public void RefreshCatalog()
    {
        SetCatalog(new Catalog(Catalog.Packs, Data.CustomParts), Inspirations);
    }
}
