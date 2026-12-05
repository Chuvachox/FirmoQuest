using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace BusinessSim;

// Prezinta ferma si compania IT inainte de pornirea unei partide.
public partial class ScenarioScreen : Control
{
    private readonly Content _content;
    private readonly string _difficultyId;
    private readonly Action<ScenarioDef, bool> _onPick;
    private readonly Action _onBack;
    private readonly Action<bool> _onCompetitorsChanged;
    private bool _competitors;

    public ScenarioScreen(Content content, string difficultyId,
        Action<ScenarioDef, bool> onPick, Action onBack,
        bool competitors = false, Action<bool> onCompetitorsChanged = null)
    {
        _content = content;
        _difficultyId = difficultyId;
        _onPick = onPick;
        _onBack = onBack;
        _competitors = competitors;
        _onCompetitorsChanged = onCompetitorsChanged;
    }

    private static string CompetitorsToggleText(bool on) =>
        Locale.T(on ? "Concurenți offline: activ" : "Concurenți offline: oprit");

    public override void _Ready()
    {
        Ui.Fill(this);
        var page = Ui.ScreenPage(this, 30);

        var col = Ui.Column(14);
        page.AddChild(col);

        col.AddChild(Ui.Title("Alege scenariul", 30));
        var diff = _content.Config.FindDifficulty(_difficultyId);
        if (diff != null)
            col.AddChild(Ui.Caption(Locale.F("Dificultate selectată: {0} - {1}", Locale.T(diff.Label), Locale.T(diff.Description)), 14));

        var toggle = Ui.Button("Concurenți offline: oprit", () => { }, _competitors ? ButtonKind.Primary : ButtonKind.Normal, 15);
        toggle.Name = "offline-competitors-toggle";
        toggle.Text = CompetitorsToggleText(_competitors);
        toggle.CustomMinimumSize = new Vector2(0, 44);
        toggle.Pressed += () =>
        {
            _competitors = !_competitors;
            toggle.Text = CompetitorsToggleText(_competitors);
            Ui.ApplyButtonStyle(toggle, _competitors ? ButtonKind.Primary : ButtonKind.Normal);
            _onCompetitorsChanged?.Invoke(_competitors);
        };
        col.AddChild(toggle);
        col.AddChild(Ui.Caption(Locale.T("Trei concurenți fixi apasă pe rând prețul unui singur segment pe zi. Fără rețea și fără costuri noi."), 14));

        var row = Ui.Row(16);
        row.SizeFlagsVertical = SizeFlags.ExpandFill;
        col.AddChild(row);

        foreach (var sc in _content.Scenarios.Values)
            row.AddChild(BuildCard(sc));

        col.AddChild(Ui.VerticalSpacer(4));
        var back = Ui.Button("← Înapoi", _onBack, ButtonKind.Ghost, 15);
        back.CustomMinimumSize = new Vector2(200, 44);
        col.AddChild(back);
    }

    private Control BuildCard(ScenarioDef sc)
    {
        var accent = sc.AccentColor;
        var (panel, body) = Ui.Card(sc.Name, accent, 18);
        panel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        panel.SizeFlagsVertical = SizeFlags.ExpandFill;

        var preview = new BusinessWorld(Session.NewGame(_content, sc.Id, _difficultyId));
        preview.CustomMinimumSize = new Vector2(0, OS.HasFeature("android") ? 160 : 200);
        preview.SizeFlagsVertical = SizeFlags.ExpandFill;
        body.AddChild(preview);
        body.AddChild(Ui.Paragraph(sc.Description, 19, ThemeColors.TextDim));
        body.AddChild(Ui.VerticalSpacer(4));
        body.AddChild(Ui.Stat("Costuri fixe pe zi", Ui.Money((int)sc.DailyUpkeep, _content.Config.Currency), ThemeColors.Red));
        body.AddChild(Ui.Stat(sc.SlotsLabel, sc.Slots.ToString(), ThemeColors.Accent));

        body.AddChild(Ui.VerticalSpacer(6));
        var chips = Ui.Row(6);
        foreach (var p in sc.Products)
        {
            var chip = Ui.Label(p.Name, 12, ThemeColors.TextDim);
            chips.AddChild(chip);
        }
        body.AddChild(chips);

        body.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill });
        var btn = Ui.Button(Locale.F("Joacă: {0}", Locale.T(sc.Short)), () => _onPick(sc, _competitors), ButtonKind.Primary, 16);
        btn.CustomMinimumSize = new Vector2(0, 48);
        btn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        body.AddChild(btn);

        return panel;
    }
}
