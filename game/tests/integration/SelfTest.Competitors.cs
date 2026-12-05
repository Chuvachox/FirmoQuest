using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Godot;

namespace BusinessSim;

public static class CompetitorTestExtensions
{
    public static CompetitorState FindCompetitorState(this Session s, string id) =>
        s.State.Competitors.Find(x => x.Id == id);
}

// Teste dedicate pentru primul slice de adversari offline.
public static partial class SelfTest
{
    private static void TestCompetitors(Content c)
    {
        GD.Print("[Adversari offline]");

        // 1. Modul oprit pastreaza comportamentul si preturile identice.
        foreach (var scId in new[] { "agro", "it" })
        {
            var off = Session.NewGame(c, scId, "medium", 20261028, competitorsEnabled: false);
            var def = Session.NewGame(c, scId, "medium", 20261028);
            Check(!off.State.CompetitorsEnabled, $"{scId}: implicit adversarii sunt opriti");
            Check(off.State.Competitors.Count == 0, $"{scId}: lista adversari goala cand optiunea e oprita");
            foreach (var p in off.Scenario.Products)
            {
                Check(off.CompetitorPressurePct(p.Id) == 0, $"{scId}: penalizare 0 pentru {p.Id} cand e oprit");
                Check(off.SellPrice(p.Id) == def.SellPrice(p.Id), $"{scId}: pret neschimbat pentru {p.Id} cand e oprit");
            }
        }

        // 2. Trei profiluri distincte, rotatie pe 3 zile, un singur segment afectat, fara impact pe costuri/upkeep/sold.
        TestCompetitorsScenario(c, "agro", "medium", new[] { "veg", "corn", "wheat" }, new[] { 4, 3, 2 });
        TestCompetitorsScenario(c, "it", "medium", new[] { "site", "app", "maintenance" }, new[] { 4, 3, 2 });

        // 3. Limite pe dificultati: Easy <= 2%, Medium <= 4%, Hard <= 6%.
        TestDifficultyCaps(c, "easy", 2);
        TestDifficultyCaps(c, "medium", 4);
        TestDifficultyCaps(c, "hard", 6);

        // 4. Consistenta intre pretul afisat si vanzarea reala (agro manual sell + it autoSell).
        TestPriceConsistencyAgro(c);
        TestPriceConsistencyIt(c);

        // 5. O singura mutare pe zi incheiata cu succes (UI/eveniment blocat nu recalculeaza).
        TestSingleTurnGuard(c);

        // 6. Determinism la salvare/incarcare + compatibilitate salvari vechi + fara dublare cu strategii.
        TestCompetitorsPersistenceAndLegacy(c);
    }

    private static void TestCompetitorsScenario(Content c, string scId, string diffId, string[] expectedTargets, int[] expectedPenalties)
    {
        var off = Session.NewGame(c, scId, diffId, 7771, competitorsEnabled: false);
        var on = Session.NewGame(c, scId, diffId, 7771, competitorsEnabled: true);
        Check(on.State.CompetitorsEnabled, $"{scId}: adversari activati");
        Check(on.State.Competitors.Count == 3, $"{scId}: exact 3 adversari");

        string[] expectedIds = { "discounter", "premium", "lean" };
        for (int dayIdx = 0; dayIdx < 3; dayIdx++)
        {
            string expectedId = expectedIds[dayIdx];
            string expectedProd = expectedTargets[dayIdx];
            int expectedPct = expectedPenalties[dayIdx];

            Check(on.State.ActiveCompetitorId == expectedId,
                $"{scId} ziua {dayIdx + 1}: activ {expectedId} (am {on.State.ActiveCompetitorId})");
            Check(on.State.ActiveCompetitorSegmentId == expectedProd,
                $"{scId} ziua {dayIdx + 1}: segment {expectedProd} (am {on.State.ActiveCompetitorSegmentId})");
            Check(on.CompetitorPressurePct(expectedProd) == expectedPct,
                $"{scId} ziua {dayIdx + 1}: penalizare {expectedPct}% (am {on.CompetitorPressurePct(expectedProd)}%)");
            Check(on.DailyUpkeep() == off.DailyUpkeep(), $"{scId} ziua {dayIdx + 1}: upkeep neschimbat");
            foreach (var r in on.Scenario.Resources)
                Check(on.ResourceCost(r.Id) == off.ResourceCost(r.Id), $"{scId} ziua {dayIdx + 1}: cost resursa {r.Id} neschimbat");

            foreach (var p in on.Scenario.Products)
            {
                int pOff = off.SellPrice(p.Id);
                int pOn = on.SellPrice(p.Id);
                if (p.Id == expectedProd)
                {
                    Check(pOn < pOff, $"{scId} ziua {dayIdx + 1}: pret {p.Id} redus ({pOn} < {pOff})");
                }
                else
                {
                    Check(on.CompetitorPressurePct(p.Id) == 0, $"{scId} ziua {dayIdx + 1}: fara penalizare pe {p.Id}");
                    Check(pOn == pOff, $"{scId} ziua {dayIdx + 1}: pret {p.Id} neschimbat ({pOn} == {pOff})");
                }
            }

            // Incheiem ziua si rezolvam eventualul eveniment la fel in ambele sesiuni.
            var evOn = on.EndDay();
            if (evOn != null) on.ResolvePendingEvent(0);
            var evOff = off.EndDay();
            if (evOff != null) off.ResolvePendingEvent(0);
        }

        // Dupa 3 zile fiecare profil a acumulat profit distinct din deciziile proprii.
        var d = on.FindCompetitorState("discounter");
        var pr = on.FindCompetitorState("premium");
        var l = on.FindCompetitorState("lean");
        Check(d != null && pr != null && l != null, $"{scId}: stari prezente pentru toti 3");
        Check(d.TurnsTaken == 3 && pr.TurnsTaken == 3 && l.TurnsTaken == 3, $"{scId}: 3 mutari in 3 zile");
        Check(d.EstimatedProfit > 0 && pr.EstimatedProfit > 0 && l.EstimatedProfit > 0, $"{scId}: profit pozitiv acumulat");
        Check(d.EstimatedProfit != pr.EstimatedProfit || pr.EstimatedProfit != l.EstimatedProfit, $"{scId}: evolutii diferite intre profiluri");
    }

    private static void TestDifficultyCaps(Content c, string diffId, int capPct)
    {
        var s = Session.NewGame(c, "agro", diffId, 9001, competitorsEnabled: true);
        for (int day = 1; day <= 3; day++)
        {
            int pct = s.CompetitorPressurePct(s.State.ActiveCompetitorSegmentId);
            Check(pct > 0 && pct <= capPct, $"{diffId} ziua {day}: penalizare {pct}% in limitele 1..{capPct}%");
            var ev = s.EndDay();
            if (ev != null) s.ResolvePendingEvent(0);
        }
    }

    private static void TestPriceConsistencyAgro(Content c)
    {
        var s = Session.NewGame(c, "agro", "hard", 4201, competitorsEnabled: true);
        string target = s.State.ActiveCompetitorSegmentId; // veg in ziua 1
        s.State.Goods[target] = 10;
        int previewPrice = s.SellPrice(target);
        int balBefore = s.State.Balance;
        bool sold = s.Sell(target, 10);
        Check(sold, "agro: vanzare manuala reusita");
        Check(s.State.Balance - balBefore == previewPrice * 10,
            $"agro: incasare exacta {s.State.Balance - balBefore} == {previewPrice * 10}");
    }

    private static void TestPriceConsistencyIt(Content c)
    {
        var s = Session.NewGame(c, "it", "hard", 4202, competitorsEnabled: true);
        string target = s.State.ActiveCompetitorSegmentId; // site in ziua 1
        s.State.Jobs.Add(new Job { ProductId = target, Qty = 1, DaysLeft = 1, TotalDays = 1 });
        int previewPrice = s.SellPrice(target);
        int upkeep = s.DailyUpkeep();
        int loan = Math.Min(s.State.LoanLeft, s.State.LoanInstallment);
        int balBefore = s.State.Balance;
        var ev = s.EndDay();
        if (ev != null) s.ResolvePendingEvent(0);
        int expectedDelta = previewPrice - upkeep - loan;
        Check(s.State.Balance - balBefore == expectedDelta,
            $"it: autoSell foloseste pretul zilei incheiate (delta {s.State.Balance - balBefore}, asteptat {expectedDelta})");
    }

    private static void TestSingleTurnGuard(Content c)
    {
        var s = Session.NewGame(c, "agro", "medium", 5101, competitorsEnabled: true);
        int p1 = s.SellPrice("veg");
        var standings1 = s.CompetitorStandings();
        int p2 = s.SellPrice("veg");
        var standings2 = s.CompetitorStandings();
        Check(p1 == p2 && standings1.Count == 4 && standings2.Count == 4, "citirea UI nu schimba starea adversarilor");
        Check(s.State.CompetitorTurnDay == 0 && s.FindCompetitorState("discounter").TurnsTaken == 0, "ziua 1 inca nu a produs nicio mutare");

        // Blocam cu un eveniment in asteptare si incercam EndDay repetat.
        s.State.PendingEventId = c.Events.Find(e => e.Scenario == "any" || e.Scenario == "agro").Id;
        s.EndDay();
        s.EndDay();
        Check(s.State.Day == 1 && s.State.CompetitorTurnDay == 0, "EndDay blocat de eveniment nu avanseaza adversarii");
        Check(s.FindCompetitorState("discounter").TurnsTaken == 0, "0 mutari cat ziua nu s-a incheiat");
    }

    private static void TestCompetitorsPersistenceAndLegacy(Content c)
    {
        string path = ProjectSettings.GlobalizePath("user://selftest_competitors.json");
        string legacyPath = ProjectSettings.GlobalizePath("user://selftest_competitors_legacy.json");
        try
        {
            var s = Session.NewGame(c, "agro", "hard", 6101, competitorsEnabled: true);
            var ev = s.EndDay();
            if (ev != null) s.ResolvePendingEvent(0);
            // Cumparam si o strategie pentru a verifica absenta dublarii.
            s.State.Balance += 5000;
            Check(s.ChooseStrategy("premium"), "strategie premium aleasa cu adversari activi");
            int priceBeforeSave = s.SellPrice(s.State.ActiveCompetitorSegmentId);
            int turnsBefore = s.FindCompetitorState("discounter").TurnsTaken;
            int profitBefore = s.FindCompetitorState("discounter").EstimatedProfit;

            Check(SaveGame.Write(s, out var writeErr, path), $"salvare adversari reusita ({writeErr})");
            var loaded = SaveGame.Read(c, out var readErr, path);
            Check(loaded != null, $"incarcare adversari reusita ({readErr})");
            Check(loaded.State.CompetitorsEnabled, "incarcare pastreaza optiunea activa");
            Check(loaded.State.ActiveCompetitorId == s.State.ActiveCompetitorId, "acelasi adversar activ dupa load");
            Check(loaded.State.ActiveCompetitorSegmentId == s.State.ActiveCompetitorSegmentId, "acelasi segment dupa load");
            Check(loaded.State.ActiveCompetitorPressurePct == s.State.ActiveCompetitorPressurePct, "aceeasi penalizare dupa load");
            Check(loaded.FindCompetitorState("discounter").TurnsTaken == turnsBefore, "acelasi numar de mutari dupa load");
            Check(loaded.FindCompetitorState("discounter").EstimatedProfit == profitBefore, "acelasi profit adversar dupa load");
            Check(loaded.SellPrice(loaded.State.ActiveCompetitorSegmentId) == priceBeforeSave, "pret identic dupa load");

            // Verificam absenta dublarii multiplicatorului de strategie.
            var noComp = Session.NewGame(c, "agro", "hard", 6101, competitorsEnabled: false);
            var ev2 = noComp.EndDay();
            if (ev2 != null) noComp.ResolvePendingEvent(0);
            noComp.State.Balance += 5000;
            noComp.ChooseStrategy("premium");
            string untouched = loaded.State.ActiveCompetitorSegmentId == "wheat" ? "veg" : "wheat";
            Check(loaded.SellPrice(untouched) == noComp.SellPrice(untouched),
                "strategie + adversari: segmentul neatins are exact acelasi pret ca fara adversari");

            // Simulam o salvare veche fara campuri de adversari.
            var raw = File.ReadAllText(path);
            var node = JsonNode.Parse(raw);
            StripCompetitorFields(node);
            File.WriteAllText(legacyPath, node.ToJsonString());
            var legacy = SaveGame.Read(c, out var legErr, legacyPath);
            Check(legacy != null, $"incarcare salvare veche reusita ({legErr})");
            Check(!legacy.State.CompetitorsEnabled, "salvare veche are adversarii opriti");
            Check(legacy.State.Competitors.Count == 0, "salvare veche nu injecteaza adversari");
            Check(legacy.State.StrategyId == "premium", "salvare veche pastreaza strategia");
            Check(legacy.SellPrice(untouched) == noComp.SellPrice(untouched), "salvare veche pastreaza preturile");
        }
        finally
        {
            string p1 = path;
            string p2 = legacyPath;
            if (File.Exists(p1)) File.Delete(p1);
            if (File.Exists(p2)) File.Delete(p2);
        }
    }

    private static void StripCompetitorFields(JsonNode node)
    {
        if (node is JsonObject obj)
        {
            var keys = new System.Collections.Generic.List<string>();
            foreach (var kv in obj)
            {
                if (kv.Key.IndexOf("competitor", StringComparison.OrdinalIgnoreCase) >= 0)
                    keys.Add(kv.Key);
                else
                    StripCompetitorFields(kv.Value);
            }
            foreach (var k in keys)
                obj.Remove(k);
        }
        else if (node is JsonArray arr)
        {
            foreach (var item in arr)
                StripCompetitorFields(item);
        }
    }
}
