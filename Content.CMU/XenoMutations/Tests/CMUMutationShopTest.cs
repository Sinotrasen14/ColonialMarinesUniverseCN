using Content.Shared.CMU14.XenoMutations;
using NUnit.Framework;

namespace Content.Tests.CMU14.XenoMutations;

[TestFixture]
public sealed class CMUMutationShopTest
{
    [TestCase(null, true)]
    [TestCase("CMXenoRunner", true)]
    public void MutationsWithoutCastesAreForEveryone(string xeno, bool expected)
    {
        Assert.That(CMUMutationShop.ForCaste(new CMUXenoMutationPrototype(), xeno), Is.EqualTo(expected));
    }

    [TestCase(null, false)]
    [TestCase("CMXenoRunner", true)]
    [TestCase("RMCXenoRunnerAcider", false)]
    public void CasteMutationsAreForTheirCasteOnly(string xeno, bool expected)
    {
        var mutation = new CMUXenoMutationPrototype();
        mutation.Castes.Add("CMXenoRunner");
        Assert.That(CMUMutationShop.ForCaste(mutation, xeno), Is.EqualTo(expected));
    }
}
