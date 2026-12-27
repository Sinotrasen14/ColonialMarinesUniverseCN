using Content.Server.GameTicking;
using Moq;
using NUnit.Framework;
using Robust.Shared.Console;
using Robust.Shared.Player;
using Robust.Shared.Utility;
#if TOOLS && !FULL_RELEASE && !RELEASE
using Content.Server.Maps;
#endif

namespace Content.CMU.Tests.Maps;

[TestFixture]
public sealed class CMUResaveCommandTest
{
#if TOOLS && !FULL_RELEASE && !RELEASE
    [TestCase(true, true, false, "", false)]
    [TestCase(true, true, false, "--confirm", true)]
    [TestCase(true, true, false, "--confirm extra", false)]
    [TestCase(true, true, false, "confirm", false)]
    [TestCase(true, false, true, "--confirm", false)]
    [TestCase(true, false, false, "--confirm", false)]
    [TestCase(true, true, true, "--confirm", false)]
    [TestCase(false, true, false, "--confirm", false)]
    public void ExportRequiresLocalServerConsoleAndConfirmation(bool server, bool local, bool player,
        string command, bool expected)
    {
        var host = new Mock<IConsoleHost>();
        host.SetupGet(h => h.IsServer).Returns(server);
        var shell = new ConsoleShell(host.Object, player ? Mock.Of<ICommonSession>() : null, local);
        string[] args = command.Length == 0 ? [] : command.Split(' ');
        Assert.That(ResaveCommand.CanExportMaps(shell, args), Is.EqualTo(expected));
    }

    [TestCase("/Maps/CMU14/Planets/BanerjeesCanal/BanerjeesCanalMultiZ0.yml")]
    [TestCase("Maps/grid.yml")]
    public void ExportNeverShadowsTheSource(string source)
    {
        var root = new ResPath("/cmu-map-resaves/run");
        var output = ResaveCommand.ExportPath(root, new ResPath(source));
        Assert.That(output.CanonPath, Is.EqualTo("/cmu-map-resaves/run/" + source.TrimStart('/')));
    }
#else
    [Test]
    public void ReleaseServerContainsNoBulkMapCommand()
    {
        Assert.That(typeof(GameTicker).Assembly.GetType("Content.Server.Maps.ResaveCommand"), Is.Null);
    }
#endif
}
