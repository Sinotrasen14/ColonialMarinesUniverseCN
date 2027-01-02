using Content.Shared._RMC14.Marines.Announce;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Announce;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.Ghost.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Shared.CMU14.Weather;

/// <summary>
///     Warnings sent before a weather event: sirens and faction announcements.
/// </summary>
public sealed partial class CMUWeatherSystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedMarineAnnounceSystem _marineAnnounce = default!;
    [Dependency] private SharedXenoAnnounceSystem _xenoAnnounce = default!;

    private static readonly SoundSpecifier MarineWeatherWarningSound =
        new SoundPathSpecifier("/Audio/_RMC14/Effects/radiostatic.ogg", AudioParams.Default.WithVolume(-4));

    private static readonly SoundSpecifier XenoWeatherWarningSound =
        new SoundPathSpecifier("/Audio/_RMC14/Xeno/alien_distantroar_3.ogg", AudioParams.Default.WithVolume(-4));

    private void SendWeatherWarning(Entity<CMUWeatherCycleComponent> ent, CMUWeatherEvent weatherEvent)
    {
        if (weatherEvent.WarningMode == CMUWeatherWarningMode.None)
            return;

        var mapIds = GetCycleMapIds(ent);
        var displayName = GetEventDisplayName(weatherEvent);
        var ev = new CMUWeatherWarningEvent(Transform(ent).MapID, displayName);
        RaiseLocalEvent(ref ev);

        var sirens = weatherEvent.WarningMode == CMUWeatherWarningMode.Default ? 0 : PlayWeatherSirens(mapIds);
        if (weatherEvent.WarningMode == CMUWeatherWarningMode.SirenOnly && sirens > 0)
            return;

        if (weatherEvent.WarningSound is { } warningSound)
            _audio.PlayGlobal(_audio.ResolveSound(warningSound), NetworkFilter(mapIds), true);

        SendFactionWeatherWarnings(mapIds, displayName);
    }

    private void SendFactionWeatherWarnings(HashSet<MapId> mapIds, string displayName)
    {
        bool OnNetwork(EntityUid uid) =>
            TryComp(uid, out TransformComponent? xform) && mapIds.Contains(xform.MapID);

        // Weather reaches everyone on the planet, not only marines, so colonists and survivors hear it too.
        var marineMessage = Loc.GetString("cmu-weather-warning-marine", ("weather", displayName));
        var marineFilter = Filter.Empty().AddWhereAttachedEntity(e =>
            OnNetwork(e) &&
            HasComp<MobStateComponent>(e) &&
            !HasComp<XenoComponent>(e) &&
            !HasComp<GhostComponent>(e));

        _marineAnnounce.AnnounceToMarines(marineMessage, MarineWeatherWarningSound, marineFilter, excludeSurvivors: false);

        var xenoMessage = Loc.GetString("cmu-weather-warning-xeno", ("weather", displayName));
        var xenoFilter = Filter.Empty().AddWhereAttachedEntity(e => OnNetwork(e) && HasComp<XenoComponent>(e));

        _xenoAnnounce.Announce(default,
            xenoFilter,
            xenoMessage,
            _xenoAnnounce.WrapHive(xenoMessage),
            XenoWeatherWarningSound,
            includeGhosts: false);
    }

    private void OnSirenDamaged(Entity<CMUWeatherSirenComponent> ent, ref DamageChangedEvent args)
    {
        var wrecked = _damageable.GetTotalDamage(ent.Owner) >= ent.Comp.WreckDamage;
        if (wrecked == ent.Comp.Wrecked)
            return;

        ent.Comp.Wrecked = wrecked;
        _appearance.SetData(ent, CMUWeatherSirenVisuals.Wrecked, wrecked);
        if (!wrecked || !_net.IsServer)
            return;

        var coords = Transform(ent).Coordinates;
        _audio.PlayPvs(ent.Comp.WreckSound, coords);
        Spawn(ent.Comp.WreckEffect, coords);
    }

    private void OnSirenExamined(Entity<CMUWeatherSirenComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Wrecked)
            args.PushMarkup(Loc.GetString("cmu-weather-siren-wrecked"));
    }

    private int PlayWeatherSirens(HashSet<MapId> mapIds)
    {
        var played = 0;
        var popupRecipients = new Dictionary<ICommonSession, (EntityUid Recipient, string Message, float DistanceSquared)>();
        var query = EntityQueryEnumerator<CMUWeatherSirenComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var siren, out var xform))
        {
            if (siren.Wrecked || !mapIds.Contains(xform.MapID))
                continue;

            _audio.PlayPvs(siren.Sound, uid);
            AddWeatherSirenPopupRecipients(uid, siren, xform, popupRecipients);
            played++;
        }

        foreach (var (session, popup) in popupRecipients)
        {
            _popup.PopupEntity(popup.Message, popup.Recipient, session, PopupType.LargeCaution);
        }

        return played;
    }

    private void AddWeatherSirenPopupRecipients(
        EntityUid sirenUid,
        CMUWeatherSirenComponent siren,
        TransformComponent sirenXform,
        Dictionary<ICommonSession, (EntityUid Recipient, string Message, float DistanceSquared)> popupRecipients)
    {
        var sirenCoords = _transform.GetMapCoordinates(sirenXform);
        var filter = Filter.Empty()
            .AddInRange(sirenCoords, siren.PopupRange, entMan: EntityManager)
            .RemoveWhereAttachedEntity(HasComp<GhostComponent>);

        foreach (var session in filter.Recipients)
        {
            if (session.AttachedEntity is not { } recipient ||
                !TryComp(recipient, out TransformComponent? recipientXform) ||
                recipientXform.MapID != sirenXform.MapID)
            {
                continue;
            }

            var distanceSquared = (_transform.GetWorldPosition(recipientXform) - sirenCoords.Position).LengthSquared();
            if (popupRecipients.TryGetValue(session, out var existing) && existing.DistanceSquared <= distanceSquared)
                continue;

            popupRecipients[session] = (recipient, Loc.GetString(siren.Message, ("siren", sirenUid)), distanceSquared);
        }
    }

    private Filter NetworkFilter(HashSet<MapId> mapIds)
    {
        var filter = Filter.Empty();
        foreach (var mapId in mapIds)
        {
            filter.AddInMap(mapId);
        }

        return filter;
    }
}
