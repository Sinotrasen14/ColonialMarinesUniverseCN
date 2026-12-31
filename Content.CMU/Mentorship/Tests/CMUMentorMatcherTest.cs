using System;
using System.Collections.Generic;
using Content.Shared.CMU14.Mentorship;
using NUnit.Framework;
using Robust.Shared.Network;

namespace Content.CMU.Tests.Mentorship;

[TestFixture]
public sealed class CMUMentorMatcherTest
{
    private static readonly NetUserId A = new(Guid.NewGuid());
    private static readonly NetUserId B = new(Guid.NewGuid());
    private static readonly NetUserId C = new(Guid.NewGuid());
    private static readonly NetUserId D = new(Guid.NewGuid());

    [Test]
    public void MentorGetsOneApprenticeInOrder()
    {
        var bindings = CMUMentorMatcher.Match(
            [new CMUMentorCandidate(A, CMUApprenticeTypes.All, CMUApprenticeTypes.None)],
            [new CMUApprenticeCandidate(B, CMUApprenticeTypes.Corpsman), new CMUApprenticeCandidate(C, CMUApprenticeTypes.Corpsman)]);
        Assert.That(bindings, Is.EqualTo(new[] { new CMUMentorBinding(A, B, CMUApprenticeTypes.Corpsman) }));
    }

    [Test]
    public void SeparatedPairIsNotMadeAgain()
    {
        var bindings = CMUMentorMatcher.Match(
            [new CMUMentorCandidate(A, CMUApprenticeTypes.All, CMUApprenticeTypes.None)],
            [new CMUApprenticeCandidate(B, CMUApprenticeTypes.Xeno), new CMUApprenticeCandidate(C, CMUApprenticeTypes.Xeno)],
            new HashSet<(NetUserId, NetUserId)> { (A, B) });
        Assert.That(bindings, Is.EqualTo(new[] { new CMUMentorBinding(A, C, CMUApprenticeTypes.Xeno) }));
    }

    [Test]
    public void MentorOnlyGetsTheTypesTheyTeach()
    {
        var bindings = CMUMentorMatcher.Match(
            [new CMUMentorCandidate(A, CMUApprenticeTypes.CombatTech | CMUApprenticeTypes.Corpsman, CMUApprenticeTypes.None)],
            [new CMUApprenticeCandidate(B, CMUApprenticeTypes.Rifleman), new CMUApprenticeCandidate(C, CMUApprenticeTypes.None)]);
        Assert.That(bindings, Is.Empty);
    }

    [Test]
    public void MentorOfTheSameRoleComesFirst()
    {
        var bindings = CMUMentorMatcher.Match(
            [
                new CMUMentorCandidate(A, CMUApprenticeTypes.All, CMUApprenticeTypes.Rifleman),
                new CMUMentorCandidate(B, CMUApprenticeTypes.All, CMUApprenticeTypes.CombatTech),
            ],
            [new CMUApprenticeCandidate(C, CMUApprenticeTypes.CombatTech), new CMUApprenticeCandidate(D, CMUApprenticeTypes.Corpsman)]);
        Assert.That(bindings, Is.EqualTo(new[]
        {
            new CMUMentorBinding(B, C, CMUApprenticeTypes.CombatTech),
            new CMUMentorBinding(A, D, CMUApprenticeTypes.Corpsman),
        }));
    }

    private const CMUApprenticeTypes Pilot = CMUApprenticeTypes.Flight | CMUApprenticeTypes.Command;

    // The same group.
    [TestCase(CMUApprenticeTypes.Medical, CMUApprenticeTypes.Medical, CMUApprenticeTypes.Medical, true)]
    [TestCase(CMUApprenticeTypes.Flight, Pilot, Pilot, true)]
    // Command holds the flight group, both ways.
    [TestCase(CMUApprenticeTypes.Command, CMUApprenticeTypes.Command, Pilot, true)]
    [TestCase(CMUApprenticeTypes.Command, Pilot, CMUApprenticeTypes.Command, true)]
    // The commander is not in the flight group.
    [TestCase(CMUApprenticeTypes.Flight, CMUApprenticeTypes.Command, Pilot, false)]
    // Another group, and no group at all.
    [TestCase(CMUApprenticeTypes.All, CMUApprenticeTypes.Command, CMUApprenticeTypes.Medical, false)]
    [TestCase(CMUApprenticeTypes.All, CMUApprenticeTypes.Rifleman, CMUApprenticeTypes.Medical, false)]
    // Outside the groups, the mentor may play anything.
    [TestCase(CMUApprenticeTypes.RadioOperator, CMUApprenticeTypes.Rifleman, CMUApprenticeTypes.RadioOperator, true)]
    public void GroupsNeedAMentorOfTheGroup(CMUApprenticeTypes teaches, CMUApprenticeTypes mentorPlays,
        CMUApprenticeTypes apprenticePlays, bool paired)
    {
        var bindings = CMUMentorMatcher.Match(
            [new CMUMentorCandidate(A, teaches, mentorPlays)],
            [new CMUApprenticeCandidate(B, apprenticePlays)]);
        Assert.That(bindings, Has.Count.EqualTo(paired ? 1 : 0));
    }

    [Test]
    public void PilotIsBoundAsFlight()
    {
        var bindings = CMUMentorMatcher.Match(
            [new CMUMentorCandidate(A, CMUApprenticeTypes.Command, CMUApprenticeTypes.Command)],
            [new CMUApprenticeCandidate(B, Pilot)]);
        Assert.That(bindings, Is.EqualTo(new[] { new CMUMentorBinding(A, B, CMUApprenticeTypes.Flight) }));
    }
}
