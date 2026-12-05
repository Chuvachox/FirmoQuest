using System;
using System.Collections.Generic;

namespace BusinessSim;

// Profilurile si regulile deterministe pentru concurentii offline.

public sealed class CompetitorProfile
{
    public string Id { get; init; } = "";
    public string StrategyType { get; init; } = "";
    public int LeagueTier { get; init; } = 1;
    public string RoleLabel { get; init; } = "";
    public string TradeoffLabel { get; init; } = "";
    public string ActionLabel { get; init; } = "";
    public string IdleActionLabel { get; init; } = "";
    public string AgroName { get; init; } = "";
    public string ItName { get; init; } = "";
    public string AgroSegment { get; init; } = "";
    public string ItSegment { get; init; } = "";
    public int EasyPct { get; init; }
    public int MediumPct { get; init; }
    public int HardPct { get; init; }
    public int AgroActiveGain { get; init; }
    public int AgroIdleGain { get; init; }
    public int ItActiveGain { get; init; }
    public int ItIdleGain { get; init; }

    public string NameFor(string scenarioId) => scenarioId == "it" ? ItName : AgroName;
    public string SegmentFor(string scenarioId) => scenarioId == "it" ? ItSegment : AgroSegment;
    public int DailyGainFor(string scenarioId, bool active) =>
        scenarioId == "it"
            ? (active ? ItActiveGain : ItIdleGain)
            : (active ? AgroActiveGain : AgroIdleGain);
}

public partial class Session
{
    public static readonly IReadOnlyList<CompetitorProfile> CompetitorProfiles = new[]
    {
        new CompetitorProfile
        {
            Id = "discounter",
            StrategyType = "volume_discount",
            LeagueTier = 1,
            RoleLabel = "Preț mic și volum",
            TradeoffLabel = "Volum mare, marjă redusă",
            ActionLabel = "A redus prețul pentru volum",
            IdleActionLabel = "Menține volumul standard",
            AgroName = "AgroDiscount",
            ItName = "PixelDump",
            AgroSegment = "veg",
            ItSegment = "site",
            EasyPct = 2,
            MediumPct = 4,
            HardPct = 6,
            AgroActiveGain = 45,
            AgroIdleGain = 22,
            ItActiveGain = 160,
            ItIdleGain = 75,
        },
        new CompetitorProfile
        {
            Id = "premium",
            StrategyType = "premium_margin",
            LeagueTier = 1,
            RoleLabel = "Marjă premium",
            TradeoffLabel = "Marjă mare, rotație lentă",
            ActionLabel = "Campanie premium în segment",
            IdleActionLabel = "Selectează clienți cu marjă mare",
            AgroName = "EcoGold",
            ItName = "ApexLab",
            AgroSegment = "corn",
            ItSegment = "app",
            EasyPct = 1,
            MediumPct = 3,
            HardPct = 4,
            AgroActiveGain = 65,
            AgroIdleGain = 14,
            ItActiveGain = 230,
            ItIdleGain = 50,
        },
        new CompetitorProfile
        {
            Id = "lean",
            StrategyType = "lean_cost",
            LeagueTier = 1,
            RoleLabel = "Costuri controlate",
            TradeoffLabel = "Costuri mici, creștere moderată",
            ActionLabel = "A optimizat costurile și prețul",
            IdleActionLabel = "Controlează cheltuielile zilnice",
            AgroName = "FermOptima",
            ItName = "LeanCode",
            AgroSegment = "wheat",
            ItSegment = "maintenance",
            EasyPct = 1,
            MediumPct = 2,
            HardPct = 3,
            AgroActiveGain = 38,
            AgroIdleGain = 28,
            ItActiveGain = 135,
            ItIdleGain = 95,
        },
    };

    public static int CompetitorCapPct(string difficultyId) => difficultyId switch
    {
        "easy" => 2,
        "hard" => 6,
        _ => 4,
    };

    public static CompetitorProfile FindCompetitorProfile(string id)
    {
        foreach (var p in CompetitorProfiles)
            if (p.Id == id)
                return p;
        return null;
    }

    public static bool IsKnownCompetitor(string id) => FindCompetitorProfile(id) != null;

    public static int CompetitorPressureFor(CompetitorProfile profile, string difficultyId)
    {
        if (profile == null)
            return 0;
        int raw = difficultyId switch
        {
            "easy" => profile.EasyPct,
            "hard" => profile.HardPct,
            _ => profile.MediumPct,
        };
        return Math.Clamp(raw, 0, CompetitorCapPct(difficultyId));
    }

    public bool HasCompetitors => State.CompetitorsEnabled && State.Competitors.Count > 0;

    public CompetitorState ActiveCompetitor
    {
        get
        {
            if (!HasCompetitors)
                return null;
            foreach (var c in State.Competitors)
                if (c.Id == State.ActiveCompetitorId)
                    return c;
            return null;
        }
    }

    public int CompetitorPressurePct(string productId)
    {
        if (!State.CompetitorsEnabled || string.IsNullOrEmpty(productId))
            return 0;
        if (State.ActiveCompetitorSegmentId != productId)
            return 0;
        return Math.Clamp(State.ActiveCompetitorPressurePct, 0, CompetitorCapPct(State.DifficultyId));
    }

    public double CompetitorPriceMultiplier(string productId) =>
        1.0 - CompetitorPressurePct(productId) / 100.0;

    public List<(string Name, bool IsPlayer, int EstimatedProfit)> CompetitorStandings()
    {
        var list = new List<(string Name, bool IsPlayer, int EstimatedProfit)>
        {
            (Scenario.Name, true, State.Profit),
        };
        foreach (var c in State.Competitors)
            list.Add((c.Name, false, c.EstimatedProfit));
        list.Sort((a, b) =>
        {
            int cmp = b.EstimatedProfit.CompareTo(a.EstimatedProfit);
            if (cmp != 0)
                return cmp;
            if (a.IsPlayer != b.IsPlayer)
                return a.IsPlayer ? -1 : 1;
            return string.CompareOrdinal(a.Name, b.Name);
        });
        return list;
    }

    internal void InitCompetitors(bool enabled)
    {
        State.CompetitorsEnabled = enabled;
        State.Competitors.Clear();
        State.ActiveCompetitorId = "";
        State.ActiveCompetitorSegmentId = "";
        State.ActiveCompetitorPressurePct = 0;
        State.CompetitorTurnDay = 0;
        if (!enabled)
            return;

        foreach (var profile in CompetitorProfiles)
        {
            State.Competitors.Add(new CompetitorState
            {
                Id = profile.Id,
                Name = profile.NameFor(State.ScenarioId),
                StrategyType = profile.StrategyType,
                LeagueTier = profile.LeagueTier,
                SegmentId = profile.SegmentFor(State.ScenarioId),
                LastAction = profile.IdleActionLabel,
                PressurePct = 0,
                EstimatedProfit = 0,
                TurnsTaken = 0,
                LastTurnDay = 0,
            });
        }
        ActivateCompetitorForDay(State.Day);
    }

    internal void AdvanceCompetitorsAfterDay(int completedDay)
    {
        if (!State.CompetitorsEnabled || State.Competitors.Count == 0 || completedDay <= 0)
            return;
        if (State.CompetitorTurnDay >= completedDay)
            return;

        double diffFactor = State.DifficultyId switch
        {
            "easy" => 0.85,
            "hard" => 1.15,
            _ => 1.0,
        };

        string activeId = State.ActiveCompetitorId;
        foreach (var comp in State.Competitors)
        {
            var profile = FindCompetitorProfile(comp.Id);
            if (profile == null)
                continue;
            bool wasActive = comp.Id == activeId;
            int baseGain = profile.DailyGainFor(State.ScenarioId, wasActive);
            int gain = (int)Math.Round(baseGain * diffFactor);
            comp.EstimatedProfit += gain;
            comp.TurnsTaken++;
            comp.LastTurnDay = completedDay;
            comp.LastAction = wasActive ? profile.ActionLabel : profile.IdleActionLabel;
        }

        State.CompetitorTurnDay = completedDay;
        ActivateCompetitorForDay(State.Day);
    }

    private void ActivateCompetitorForDay(int day)
    {
        if (!State.CompetitorsEnabled || State.Competitors.Count == 0)
            return;
        int idx = Math.Max(0, day - 1) % CompetitorProfiles.Count;
        var profile = CompetitorProfiles[idx];
        int pct = CompetitorPressureFor(profile, State.DifficultyId);
        string seg = profile.SegmentFor(State.ScenarioId);

        State.ActiveCompetitorId = profile.Id;
        State.ActiveCompetitorSegmentId = seg;
        State.ActiveCompetitorPressurePct = pct;

        foreach (var comp in State.Competitors)
        {
            var p = FindCompetitorProfile(comp.Id);
            if (comp.Id == profile.Id)
            {
                comp.PressurePct = pct;
                comp.LastAction = profile.ActionLabel;
            }
            else
            {
                comp.PressurePct = 0;
                if (string.IsNullOrEmpty(comp.LastAction) && p != null)
                    comp.LastAction = p.IdleActionLabel;
            }
        }
    }

    internal static bool ValidateCompetitorState(Content content, GameState st)
    {
        st.Competitors ??= new List<CompetitorState>();
        st.ActiveCompetitorId ??= "";
        st.ActiveCompetitorSegmentId ??= "";
        if (!st.CompetitorsEnabled)
            return true;

        if (st.Competitors.Count != CompetitorProfiles.Count)
            return false;
        if (st.CompetitorTurnDay < 0)
            return false;

        var seen = new HashSet<string>();
        var scenario = content.GetScenario(st.ScenarioId);
        foreach (var c in st.Competitors)
        {
            if (c == null || !IsKnownCompetitor(c.Id) || !seen.Add(c.Id))
                return false;
            c.Name ??= "";
            c.StrategyType ??= "";
            c.SegmentId ??= "";
            c.LastAction ??= "";
            if (c.TurnsTaken < 0 || c.LastTurnDay < 0)
                return false;
            if (!HasScenarioProduct(scenario, c.SegmentId))
                return false;
        }

        if (!IsKnownCompetitor(st.ActiveCompetitorId))
            return false;
        if (!HasScenarioProduct(scenario, st.ActiveCompetitorSegmentId))
            return false;
        int cap = CompetitorCapPct(st.DifficultyId);
        if (st.ActiveCompetitorPressurePct < 0 || st.ActiveCompetitorPressurePct > cap)
            return false;
        return true;
    }

    private static bool HasScenarioProduct(ScenarioDef scenario, string productId)
    {
        if (scenario == null || string.IsNullOrEmpty(productId))
            return false;
        foreach (var p in scenario.Products)
            if (p.Id == productId)
                return true;
        return false;
    }
}
