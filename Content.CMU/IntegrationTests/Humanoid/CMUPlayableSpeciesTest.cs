using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Body;
using Content.Shared.CMU14.Medical.Anatomy.Bones;
using Content.Shared.CMU14.Medical.Anatomy.BodyParts;
using Content.Shared.CMU14.Medical.Anatomy.Organs;
using Content.Shared.CMU14.Medical.Core;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.CMU14.Humanoid;

[TestFixture]
public sealed class CMUPlayableSpeciesTest : GameTest
{
    [Test]
    public async Task EveryPlayableSpeciesIsAsFragileAsAHuman()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var species = Server.ResolveDependency<IPrototypeManager>()
                .EnumeratePrototypes<SpeciesPrototype>()
                .Where(prototype => prototype.RoundStart)
                .ToArray();
            Assert.That(species, Has.Length.GreaterThan(1));

            var human = Anatomy(SSpawnAtPosition("CMMobHuman", map.GridCoords));
            Assert.That(human, Is.Not.Empty);

            Assert.Multiple(() =>
            {
                foreach (var prototype in species)
                {
                    var mob = SSpawnAtPosition(prototype.Prototype, map.GridCoords);
                    Assert.That(Anatomy(mob), Is.EquivalentTo(human), prototype.ID);
                    Assert.That(SEntMan.HasComponent<CMUPlayableSpeciesComponent>(mob), Is.EqualTo(prototype.ID != "Human"), prototype.ID);
                }
            });
        });
    }

    [Test]
    public async Task RandomCharactersStayHuman()
    {
        await Server.WaitAssertion(() =>
        {
            for (var i = 0; i < 20; i++)
            {
                Assert.That(HumanoidCharacterProfile.Random().Species, Is.EqualTo(HumanoidCharacterProfile.DefaultSpecies));
                Assert.That(HumanoidCharacterProfile.Random(new HashSet<string> { "Dwarf" }).Species,
                    Is.EqualTo(HumanoidCharacterProfile.DefaultSpecies));
            }
        });
    }

    /// <summary>One line for each body part and organ that can be hurt.</summary>
    private List<string> Anatomy(EntityUid mob)
    {
        var lines = new List<string>();
        var query = SEntMan.EntityQueryEnumerator<OrganComponent>();
        while (query.MoveNext(out var uid, out var organ))
        {
            if (organ.Body != mob)
                continue;

            if (SEntMan.TryGetComponent(uid, out BodyPartHealthComponent? part))
                lines.Add($"{organ.Category} health {part.Max} severed at {part.SeveranceThreshold}");
            if (SEntMan.TryGetComponent(uid, out BoneComponent? bone))
                lines.Add($"{organ.Category} bone {bone.IntegrityMax}");
            if (SEntMan.TryGetComponent(uid, out OrganHealthComponent? health))
                lines.Add($"{organ.Category} organ {health.Max}");
        }

        return lines;
    }
}
