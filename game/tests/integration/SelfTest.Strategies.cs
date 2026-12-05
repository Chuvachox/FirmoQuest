using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;

namespace BusinessSim;

// Verifica regulile de cumparare, formulele economice si compatibilitatea salvarilor.

public static partial class StrategiesTest
{
    public static void Run(Content c, Action<bool, string> check)
    {
        foreach (var scenarioId in new[] { "agro", "it" })
        {
            int expectedPrice = scenarioId == "agro" ? 120 : 260;
            var baseline = Session.NewGame(c, scenarioId, "medium", 42);
            check(baseline.StrategyPrice() == expectedPrice, $"{scenarioId}: pret fix al specializarii");
            CheckRejection(baseline, "unknown", "strategie necunoscuta", check);
            baseline.State.Balance = expectedPrice - 1;
            CheckRejection(baseline, "wholesale", "fonduri insuficiente", check);
            baseline.State.Balance = expectedPrice;
            baseline.State.PendingEventId = c.Events.Find(e => e.HasChoices &&
                (e.Scenario == "any" || e.Scenario == scenarioId)).Id;
            CheckRejection(baseline, "wholesale", "eveniment in asteptare", check);
            baseline.State.PendingEventId = "";
            baseline.State.Finished = true;
            CheckRejection(baseline, "wholesale", "partida terminata", check);
            baseline.State.Finished = false;

            string dir = Path.Combine(Path.GetTempPath(), "businesssim-strategies-" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(dir, "campaign.json");
            try
            {
                foreach (var (id, cost, price, upkeep) in new[]
                {
                    ("wholesale", 0.85, 1.00, 1.05),
                    ("premium", 1.15, 1.10, 1.00),
                    ("lean", 1.00, 0.95, 0.80),
                })
                {
                    var session = Session.NewGame(c, scenarioId, "medium", 42);
                    session.State.Balance = expectedPrice;
                    int expenses = session.State.TotalExpenses;
                    check(session.ChooseStrategy(id) && session.ActiveStrategyId == id &&
                        session.State.Balance == 0 && session.State.TotalExpenses == expenses + expectedPrice,
                        $"{scenarioId}/{id}: cumparare unica la soldul exact");
                    CheckEconomy(session, baseline, id, cost, price, upkeep, check);

                    session.State.Balance = expectedPrice;
                    CheckRejection(session, id, "cumparare repetata", check);
                    string alternative = id == "wholesale" ? "premium" : "wholesale";
                    CheckRejection(session, alternative, "schimbare", check);

                    bool saved = SaveGame.Write(session, out _, path);
                    check(saved, $"{scenarioId}/{id}: scrierea salvarii");
                    if (!saved)
                        continue;
                    var loaded = SaveGame.Read(c, out var error, path);
                    check(loaded != null && error == "" && loaded.ActiveStrategyId == id &&
                        loaded.State.Balance == session.State.Balance &&
                        loaded.State.TotalExpenses == session.State.TotalExpenses &&
                        loaded.State.Log.SequenceEqual(session.State.Log),
                        $"{scenarioId}/{id}: salvarea pastreaza strategia si tranzactia");
                    if (loaded == null)
                        continue;
                    CheckEconomy(loaded, baseline, id + " reincarcat", cost, price, upkeep, check);
                    CheckRejection(loaded, id, "cumparare dupa reincarcare", check);
                    CheckRejection(loaded, alternative, "schimbare dupa reincarcare", check);
                }

                CheckLegacySaves(c, baseline, path, check);
            }
            finally
            {
                if (Directory.Exists(dir))
                    Directory.Delete(dir, true);
            }
        }
    }

    private static void CheckRejection(Session session, string id, string label, Action<bool, string> check)
    {
        int balance = session.State.Balance;
        int expenses = session.State.TotalExpenses;
        string strategy = session.State.StrategyId;
        var log = session.State.Log.ToArray();
        check(!session.ChooseStrategy(id) && session.State.Balance == balance &&
            session.State.TotalExpenses == expenses && session.State.StrategyId == strategy &&
            session.State.Log.SequenceEqual(log), $"{session.Scenario.Id}: refuz fara mutatii ({label})");
    }

    private static void CheckEconomy(Session session, Session baseline, string label,
        double cost, double price, double upkeep, Action<bool, string> check)
    {
        var scenario = session.Scenario;
        var resource = scenario.Resources.OrderByDescending(r => r.Price).First();
        var product = scenario.Products.OrderByDescending(p => p.BasePrice).First();
        double phase = product.Id.Sum(c => (int)c);
        double fluctuation = 1 + 0.12 * Math.Sin(session.State.Day * 0.9 + phase * 0.7);
        int resourceCost = Math.Max(1, (int)Math.Round(resource.Price * cost));
        int salePrice = Math.Max(1, (int)Math.Round(product.BasePrice * (fluctuation * price)));
        int dailyUpkeep = (int)Math.Round(scenario.DailyUpkeep * upkeep);

        check(session.ResourceCost(resource.Id) == resourceCost &&
            Math.Sign(resourceCost - baseline.ResourceCost(resource.Id)) == Math.Sign(cost - 1),
            $"{scenario.Id}/{label}: pretul resurselor");
        check(session.SellPrice(product.Id) == salePrice &&
            Math.Sign(salePrice - baseline.SellPrice(product.Id)) == Math.Sign(price - 1),
            $"{scenario.Id}/{label}: pretul vanzarii");
        check(session.DailyUpkeep() == dailyUpkeep &&
            Math.Sign(dailyUpkeep - baseline.DailyUpkeep()) == Math.Sign(upkeep - 1),
            $"{scenario.Id}/{label}: costul fix zilnic");
    }

    private static void CheckLegacySaves(Content c, Session baseline, string path, Action<bool, string> check)
    {
        string scenarioId = baseline.Scenario.Id;
        bool saved = SaveGame.Write(baseline, out _, path);
        check(saved, $"{scenarioId}: scrierea salvarii fara strategie");
        if (!saved)
            return;

        var json = JsonNode.Parse(File.ReadAllText(path)).AsObject();
        var state = json["State"].AsObject();
        state.Remove("StrategyId");
        File.WriteAllText(path, json.ToJsonString());
        CheckNeutralSave(c, baseline, path, "fara camp", check);

        state["StrategyId"] = null;
        File.WriteAllText(path, json.ToJsonString());
        CheckNeutralSave(c, baseline, path, "camp null", check);

        state["StrategyId"] = "unknown";
        string invalid = json.ToJsonString();
        File.WriteAllText(path, invalid);
        check(SaveGame.Read(c, out var error, path) == null && error != "" && File.ReadAllText(path) == invalid,
            $"{scenarioId}: salvarea cu strategie necunoscuta este refuzata si pastrata");
    }

    private static void CheckNeutralSave(Content c, Session baseline, string path, string label, Action<bool, string> check)
    {
        var loaded = SaveGame.Read(c, out var error, path);
        check(loaded != null && error == "" && loaded.State.StrategyId == "" && !loaded.HasStrategy,
            $"{baseline.Scenario.Id}/{label}: salvare fara strategie");
        if (loaded != null)
            CheckEconomy(loaded, baseline, label, 1, 1, 1, check);
    }
}
