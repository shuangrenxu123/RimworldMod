using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace NullIE;

[DefOf]
public static class VexFactoryDefs
{
    public static SitePartDef NullIE_Vex_FactorySite, NullIE_Vex_FirstSite, NullIE_Vex_GraveSite;
    public static ThingDef NullIE_Vex_Line, NullIE_Vex_FirstBody, NullIE_Vex_Generator, NullIE_Vex_Link, NullIE_Vex_FirstCore, NullIE_Vex_Biomass;
    public static PawnKindDef NullIE_Vex_Scrapper, NullIE_Vex_Ripsaw, NullIE_Vex_Ironclad;
    public static ResearchProjectDef NullIE_Vex_AdvancedSymbiosis;
    public static LetterDef NullIE_Vex_SalvageOffer;
    static VexFactoryDefs() => DefOfHelper.EnsureInitializedInCtor(typeof(VexFactoryDefs));
}

public sealed class VexFactoryHistory : GameComponent
{
    public bool firstDefeated;
    public VexFactoryHistory(Game game) { }
    public override void ExposeData() => Scribe_Values.Look(ref firstDefeated, "nullIE_FirstDefeated");
    internal static VexFactoryHistory History => Current.Game.GetComponent<VexFactoryHistory>();
}

internal static class VexSites
{
    internal static bool Exists(SitePartDef part) => Find.WorldObjects.Sites.Any(s => s.MainSitePartDef == part);
    internal static bool Open(Map origin, SitePartDef part)
    {
        if (Faction.OfInsects == null || Exists(part) || (part == VexFactoryDefs.NullIE_Vex_FirstSite && VexFactoryHistory.History.firstDefeated) ||
            !TileFinder.TryFindNewSiteTile(out var tile, origin.Tile, 3, 12)) return false;
        var site = SiteMaker.MakeSite(part, tile, Faction.OfInsects, false);
        site.parts[0].parms.randomValue = 0;
        Find.WorldObjects.Add(site);
        if (part != VexFactoryDefs.NullIE_Vex_FirstSite) site.GetComponent<TimeoutComp>().StartTimeout(GenDate.TicksPerDay * 12);
        Find.LetterStack.ReceiveLetter(part.LabelCap, part.description, LetterDefOf.NeutralEvent, site);
        return true;
    }

    internal static void Guards(Map map, IntVec3 root, PawnKindDef kind, int count)
    {
        var group = new List<Pawn>();
        for (int i = 0; i < count; i++)
        {
            if (!CellFinder.TryFindRandomCellNear(root, map, 5, c => c.Standable(map) && c.GetFirstPawn(map) == null &&
                map.reachability.CanReach(root, c, PathEndMode.OnCell, TraverseMode.PassDoors), out var cell)) break;
            var pawn = PawnGenerator.GeneratePawn(kind, Faction.OfInsects);
            GenSpawn.Spawn(pawn, cell, map);
            group.Add(pawn);
        }
        if (group.Count > 0) LordMaker.MakeNewLord(Faction.OfInsects, new LordJob_DefendPoint(root), map, group);
    }

    internal static bool Drop(Map map, IntVec3 pos, ThingDef def, int count) => PlaceBatch(map, pos, (def, count));
    internal static int Stacks(int count, int limit) => 1 + (count - 1) / Math.Max(1, limit);
    internal static bool PlaceBatch(Map map, IntVec3 pos, params (ThingDef def, int count)[] products)
    {
        // Reserve distinct empty cells for the entire payout before spawning even the first item.
        int needed = products.Sum(p => Stacks(p.count, p.def.stackLimit));
        var cells = GenRadial.RadialCellsAround(pos, 8, false).Where(c => c.InBounds(map) && c.Standable(map)
            && c.GetFirstItem(map) == null && GenSight.LineOfSight(pos, c, map)).Take(needed).ToList();
        if (cells.Count != needed) return false;
        int i = 0;
        foreach (var product in products)
        {
            int left = product.count;
            while (left > 0)
            {
                var item = ThingMaker.MakeThing(product.def);
                item.stackCount = Math.Min(left, Math.Max(1, product.def.stackLimit));
                left -= item.stackCount;
                GenSpawn.Spawn(item, cells[i++], map);
            }
        }
        return true;
    }
}

public sealed class VexFactoryLocator : CompUseEffect
{
    public override AcceptanceReport CanBeUsedBy(Pawn p)
    {
        if (Faction.OfInsects == null) return "此世界未启用虫族派系。";
        if (!VexFactoryDefs.NullIE_Vex_AdvancedSymbiosis.IsFinished) return "需要完成高级共生学。";
        if (VexFactoryHistory.History.firstDefeated) return "原初机巢已被摧毁。";
        if (VexSites.Exists(VexFactoryDefs.NullIE_Vex_FirstSite)) return "世界地图上已有原初机巢坐标。";
        return base.CanBeUsedBy(p);
    }

    public override void DoEffect(Pawn p)
    {
        if (!CanBeUsedBy(p).Accepted) return;
        if (VexSites.Open(p.Map, VexFactoryDefs.NullIE_Vex_FirstSite)) parent.SplitOff(1).Destroy();
        else Messages.Message("未找到合适地点，坐标译码器已保留。", parent, MessageTypeDefOf.RejectInput, false);
    }
}

public sealed class VexFactorySiteEvent : IncidentWorker
{
    private SitePartDef Part => def.GetModExtension<VexSiteEventData>().part;
    protected override bool CanFireNowSub(IncidentParms parms) => base.CanFireNowSub(parms) && parms.target is Map { IsPlayerHome: true } &&
        ColonySettings.Active.factoryEvents && Faction.OfInsects != null && VexFactoryDefs.NullIE_Vex_AdvancedSymbiosis.IsFinished && !VexSites.Exists(Part);
    protected override bool TryExecuteWorker(IncidentParms parms) => CanFireNowSub(parms) && VexSites.Open((Map)parms.target, Part);
}

public sealed class VexSiteEventData : DefModExtension { public SitePartDef part; public List<ThingDef> eligibleMechs; }

public sealed class VexFactoryLayout : GenStep
{
    internal static int GraveTier(int elapsedTicks) => Math.Clamp(elapsedTicks / (GenDate.TicksPerDay * 2), 0, 3);
    internal static bool WallAt(int x, int z)
    {
        bool edge = Math.Abs(x) == 13 || Math.Abs(z) == 8;
        return (edge && !(z == -8 && Math.Abs(x) <= 1)) || (!edge && Math.Abs(x) == 5 && z % 5 != 0);
    }

    public override int SeedPart => 197834119;
    public override void Generate(Map map, GenStepParams parms)
    {
        var part = parms.sitePart;
        if (map.Parent is not Site site || part == null || part.site != site) return;
        var kind = part.def;
        bool grave = kind == VexFactoryDefs.NullIE_Vex_GraveSite, first = kind == VexFactoryDefs.NullIE_Vex_FirstSite;
        if (!grave && !first && kind != VexFactoryDefs.NullIE_Vex_FactorySite) return;
        var center = map.Center;
        IntVec3 At(int x, int z) => center + new IntVec3(x, 0, z);
        void Prepare(IntVec3 c, TerrainDef ground)
        {
            foreach (var t in c.GetThingList(map).ToList())
                if (t is Building || t is Plant) t.Destroy(DestroyMode.Vanish);
            map.roofGrid.SetRoof(c, null);
            map.terrainGrid.SetTerrain(c, ground);
        }
        // 只整理本地点内的厂房和南侧通路。入口延伸到可步行的地图边，不依赖地形随机连通。
        for (int z = -center.z; z < -8; z++)
            for (int x = -1; x <= 1; x++) Prepare(At(x, z), TerrainDefOf.Concrete);
        foreach (var c in CellRect.CenteredOn(center, 27, 17)) Prepare(c, grave ? TerrainDefOf.Gravel : TerrainDefOf.Concrete);
        if (grave)
        {
            int tiers = GraveTier(Find.TickManager.TicksGame - site.creationGameTicks);
            if (part.parms.randomValue == 0)
            {
                part.parms.randomValue = 1;
                for (int i = 0; i < 4 - tiers; i++) VexSites.Drop(map, At(-7 + i * 4, 1), ThingDefOf.ChunkSlagSteel, 1);
                VexSites.Drop(map, At(4, -2), ThingDefOf.Steel, 55 - 12 * tiers);
                VexSites.Drop(map, At(5, -2), VexFactoryDefs.NullIE_Vex_Biomass, 20 - 4 * tiers);
                VexSites.Guards(map, center, VexFactoryDefs.NullIE_Vex_Scrapper, 2);
                VexSites.Guards(map, At(7, 1), VexFactoryDefs.NullIE_Vex_Ironclad, tiers);
            }
            return;
        }
        void Wall(int x, int z) => GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Steel), At(x, z), map);
        for (int z = -8; z <= 8; z++) for (int x = -13; x <= 13; x++)
        {
            if (WallAt(x, z)) Wall(x, z);
            map.roofGrid.SetRoof(At(x, z), RoofDefOf.RoofConstructed);
        }
        if (part.parms.randomValue != 0 || (first && VexFactoryHistory.History.firstDefeated)) return;
        if (!first)
        {
            GenSpawn.Spawn(VexFactoryDefs.NullIE_Vex_Line, center, map);
            VexSites.Guards(map, At(0, -4), VexFactoryDefs.NullIE_Vex_Ripsaw, 2);
            return;
        }
        var body = (VexFactoryMachine)GenSpawn.Spawn(VexFactoryDefs.NullIE_Vex_FirstBody, center, map);
        body.power = GenSpawn.Spawn(VexFactoryDefs.NullIE_Vex_Generator, At(-9, 3), map);
        body.link = GenSpawn.Spawn(VexFactoryDefs.NullIE_Vex_Link, At(9, 3), map);
        VexSites.Guards(map, At(0, -4), VexFactoryDefs.NullIE_Vex_Ripsaw, 3);
        VexSites.Guards(map, At(7, 0), VexFactoryDefs.NullIE_Vex_Ironclad, 2);
    }
}

public sealed class VexFactoryMachine : Building
{
    internal Thing power, link;
    private int waves, pulses, nextWave, nextRepair;
    private bool restarted, resolved;
    private bool Body => def == VexFactoryDefs.NullIE_Vex_FirstBody;
    private Site Factory => Map?.Parent as Site;
    private bool Live => Factory?.MainSitePartDef == (Body ? VexFactoryDefs.NullIE_Vex_FirstSite : VexFactoryDefs.NullIE_Vex_FactorySite);
    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref power, "vexFactoryPower"); Scribe_References.Look(ref link, "vexFactoryLink");
        Scribe_Values.Look(ref waves, "vexFactoryWaves"); Scribe_Values.Look(ref pulses, "vexFactoryPulses");
        Scribe_Values.Look(ref nextWave, "vexFactoryNextWave"); Scribe_Values.Look(ref nextRepair, "vexFactoryNextRepair");
        Scribe_Values.Look(ref restarted, "vexFactoryrestarted"); Scribe_Values.Look(ref resolved, "vexFactoryResolved");
    }
    public override void SpawnSetup(Map map, bool respawningAfterLoad)
    {
        base.SpawnSetup(map, respawningAfterLoad);
        if (!respawningAfterLoad) { nextWave = Find.TickManager.TicksGame + GenDate.TicksPerHour; nextRepair = Find.TickManager.TicksGame + 500; }
    }
    private bool Powered => power is { Spawned: true } && power.Map == Map;
    private bool Linked => link is { Spawned: true } && link.Map == Map;
    public override void PreApplyDamage(ref DamageInfo dinfo, out bool absorbed)
    {
        base.PreApplyDamage(ref dinfo, out absorbed);
        if (Body && Live && (Powered || Linked)) absorbed = true;
    }
    public override string GetInspectString()
    {
        var s = base.GetInspectString();
        if (!Live) return s;
        return (s + "\n" + (Body ? $"供能器官：{(Powered ? "在线" : "离线")}；神经节点：{(Linked ? "在线" : "离线")}。剩余增援批次：{3 - waves}。"
            : restarted ? $"生产线重启中，剩余批次：{3 - pulses}。" : "清场后派殖民者操作生产线。")).Trim();
    }
    public override void TickRare()
    {
        base.TickRare();
        if (!Live || resolved) return;
        int now = Find.TickManager.TicksGame;
        if (Body)
        {
            if (Powered && waves < 3 && now >= nextWave) { waves++; nextWave = now + GenDate.TicksPerHour; VexSites.Guards(Map, power.Position + IntVec3.West * 2, VexFactoryDefs.NullIE_Vex_Ripsaw, 2); }
            if (Linked && Powered && now >= nextRepair)
            { nextRepair = now + 500; power.HitPoints = Math.Min(power.MaxHitPoints, power.HitPoints + 15); }
        }
        else if (restarted && now >= nextWave)
        { if (!VexSites.Drop(Map, Position, VexFactoryDefs.NullIE_Vex_Biomass, 12)) { nextWave = now + 500; return; } pulses++; nextWave = now + GenDate.TicksPerHour; if (pulses >= 3) Destroy(); }
    }
    internal static bool CanAward(bool liveBody, DestroyMode mode, bool powered, bool linked, bool defeated) =>
        liveBody && mode == DestroyMode.KillFinalize && !powered && !linked && !defeated;
    public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
    {
        var map = Map; var pos = Position; var site = Factory;
        bool win = CanAward(Body && Live, mode, Powered, Linked, VexFactoryHistory.History.firstDefeated);
        if (Live && (mode == DestroyMode.KillFinalize || (!Body && (restarted || resolved)))) site.parts[0].parms.randomValue = 1;
        base.Destroy(mode);
        if (win)
        {
            VexFactoryHistory.History.firstDefeated = true; GenSpawn.Spawn(VexFactoryDefs.NullIE_Vex_FirstCore, pos, map);
            Find.LetterStack.ReceiveLetter("原初机巢沉寂", "输送带停了下来。队伍在废墟中找到唯一的原初共生核心，可带回分析。", LetterDefOf.PositiveEvent, new TargetInfo(pos, map));
        }
    }
    internal bool Available => Live && !Body && !resolved && !restarted;
    internal bool CanResolve(Pawn p) => Available && p is { Spawned: true, Downed: false } &&
        p.Faction == Faction.OfPlayer && p.Map == Map && p.Position.AdjacentTo8WayOrInside(this) && !GenHostility.AnyHostileActiveThreatToPlayer(Map, false, true);
    internal void SelectOutcome(Pawn p)
    {
        var list = new List<FloatMenuOption>();
        string[] labels = { "拆解：回收 60 钢", "解析：提取 4 个工业零部件和 12 生质", "重启：每小时生产 12 生质，共三批", "摧毁：永久关闭，不回收" };
        for (int i = 0; i < labels.Length; i++)
        {
            int choice = i;
            list.Add(new FloatMenuOption(labels[i], () =>
            {
                if (!CanResolve(p)) return;
                if (choice == 0 && !VexSites.Drop(Map, Position, ThingDefOf.Steel, 60) ||
                    choice == 1 && !VexSites.PlaceBatch(Map, Position, (ThingDefOf.ComponentIndustrial, 4), (VexFactoryDefs.NullIE_Vex_Biomass, 12)))
                { Works.Warn("生产线附近没有足够的地方堆放回收物。请在八格内腾出空地后再试。"); return; }
                Factory.parts[0].parms.randomValue = 1;
                if (choice == 2) { restarted = true; nextWave = Find.TickManager.TicksGame + GenDate.TicksPerHour; return; }
                resolved = true;
                Destroy();
            }));
        }
        Find.WindowStack.Add(new FloatMenu(list));
    }
}

public sealed class VexOperateFactory : CompUseEffect
{
    public override AcceptanceReport CanBeUsedBy(Pawn p)
    {
        if (!((VexFactoryMachine)parent).Available) return "生产线已关闭或正在运行。";
        if (GenHostility.AnyHostileActiveThreatToPlayer(parent.Map, false, true)) return "先清除厂区守卫。";
        return base.CanBeUsedBy(p);
    }
    public override void DoEffect(Pawn p) { var line = (VexFactoryMachine)parent; if (line.CanResolve(p)) line.SelectOutcome(p); }
}

public sealed class VexScavengers : IncidentWorker
{
    internal static bool Eligible(Corpse c, Map map, List<ThingDef> kinds) =>
        c is { Spawned: true } && c.Map == map && c.Age <= (GenDate.TicksPerDay * 2) && c.questTags?.Count is not > 0 &&
        c.GetSlotGroup() == null && !map.areaManager.Home[c.Position] && c.InnerPawn is { Dead: true } p &&
        p.Faction != null && p.Faction == Faction.OfMechanoids && p.Faction.HostileTo(Faction.OfPlayer) && p.HostFaction == null && kinds.Contains(p.def) &&
        p.questTags?.Count is not > 0 && !p.IsQuestLodger() && !p.IsQuestHelper() && !Find.QuestManager.IsReservedByAnyQuest(p) &&
        p.inventory?.innerContainer.Count is not > 0 && p.apparel?.WornApparel.Count is not > 0 && p.equipment?.AllEquipmentListForReading.Count is not > 0 &&
        p.health.hediffSet.hediffs.All(h => h is Hediff_Injury || h is Hediff_MissingPart) &&
        !map.reservationManager.IsReserved(c) && !map.physicalInteractionReservationManager.IsReserved(c) &&
        !p.HasDeathRefusalOrResurrecting && !VexGuard.Blocked(c);

    private Corpse Pick(Map map) => map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse).OfType<Corpse>()
        .FirstOrDefault(c => Eligible(c, map, def.GetModExtension<VexSiteEventData>().eligibleMechs));
    protected override bool CanFireNowSub(IncidentParms parms) => base.CanFireNowSub(parms) && parms.target is Map { IsPlayerHome: true } m &&
        ColonySettings.Active.factoryEvents && Faction.OfInsects != null && VexFactoryDefs.NullIE_Vex_AdvancedSymbiosis.IsFinished && m.storyState.LastThreatBigTick > 0 &&
        Find.TickManager.TicksGame - m.storyState.LastThreatBigTick <= (GenDate.TicksPerDay * 2) && !GenHostility.AnyHostileActiveThreatToPlayer(m) &&
        !Find.LetterStack.LettersListForReading.OfType<VexScavengerLetter>().Any(l => l.origin == m) && Pick(m) != null;
    protected override bool TryExecuteWorker(IncidentParms parms)
    {
        if (!CanFireNowSub(parms)) return false;
        var map = (Map)parms.target; var corpse = Pick(map);
        var letter = (VexScavengerLetter)LetterMaker.MakeLetter("战场清道夫", $"几只拾械工虫正从战场边缘靠近{corpse.LabelCap}。它们试探着夹住甲板，似乎在等同伴一起把它拖走。\n\n放行或成功跟踪都会永久失去这具遗骸。跟踪可找到一座组装工厂；选择保卫则会与两只拾械工虫交战。若一天内不作回应，虫群会放弃这具遗骸。", VexFactoryDefs.NullIE_Vex_SalvageOffer, corpse);
        letter.origin = map; letter.prey = corpse; letter.source = def;
        letter.StartTimeout(GenDate.TicksPerDay);
        Find.LetterStack.ReceiveLetter(letter); return true;
    }
}

public sealed class VexScavengerLetter : ChoiceLetter
{
    internal Map origin;
    internal Corpse prey;
    internal IncidentDef source;
    private bool spent;
    public override void ExposeData()
    {
        base.ExposeData(); Scribe_References.Look(ref origin, "vexScavMap"); Scribe_References.Look(ref prey, "vexScavPrey");
        Scribe_Defs.Look(ref source, "vexScavEvent"); Scribe_Values.Look(ref spent, "vexScavSpent");
    }
    private bool Valid => !spent && !ArchivedOnly && origin != null && prey != null && VexScavengers.Eligible(prey, origin, source.GetModExtension<VexSiteEventData>().eligibleMechs);
    public override IEnumerable<DiaOption> Choices
    {
        get
        {
            if (!Valid) { yield return Option_Close; yield break; }
            yield return MakeOption("放行，让工虫搬走这具遗骸", 0);
            yield return MakeOption("保卫遗骸，拦截拾械队", 1);
            yield return MakeOption("跟踪归巢，放弃遗骸并定位组装工厂", 2);
            yield return Option_Reject; yield return Option_Postpone;
        }
    }
    private DiaOption MakeOption(string label, int choice)
    {
        var opt = new DiaOption(label)
        {
            resolveTree = true,
            action = () =>
            {
                if (!Valid) return;
                if (choice == 2 && !VexSites.Open(origin, VexFactoryDefs.NullIE_Vex_FactorySite))
                { Messages.Message("未发现新的工厂坐标，遗骸保留。", prey, MessageTypeDefOf.RejectInput, false); return; }
                spent = true;
                if (choice == 1) VexSites.Guards(origin, prey.Position, VexFactoryDefs.NullIE_Vex_Scrapper, 2);
                else prey.Destroy(DestroyMode.Vanish);
                Find.LetterStack.RemoveLetter(this);
            }
        };
        if (choice == 2 && VexSites.Exists(VexFactoryDefs.NullIE_Vex_FactorySite)) opt.Disable("已有组装工厂坐标。");
        return opt;
    }
}
