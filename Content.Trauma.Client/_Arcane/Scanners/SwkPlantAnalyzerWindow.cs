using System.Linq;
using Content.Arcane.Shared.Botany;
using Content.Client._Arcane.SwkWebUI;
using Content.Shared.Atmos;
using Content.Shared.Atmos.EntitySystems;
using Content.Shared.Botany.Components;
using Content.Shared.Botany.Items.Components;
using Content.Shared.Botany.Systems;
using Content.Trauma.Shared.Botany.PlantAnalyzer;
using Robust.Shared.Timing;

namespace Content.Trauma.Client._Arcane.Scanners;

public sealed class SwkPlantAnalyzerWindow : SwkWindow
{
    private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();
    private readonly IPrototypeManager _prototypes = IoCManager.Resolve<IPrototypeManager>();
    private EntityUid _owner;
    private PlantAnalyzerReportState? _report;
    private readonly record struct Snapshot(GameTick Tick, PlantAnalyzerModes Mode, bool Busy, EntityUid? Plant,
        EntProtoId? Seed, EntityUid? Scanned, bool Exists, int Gene, int Entry, int Count);
    private Snapshot? _last;

    public event Action<PlantAnalyzerModes>? SetMode;
    public event Action<int, bool>? SelectGene;
    public event Action? Delete;

    public SwkPlantAnalyzerWindow() : base("plant_analyzer", new Vector2(620, 560), new Vector2(410, 280))
    {
        Title = Loc.GetString("plant-analyzer-interface-title");
    }

    public void Refresh(EntityUid owner, PlantAnalyzerReportState? report)
    {
        _owner = owner;
        _report = report;
        _last = null;
        UpdateData();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        UpdateData();
    }

    private Snapshot Read(PlantAnalyzerComponent scanner) =>
        new(scanner.LastModifiedTick, scanner.Mode, scanner.Busy, scanner.Plant, scanner.Seed, scanner.Scanned,
            scanner.Plant is { } uid && _entities.EntityExists(uid), scanner.GeneIndex, scanner.DatabankIndex,
            scanner.GeneBank.Count + scanner.ConsumeGasesBank.Count + scanner.ExudeGasesBank.Count + scanner.ChemicalBank.Count);

    private void UpdateData()
    {
        if (!_entities.TryGetComponent<PlantAnalyzerComponent>(_owner, out var scanner))
            return;

        var current = Read(scanner);
        if (_last == current)
            return;
        _last = current;
        var writer = new SwkJsonWriter().StartObject()
            .Prop("type", "state").Prop("view", "plant_analyzer").Property("data").StartObject()
            .Prop("mode", (int) current.Mode).Prop("busy", current.Busy)
            .Prop("entry", current.Entry).Prop("gene", current.Gene)
            .Prop("empty", Loc.GetString("plant-analyzer-window-no-seed-information-text"))
            .Property("tabs").StartArray()
            .String(Loc.GetString("plant-analyzer-window-tab-scan"))
            .String(Loc.GetString("plant-analyzer-window-tab-mutations"))
            .String(Loc.GetString("plant-analyzer-window-tab-extractor"))
            .String(Loc.GetString("plant-analyzer-window-tab-databank"))
            .EndArray();

        switch (current.Mode)
        {
            case PlantAnalyzerModes.Scan:
                WriteReport(writer);
                WritePlant(writer, scanner);
                break;
            case PlantAnalyzerModes.DeleteMutations:
                WritePlant(writer, scanner);
                break;
            case PlantAnalyzerModes.Extract:
                writer.Property("genes").StartArray();
                foreach (var gene in SeedData.AllGenes)
                    writer.String(gene.Name);
                writer.EndArray();
                break;
            case PlantAnalyzerModes.Implant:
                WriteBank(writer, scanner);
                break;
        }

        PushStateJson(writer.EndObject().EndObject().ToString());
    }

    private string GasName(Gas gas) => Loc.GetString(_entities.System<SharedAtmosphereSystem>().GetGas(gas).Name);

    private void WriteBank(SwkJsonWriter writer, PlantAnalyzerComponent scanner)
    {
        writer.Property("bank").StartArray();
        foreach (var gene in scanner.GeneBank)
        {
            var entry = SeedData.AllGenes[gene.GeneID];
            var value = entry.Type switch
            {
                SeedDataType.Float => gene.GeneValue.ToString("F2"),
                SeedDataType.Int => ((int) gene.GeneValue).ToString(),
                SeedDataType.HarvestType => Loc.GetString($"plant-analyzer-harvest-{(HarvestType) gene.GeneValue}"),
                SeedDataType.Bool => (gene.GeneValue != 0f).ToString(),
                _ => "-",
            };
            writer.StartObject().Prop("kind", "genes").Prop("name", entry.Name).Prop("value", value).EndObject();
        }
        foreach (var entry in scanner.ConsumeGasesBank)
            writer.StartObject().Prop("kind", "consume").Prop("name", GasName(entry.GasID))
                .Prop("value", entry.GasValue.ToString()).EndObject();
        foreach (var entry in scanner.ExudeGasesBank)
            writer.StartObject().Prop("kind", "exude").Prop("name", GasName(entry.GasID))
                .Prop("value", entry.GasValue.ToString()).EndObject();
        foreach (var entry in scanner.ChemicalBank)
        {
            var chem = entry.ChemValue;
            writer.StartObject().Prop("kind", "chemicals").Prop("name", entry.ChemID)
                .Prop("foreign", !chem.Inherent).Prop("value", $"{chem.Min} - {chem.Max}")
                .Prop("divisor", chem.PotencyDivisor.ToString()).EndObject();
        }
        writer.EndArray();
    }

    private void WritePlant(SwkJsonWriter writer, PlantAnalyzerComponent scanner)
    {
        var botany = _entities.System<BotanySystem>();
        var uid = scanner.Plant;
        var seed = scanner.Seed;
        if (uid == null && seed == null ||
            !botany.TryGetPlantComponent<PlantComponent>(uid, seed, out var plant) ||
            !botany.TryGetPlantComponent<PlantDataComponent>(uid, seed, out var data))
            return;

        var name = seed is { } id ? _prototypes.Index(id).Name
            : _entities.GetComponentOrNull<MetaDataComponent>(uid)?.EntityName;
        writer.Prop("plant", name);
        if (scanner.Mode == PlantAnalyzerModes.DeleteMutations)
        {
            writer.Property("mutations").StartArray();
            foreach (var mutation in scanner.ScannedMutations)
                writer.String(mutation);
            writer.EndArray().Property("subtypes").StartArray();
            foreach (var subtype in data.MutationPrototypes)
                writer.String(_prototypes.Index(subtype).Name);
            writer.EndArray();
            return;
        }

        botany.TryGetPlantComponent<PlantAtmosphericComponent>(uid, seed, out var atmos);
        botany.TryGetPlantComponent<PlantGrowthComponent>(uid, seed, out var growth);
        botany.TryGetPlantComponent<PlantHarvestComponent>(uid, seed, out var harvest);
        botany.TryGetPlantComponent<PlantToxinsComponent>(uid, seed, out var toxins);
        botany.TryGetPlantComponent<PlantWeedPestComponent>(uid, seed, out var weeds);
        writer.Prop("genetics", Loc.GetString("arcane-plant-analyzer-genetics"))
            .Property("traits").StartObject()
            .Prop("yield", plant.Yield.ToString()).Prop("potency", $"{plant.Potency:F0}%")
            .Prop("harvest", harvest == null ? null : Loc.GetString($"plant-analyzer-harvest-{harvest.HarvestRepeat}"))
            .Prop("endurance", $"{plant.Endurance:F0}").Prop("lifespan", $"{plant.Lifespan:F1}")
            .Prop("maturation", $"{plant.Maturation:F1}").Prop("production", $"{plant.Production:F1}")
            .Prop("stages", plant.GrowthStages.ToString())
            .Prop("nutrients", $"{growth?.NutrientConsumption ?? 0f:F2}")
            .Prop("water", $"{growth?.WaterConsumption ?? 0f:F2}")
            .Prop("toxins", toxins?.ToxinsTolerance.ToString("F1"))
            .Prop("resistance", toxins?.ToxinUptakeDivisor.ToString("F1"))
            .Prop("cold", atmos == null ? null : $"{atmos.LowHeatTolerance:F1} K")
            .Prop("heat", atmos == null ? null : $"{atmos.HighHeatTolerance:F1} K")
            .Prop("lowPressure", atmos == null ? null : $"{atmos.LowPressureTolerance} kPa")
            .Prop("highPressure", atmos == null ? null : $"{atmos.HighPressureTolerance} kPa")
            .Prop("pests", weeds?.PestTolerance.ToString("F1")).Prop("weeds", weeds?.WeedTolerance.ToString("F1"));
        if (botany.TryGetPlantComponent<PlantChemicalsComponent>(uid, seed, out var chems))
            writer.Prop("chemicals", string.Join(", ", chems.Chemicals.Keys.Select(key => _prototypes.Index(key).LocalizedName)));
        if (botany.TryGetPlantComponent<PlantConsumeExudeGasComponent>(uid, seed, out var gases))
        {
            writer.Prop("exude", string.Join(", ", gases.ExudeGasses.Keys.Select(GasName)));
            writer.Prop("consume", string.Join(", ", gases.ConsumeGasses.Keys.Select(GasName)));
        }
        writer.EndObject();
    }

    private void WriteReport(SwkJsonWriter writer)
    {
        if (_report == null)
            return;

        writer.Prop("target", _report.TargetName ?? Loc.GetString("arcane-plant-analyzer-report"))
            .Property("report").StartArray();

        void Text(string text, string? tone = null) =>
            writer.StartObject().Prop("text", text).Prop("tone", tone).EndObject();

        void Meter(string key, float value, float max, bool threat = false)
        {
            var amount = Loc.GetString(threat ? "arcane-plant-analyzer-level" : key, ("current", value), ("max", max));
            writer.StartObject().Prop("text", threat ? $"{Loc.GetString(key)} {amount}" : amount)
                .Prop("value", value).Prop("max", max).Prop("danger", threat && value > 0).EndObject();
        }

        void Reagents(List<PlantAnalyzerSoilReagent> reagents, string empty)
        {
            if (reagents.Count == 0)
                Text(Loc.GetString(empty));
            foreach (var reagent in reagents)
            {
                var quantity = Loc.GetString("arcane-plant-analyzer-quantity", ("quantity", reagent.Quantity.Float()));
                Text($"{_prototypes.Index(reagent.Reagent).LocalizedName} · {quantity}");
            }
        }

        if (_report.TargetName == null || _report.Plant == null && _report.Produce == null)
            Text(Loc.GetString(_report.TargetName == null
                ? "arcane-plant-analyzer-unavailable" : "arcane-plant-analyzer-no-growing-plant"));
        if (_report.Plant is { } plant)
        {
            Text(plant.Name, "heading");
            Text(Loc.GetString(plant.Dead ? "arcane-plant-analyzer-dead" : plant.Harvestable
                ? "arcane-plant-analyzer-harvestable" : "arcane-plant-analyzer-growing", ("age", plant.Age)),
                plant.Dead ? "danger" : plant.Harvestable ? "success" : null);
            Meter("arcane-plant-analyzer-health", plant.Health, plant.MaxHealth);
            Meter("arcane-plant-analyzer-mutation", plant.MutationLevel, plant.MaxMutationLevel);
        }
        if (_report.Produce is { } produce)
        {
            Text(Loc.GetString(produce.Harvested ? "arcane-plant-analyzer-produce" : "arcane-plant-analyzer-expected-produce"), "heading");
            Reagents(produce.Reagents, produce.Harvested ? "arcane-plant-analyzer-produce-empty"
                : produce.PreservesInitialMixture ? "arcane-plant-analyzer-preserved-produce" : "arcane-plant-analyzer-expected-produce-empty");
        }
        if (_report.Tray is { } tray)
        {
            Text(Loc.GetString("arcane-plant-analyzer-tray"), "heading");
            Meter("arcane-plant-analyzer-water", tray.Water, tray.MaxWater);
            Meter("arcane-plant-analyzer-nutrition", tray.Nutrition, tray.MaxNutrition);
            Meter("arcane-plant-analyzer-weeds", tray.Weeds, tray.MaxWeeds, true);
            Meter("arcane-plant-analyzer-pests", tray.Pests, tray.MaxPests, true);
            Meter("arcane-plant-analyzer-toxins", tray.Toxins, tray.MaxToxins, true);
            Text(Loc.GetString("arcane-plant-analyzer-soil"), "heading");
            Reagents(tray.Reagents, "arcane-plant-analyzer-soil-empty");
        }
        writer.EndArray();
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen || !_entities.TryGetComponent<PlantAnalyzerComponent>(_owner, out var scanner) || scanner.Busy)
            return;
        var index = payload.GetInt("index", -1);
        var current = Read(scanner);
        switch (action)
        {
            case "mode" when index is >= 0 and <= 3:
                SetMode?.Invoke((PlantAnalyzerModes) index);
                break;
            case "gene" when current.Mode == PlantAnalyzerModes.Extract && index >= 0 && index < SeedData.AllGenes.Length:
                SelectGene?.Invoke(index, false);
                break;
            case "entry" when current.Mode == PlantAnalyzerModes.Implant && index >= 0 && index < current.Count:
                SelectGene?.Invoke(index, true);
                break;
            case "delete" when current.Mode == PlantAnalyzerModes.Implant && index == current.Entry &&
                               current == _last && index >= 0 && index < current.Count:
                Delete?.Invoke();
                break;
        }
    }
}
