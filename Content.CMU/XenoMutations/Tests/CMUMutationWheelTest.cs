using Content.Client.CMU14.XenoMutations;
using NUnit.Framework;

namespace Content.Tests.CMU14.XenoMutations;

[TestFixture]
public sealed class CMUMutationWheelTest
{
    // An I, a Y and an X. Y points down.
    [TestCase(2, 0, 0, -1)]
    [TestCase(2, 1, 0, 1)]
    [TestCase(3, 0, -0.866f, -0.5f)]
    [TestCase(3, 1, 0.866f, -0.5f)]
    [TestCase(3, 2, 0, 1)]
    [TestCase(4, 0, -0.707f, -0.707f)]
    [TestCase(4, 1, 0.707f, -0.707f)]
    [TestCase(4, 2, 0.707f, 0.707f)]
    [TestCase(4, 3, -0.707f, 0.707f)]
    public void CirclesFormLetters(int count, int index, float x, float y)
    {
        var direction = CMUMutationWheel.Direction(index, count);
        Assert.That(direction.X, Is.EqualTo(x).Within(0.001f));
        Assert.That(direction.Y, Is.EqualTo(y).Within(0.001f));
    }
}
