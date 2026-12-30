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
}
