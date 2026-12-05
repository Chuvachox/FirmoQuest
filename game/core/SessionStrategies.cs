using System;
using System.Collections.Generic;

namespace BusinessSim;

// Definitiile strategiilor de companie: o singura specializare pe partida, cu avantaj si compromis reale.

public partial class Session
{
    public readonly record struct StrategyDef(
        string Id, string Name, string Benefit, string Tradeoff,
        double CostMul, double PriceMul, double UpkeepMul);

    // Pret unic pentru toate variantele: doua cheltuieli fixe de baza ale scenariului.
    public int StrategyPrice() => Math.Max(0, (int)Math.Round(2 * Scenario.DailyUpkeep));

    private static readonly StrategyDef Wholesale = new(
        "wholesale", "Strategie: Cumparaturi en-gros", "Pret resurse -15%", "Cost fix pe zi +5%",
        0.85, 1.0, 1.05);

    private static readonly StrategyDef Premium = new(
        "premium", "Strategie: Vanzari premium", "Pret vanzare +10%", "Pret resurse +15%",
        1.15, 1.10, 1.0);

    private static readonly StrategyDef Lean = new(
        "lean", "Strategie: Mod frugal", "Cost fix pe zi -20%", "Pret vanzare -5%",
        1.0, 0.95, 0.80);

    private static readonly IReadOnlyList<StrategyDef> StrategyDefinitions =
        Array.AsReadOnly(new[] { Wholesale, Premium, Lean });

    public StrategyDef StrategyWholesale => Wholesale;
    public StrategyDef StrategyPremium => Premium;
    public StrategyDef StrategyLean => Lean;
    public IReadOnlyList<StrategyDef> Strategies => StrategyDefinitions;

    public StrategyDef StrategyDefById(string id) => FindStrategy(id);

    private static StrategyDef FindStrategy(string id)
    {
        foreach (var strategy in StrategyDefinitions)
            if (strategy.Id == id)
                return strategy;
        return default;
    }

    public string ActiveStrategyId => State.StrategyId ?? "";

    public bool HasStrategy => !string.IsNullOrEmpty(ActiveStrategyId);

    private string _previewStrategyId;

    private string EffectiveStrategyId =>
        !string.IsNullOrEmpty(_previewStrategyId) ? _previewStrategyId : ActiveStrategyId;

    private StrategyDef? EffectiveStrategy =>
        string.IsNullOrEmpty(EffectiveStrategyId) ? (StrategyDef?)null : StrategyDefById(EffectiveStrategyId);

    private double StrategyCostMul => EffectiveStrategy?.CostMul ?? 1.0;
    private double StrategyPriceMul => EffectiveStrategy?.PriceMul ?? 1.0;
    private double StrategyUpkeepMul => EffectiveStrategy?.UpkeepMul ?? 1.0;

    // Previzualizeaza o strategie fara sa o cumpere si fara sa atinga banii sau starea.
    public IReadOnlyList<DevelopmentChange> PreviewStrategy(string id)
    {
        var def = StrategyDefById(id);
        if (def.Id == null)
            return Array.Empty<DevelopmentChange>();
        var before = DevelopmentValues();
        try
        {
            _previewStrategyId = id;
            var after = DevelopmentValues();
            var changes = new List<DevelopmentChange>();
            for (int i = 0; i < before.Count; i++)
                if (before[i].value != after[i].value)
                    changes.Add(new(before[i].label, before[i].value, after[i].value, after[i].unit));
            return changes;
        }
        finally { _previewStrategyId = null; }
    }

    // Cumpara o singura data strategia. Fara repetare, schimbare sau plata la eveniment/partida terminata.
    internal static bool IsKnownStrategy(string id) => FindStrategy(id).Id != null;

    public bool ChooseStrategy(string id)
    {
        if (State.Finished)
            return Fail("Jocul s-a încheiat.");
        if (State.PendingEventId != "")
            return Fail("Rezolvă mai întâi evenimentul.");
        if (HasStrategy)
            return Fail("Ai deja o strategie aleasa.");
        var def = StrategyDefById(id);
        if (def.Id == null)
            return Fail("Strategie necunoscuta.");
        int price = StrategyPrice();
        if (price > State.Balance)
            return Fail("Fonduri insuficiente.");
        State.StrategyId = id;
        Spend(price, $"Specializare: {def.Name}");
        Log($"Ai ales specializarea: {def.Name}.");
        Notice = "";
        Changed?.Invoke();
        return true;
    }
}
