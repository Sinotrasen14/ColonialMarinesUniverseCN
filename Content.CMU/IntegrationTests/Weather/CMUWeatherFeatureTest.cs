#pragma warning disable RA0002 // Phases are checked through restricted fields.

using System.IO;
using System.Linq;
using System.Text;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Atmos.Components;
using Content.Shared.CMU14.Weather;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Inventory;
using Content.Shared.Interaction;
using Content.Shared.Roles;
using Content.Shared.Weather;
using Content.Shared._RMC14.Repairable;
using Content.Shared._RMC14.UniformAccessories;
using Content.Shared._RMC14.Vendors;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.ContentPack;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.CMU14.Weather;

/// <summary>
///     Storm phases, map cycles, vendor ponchos and wrecked sirens.
/// </summary>
[TestFixture]
public sealed class CMUWeatherFeatureTest : CMUWeatherTestBase
{
    private const string Rain = "CMUWeatherStrataStorm";
    private const string LightRain = "CMUWeatherStrataStormVeryLight";

    [Test]
    public async Task StormBuildsUpAndFades()
    {
        await Server.WaitAssertion(() =>
        {
            var weather = Server.System<SharedWeatherSystem>();
            var cycle = Start(new CMUWeatherEvent
            {
                WeatherType = Rain,
                Duration = TimeSpan.FromSeconds(100),
                BuildUpWeather = LightRain,
                BuildUpTime = TimeSpan.FromSeconds(20),
            });

            var phases = new List<CMUWeatherPhase>();
            for (var i = 0; i < 99; i++)
            {
                Tick();
                if (phases.Count == 0 || phases[^1] != cycle.Phase)
                    phases.Add(cycle.Phase);

                if (cycle.Phase is CMUWeatherPhase.BuildUp or CMUWeatherPhase.Fade)
                    Assert.That(weather.HasWeather(_map.MapId, LightRain), Is.True, $"{cycle.Phase} at {i}s");
                else if (cycle.Phase == CMUWeatherPhase.Full)
                    Assert.That(weather.HasWeather(_map.MapId, Rain), Is.True, $"{cycle.Phase} at {i}s");
            }

            Assert.That(phases, Is.EqualTo(new[]
            {
                CMUWeatherPhase.BuildUp, CMUWeatherPhase.Full, CMUWeatherPhase.Fade,
            }));

            Tick(2);
            Assert.That(cycle.State, Is.Not.EqualTo(CMUWeatherCycleState.Running));
        });
    }

    /// <summary>
    ///     Reads only the weather cycle out of each map, because loading every planet takes minutes.
    /// </summary>
    [Test]
    public async Task EveryMapCycleIsValid()
    {
        await Server.WaitAssertion(() =>
        {
            var resources = Server.ResolveDependency<IResourceManager>();
            var serialization = Server.ResolveDependency<ISerializationManager>();
            var localization = Server.ResolveDependency<ILocalizationManager>();
            var weather = Server.System<CMUWeatherSystem>();
            var checkedMaps = 0;
            Assert.Multiple(() =>
            {
                foreach (var path in resources.ContentFindFiles("/Maps/").Where(path => path.Extension == "yml"))
                {
                    if (ReadCycle(resources, path) is not { } node)
                        continue;

                    checkedMaps++;
                    var errors = serialization.ValidateNode<CMUWeatherCycleComponent>(node).GetErrors().Select(e => e.ErrorReason);
                    Assert.That(errors, Is.Empty, path.ToString());
                    var cycle = serialization.Read<CMUWeatherCycleComponent>(node, notNullableOverride: true);
                    Assert.That(cycle.WeatherEvents, Is.Not.Empty, path.ToString());
                    foreach (var ev in cycle.WeatherEvents)
                    {
                        Assert.That(weather.IsWeather(ev.WeatherType), Is.True, $"{path}: {ev.WeatherType}");
                        Assert.That(ev.BuildUpWeather is not { } light || weather.IsWeather(light), Is.True, $"{path}: {ev.BuildUpWeather}");
                        Assert.That(ev.Duration, Is.GreaterThan(ev.BuildUpTime * 2), $"{path}: {ev.Name} never reaches full strength.");
                        Assert.That(ev.DisplayName == null || localization.HasString(ev.DisplayName), Is.True, $"{path}: {ev.DisplayName}");
                    }
                }
            });
            Assert.That(checkedMaps, Is.GreaterThan(30));
        });
    }

    private static MappingDataNode ReadCycle(IResourceManager resources, ResPath path)
    {
        const string start = "- type: CMUWeatherCycle";
        using var reader = resources.ContentFileReadText(path);
        while (reader.ReadLine() is { } line)
        {
            if (line.TrimStart() != start)
                continue;

            var indent = line.Length - start.Length;
            var block = new StringBuilder();
            while (reader.ReadLine() is { } next && next.Length > indent && next[indent] == ' ')
                block.AppendLine(next);

            return (MappingDataNode) DataNodeParser.ParseYamlStream(new StringReader(block.ToString())).Single().Root;
        }

        return null;
    }

    /// <summary>
    ///     Every vendor that stocks the poncho must also hand out something it clips onto.
    /// </summary>
    [Test]
    public async Task VendorPonchosFitSomethingInTheirVendor()
    {
        await Server.WaitAssertion(() =>
        {
            var factory = SEntMan.ComponentFactory;
            var stocked = 0;
            Assert.Multiple(() =>
            {
                foreach (var proto in SProtoMan.EnumeratePrototypes<EntityPrototype>())
                {
                    if (proto.Abstract || !proto.TryComp<CMAutomatedVendorComponent>(out var vendor, factory))
                        continue;

                    var items = vendor.Sections.SelectMany(section => section.Entries).Select(entry => entry.Id).ToList();
                    if (!items.Contains("AU14CamoArmorGarbPoncho"))
                        continue;

                    stocked++;
                    Assert.That(items.Any(id => SProtoMan.TryIndex(id, out var item) &&
                                                item.TryComp<UniformAccessoryHolderComponent>(out var holder, factory) &&
                                                holder.AllowedCategories.Contains("Poncho")),
                        Is.True, proto.ID);
                }
            });
            Assert.That(stocked, Is.GreaterThanOrEqualTo(11));
        });
    }

    [Test]
    public async Task WreckedSirensStaySilentUntilRepairedAndCanBeDestroyed()
    {
        EntityUid siren = default;
        CMUWeatherCycleComponent cycle = default!;
        await Server.WaitAssertion(() =>
        {
            cycle = AddCycle(new CMUWeatherEvent { WeatherType = Rain });
            siren = SEntMan.SpawnEntity("CMUMachineryWeatherSiren", _map.GridCoords);
            Assert.That(Sounded(), Is.EqualTo(1));

            Hurt(249);
            Assert.That(Sounded(), Is.Zero, "Wrecked.");

            // One repair is enough, however bad the wreck.
            Hurt(-SEntMan.GetComponent<RMCRepairableComponent>(siren).Heal.Int());
            Assert.That(Sounded(), Is.EqualTo(1));

            Hurt(250);
        });
        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(siren), Is.False);
            Assert.That(Sounded(), Is.Zero);
        });

        int Sounded() => Server.System<CMUWeatherSystem>().TestSirens((_map.MapUid, cycle));
        void Hurt(int amount) => Server.System<DamageableSystem>()
            .TryChangeDamage(siren, new DamageSpecifier { DamageDict = { ["Blunt"] = amount } }, true);
    }

    [Test]
    public async Task SirensInsideWallsCanBeReached()
    {
        await Server.WaitAssertion(() =>
        {
            var coords = AddTile(1);
            SEntMan.SpawnEntity("CMUWallCharonsCrucible", coords);
            var siren = SEntMan.SpawnEntity("CMUMachineryWeatherSiren", coords);
            var user = SEntMan.SpawnEntity("CMMobHuman", AddTile(0));
            Assert.That(Server.System<SharedInteractionSystem>().InRangeUnobstructed(user, siren), Is.True);
        });
    }
}

#pragma warning restore RA0002
