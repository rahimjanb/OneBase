using OneBase.Application.Hr;
using OneBase.Domain.Hr;
using OneBase.Domain.Sales;

namespace OneBase.AI.Tests;

/// <summary>
/// «Штат и норматив» без базы: какие вакантные ставки снимаются по нормативу, коды новых ставок, вид агента Linko (ТП / СВР / не считается),
/// имя агента без кода и сопоставление филиалов Linko с участками (по названию, по дилеру, по слову в дилере).
/// </summary>
public class HrStaffingRulesTests
{
    private static readonly HrOrgNode Region = new() { Kind = HrOrgKinds.Region, Title = "Ташкент город", TpNorm = 2, SvrPlan = 1 };

    private static HrOrgSlot Slot(string code, string role, string status, bool isNew = false) =>
        new() { RegionId = Region.Id, Code = code, Role = role, Status = status, IsNew = isNew };

    [Fact]
    public void Extra_vacancies_are_cut_new_ones_first_then_from_the_end_and_busy_slots_never()
    {
        var slots = new[]
        {
            Slot("U01-K01", HrSlotRoles.TpCandy, HrSlotStatuses.Active),
            Slot("U01-K02", HrSlotRoles.TpCandy, HrSlotStatuses.VacancyReplace),
            Slot("U01-K03", HrSlotRoles.TpCandy, HrSlotStatuses.VacancyNew),
            Slot("NEW-A", HrSlotRoles.TpCandy, HrSlotStatuses.VacancyNew, isNew: true),
            Slot("U01-K04", HrSlotRoles.TpCandy, HrSlotStatuses.Frozen),
            Slot("U01-SV1", HrSlotRoles.Svr, HrSlotStatuses.Active),
            Slot("U01-SV2", HrSlotRoles.Svr, HrSlotStatuses.Replacing),
            Slot("U01-T01", HrSlotRoles.TpTwizos, HrSlotStatuses.VacancyNew),
        };
        var regions = new Dictionary<Guid, HrOrgNode> { [Region.Id] = Region };

        // ТП: живых 4 (замороженная не в счёт) при нормативе 2 → снимаются «новая» NEW-A и последняя по коду U01-K03.
        // СВР: 2 занятые при нормативе 1 — не снимаются (сверх норматива). Twizos: норматив 0 → вакансия снята.
        var cut = HrStaffingService.CutSlots(slots, regions);
        Assert.Equal(["NEW-A", "U01-K03", "U01-T01"], slots.Where(s => cut.Contains(s.Id)).Select(s => s.Code).Order(StringComparer.Ordinal));

        Assert.Equal(new HrStaffingRoleStat(2, 2, 1, 1, 0, 0, 2, 0), HrStaffingService.Stat(slots, HrSlotRoles.TpCandy, 2, cut));
        Assert.Equal(new HrStaffingRoleStat(1, 2, 2, 0, 1, 0, 0, 1), HrStaffingService.Stat(slots, HrSlotRoles.Svr, 1, cut));
        Assert.Equal(new HrStaffingRoleStat(0, 0, 0, 0, 0, 0, 1, 0), HrStaffingService.Stat(slots, HrSlotRoles.TpTwizos, 0, cut));
        Assert.Equal(HrSlotStatuses.Frozen, HrStaffingService.EffectiveStatus(slots[3], cut));
        Assert.Equal(HrSlotStatuses.VacancyReplace, HrStaffingService.EffectiveStatus(slots[1], cut));

        // Норматив выше ставок — ничего не снимается, «нет ставки» = норматив − ставок.
        Assert.Empty(HrStaffingService.CutSlots(slots.Take(3), new Dictionary<Guid, HrOrgNode> { [Region.Id] = new() { Id = Region.Id, Kind = HrOrgKinds.Region, Title = "x", TpNorm = 5 } }));
        Assert.Equal(new HrStaffingRoleStat(5, 3, 1, 2, 0, 2, 0, 0), HrStaffingService.Stat(slots.Take(3), HrSlotRoles.TpCandy, 5, new HashSet<Guid>()));
    }

    [Fact]
    public void Slot_codes_take_the_region_prefix_or_the_next_free_one()
    {
        string[] all = ["U01-K01", "U01-SV1", "NEW-ABC", "U22-K07", "U07-K01"];
        Assert.Equal("U01", HrStaffingService.PrefixOf(["U01-K01", "U01-SV1", "NEW-ABC"], all));
        Assert.Equal("U07", HrStaffingService.PrefixOf(["NEW-X1", "NEW-X2", "U07-K01"], all));
        Assert.Equal("U23", HrStaffingService.PrefixOf(["NEW-X1"], all));
        Assert.Equal("U23", HrStaffingService.PrefixOf([], all));
        Assert.Equal("U01", HrStaffingService.PrefixOf([], []));
    }

    [Fact]
    public void Linko_agent_kind_and_name()
    {
        Assert.Equal(HrStaffingService.AgentSvr, HrStaffingService.AgentType(new LinkoUser { FirstName = "Аброр", PositionName = "Супервайзер" }));
        Assert.Equal(HrStaffingService.AgentSvr, HrStaffingService.AgentType(new LinkoUser { FirstName = "12 Nodir", JobName = "Supervayzer" }));
        Assert.Equal(HrStaffingService.AgentTp, HrStaffingService.AgentType(new LinkoUser { FirstName = "Севара", PositionName = "Торговый агент" }));
        Assert.Equal(HrStaffingService.AgentTp, HrStaffingService.AgentType(new LinkoUser { FirstName = "233 Fatxullo" }));
        Assert.Equal(HrStaffingService.AgentTp, HrStaffingService.AgentType(new LinkoUser { FirstName = "Ali", JobName = "Agent" }));
        Assert.Null(HrStaffingService.AgentType(new LinkoUser { FirstName = "Оператор склада", PositionName = "Оператор" }));
        Assert.Null(HrStaffingService.AgentType(null));

        Assert.Equal("Fatxullo Abduqayumov", HrStaffingService.AgentName(new LinkoUser { FirstName = "233 Fatxullo", SecondName = " Abduqayumov ," }, 233));
        Assert.Equal("Аг Севара Юлдашева", HrStaffingService.AgentName(new LinkoUser { FirstName = "7. Аг Севара", SecondName = "Юлдашева." }, 338));
        Assert.Equal("Агент 5", HrStaffingService.AgentName(new LinkoUser { FirstName = "5" }, 5));
        Assert.Equal("Агент 6", HrStaffingService.AgentName(null, 6));
    }

    [Fact]
    public void Linko_branch_maps_to_region_by_title_then_by_dealer()
    {
        HrOrgNode R(string title, string? dealer) => new() { Kind = HrOrgKinds.Region, Title = title, Dealer = dealer };
        var regions = new List<HrOrgNode>
        {
            R("Ташкент город", "Александр Шахар"),
            R("Алмалык · Ахангаран · Ангрен", "Алламберди ААА (новый дилер)"),
            R("Пискент · Бука · Нурафшон", "Мухайё Пискент"),
            R("Бекабад · Зафар · Ширин", "Афзал Бекобод"),
            R("Денау", "Хабиб Денов"),
            R("Джизак", "Жахонгир Жиззах"),
            R("Хорезм", "Азизбек Хоразм"),
            R("Бухара", "Мехриддин Бухоро"),
        };
        Guid? Id(string title) => regions.Single(r => r.Title == title).Id;

        Assert.Equal(Id("Хорезм"), HrStaffingService.MatchBranch("Хоразм", [], regions));
        Assert.Equal(Id("Бухара"), HrStaffingService.MatchBranch("Бухоро", [], regions));
        Assert.Equal(Id("Джизак"), HrStaffingService.MatchBranch("Жиззах", [], regions));
        Assert.Equal(Id("Пискент · Бука · Нурафшон"), HrStaffingService.MatchBranch("Пскент", [], regions));
        Assert.Equal(Id("Бекабад · Зафар · Ширин"), HrStaffingService.MatchBranch("Бекобод", [], regions));
        Assert.Equal(Id("Денау"), HrStaffingService.MatchBranch("Денов", [], regions));
        // Филиал «AAA» по названию не найти — по дилеру из «Настроек продаж».
        Assert.Equal(Id("Алмалык · Ахангаран · Ангрен"), HrStaffingService.MatchBranch("AAA", ["Алламберди ААА"], regions));
        Assert.Null(HrStaffingService.MatchBranch("AAA", [null, " "], regions));
        Assert.Null(HrStaffingService.MatchBranch("Завод", [], regions));
    }
}
