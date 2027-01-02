using Content.Server.CMU14.Lobby;
using Content.Shared.CMU14.Lobby;
using NUnit.Framework;

namespace Content.Tests.CMU14.Lobby;

[TestFixture]
public sealed class CMUTutorialVideoTest
{
    [TestCase("BV1w12wzVEje")]
    [TestCase("https://www.bilibili.com/video/BV1w12wzVEje")]
    [TestCase("https://www.bilibili.com/video/BV1w12wzVEje/?spm_id_from=333.1007&p=2")]
    public void FindsId(string text)
    {
        Assert.That(CMUTutorialVideo.TryParseId(text, out var id), Is.True);
        Assert.That(id, Is.EqualTo("BV1w12wzVEje"));
    }

    [TestCase("")]
    [TestCase("BV123")]
    [TestCase("https://www.bilibili.com/")]
    public void RejectsOtherText(string text) =>
        Assert.That(CMUTutorialVideo.TryParseId(text, out _), Is.False);

    [TestCase("BV1w12wzVEje-新手教学 1-2.jpg", "新手教学 1-2")]
    [TestCase("BV1w12wzVEje-v1.5 guide.PNG", "v1.5 guide")]
    [TestCase("BV1w12wzVEje.webp", "")]
    public void ReadsTitleFromFileName(string name, string expected)
    {
        Assert.That(CMUTutorialVideoSystem.TryParseFileName(name, "BV1w12wzVEje", out var title), Is.True);
        Assert.That(title, Is.EqualTo(expected));
    }

    [TestCase("工程师教学", "", "engi")]
    [TestCase("总工程师教学", "", "ce")]
    [TestCase("How to play Queen", "", "xenoqueen")]
    [TestCase("开服公告", "", null)]
    [TestCase("工程师教学", "medic", "medic")]
    public void ShowsIconOfJobInTitle(string title, string chosen, string icon) =>
        Assert.That(new CMUTutorialVideo("BV1w12wzVEje", title, [], chosen).ShownIcon, Is.EqualTo(icon));

    [TestCase("BV1w12wzVEje-title.txt")]
    [TestCase("BV1w12wzVEjf-title.jpg")]
    [TestCase("BV1w12wzVEje title.jpg")]
    public void SkipsOtherFiles(string name) =>
        Assert.That(CMUTutorialVideoSystem.TryParseFileName(name, "BV1w12wzVEje", out _), Is.False);
}
