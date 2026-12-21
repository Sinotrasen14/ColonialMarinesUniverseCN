using Content.IntegrationTests.Fixtures;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.CMU14.Localization;

public sealed class CMUEntityLocalizationMigrationTest : GameTest
{
    public override PoolSettings PoolSettings => PsDisconnected;

    [Test]
    public async Task MigratedEntitiesUseChineseByDefaultAndCanSwitchToEnglish()
    {
        await Server.WaitAssertion(() => Check(
            Server.ResolveDependency<ILocalizationManager>(),
            Server.ResolveDependency<IConfigurationManager>(),
            Server.ResolveDependency<IPrototypeManager>()));

        await Client.WaitAssertion(() => Check(
            Client.ResolveDependency<ILocalizationManager>(),
            Client.ResolveDependency<IConfigurationManager>(),
            Client.ResolveDependency<IPrototypeManager>()));
    }

    private static void Check(ILocalizationManager localization, IConfigurationManager configuration, IPrototypeManager prototypes)
    {
        var flamer = prototypes.Index<EntityPrototype>("RMCWeaponFlamerSpec");
        var backpack = prototypes.Index<EntityPrototype>("RMCBackpackBroiler");
        Assert.That(localization.DefaultCulture?.Name, Is.EqualTo("zh-CN"));
        Assert.That(flamer.SetName, Is.EqualTo("M240-T incinerator unit"));
        Assert.That(backpack.SetName, Is.EqualTo("Broiler-T flexible refueling system"));
        Assert.That(flamer.Name, Is.EqualTo("M240-T 焚化器"));
        Assert.That(backpack.Name, Is.EqualTo("Broiler-T 柔性加油系统"));
        Assert.That(flamer.Description, Does.Contain("燃料"));
        Assert.That(localization.GetString("rmc-broiler-switch-tank", ("n", 2)), Does.Contain("燃料罐"));

        try
        {
            configuration.SetCVar(CVars.LocCultureName, "en-US");
            Assert.That(localization.DefaultCulture?.Name, Is.EqualTo("en-US"));
            Assert.That(flamer.Name, Is.EqualTo(flamer.SetName));
            Assert.That(backpack.Name, Is.EqualTo(backpack.SetName));
            Assert.That(flamer.Description, Is.EqualTo(flamer.SetDesc));
        }
        finally
        {
            configuration.SetCVar(CVars.LocCultureName, "zh-CN");
        }

        Assert.That(flamer.Name, Is.EqualTo("M240-T 焚化器"));
    }
}
