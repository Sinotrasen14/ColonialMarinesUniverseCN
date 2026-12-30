# The automated loadout vendor

How to add factions, jobs and kits to it. For how the code is laid out, see
[Where the code is](#where-the-code-is).

The automated loadout vendor saves what a player wears and later packs it into a
case, bought from the gear vendors on the same grid. Everything about who sees
what is in YAML. Pick the case that matches what you are adding.

| You are adding | Do |
|---|---|
| A GOVFOR/OPFOR platoon using the existing jobs | [1](#1-a-platoon) only |
| A platoon with its own versions of jobs | [1](#1-a-platoon) and [2](#2-a-new-job) |
| A new role | [2](#2-a-new-job) |
| A group outside both sides | [3](#3-a-group-with-its-own-vendor) |
| A ready-made kit for a platoon | [4](#4-a-default-kit) |

The files, all under `Content.CMU/Resources`:

- Roles: `Prototypes/CMU14/Economy/Vendors/Loadouts/categories.yml`
- Vendors: `Prototypes/CMU14/Economy/Vendors/Loadouts/vendors.yml`
- Default kits: `Prototypes/CMU14/Economy/Vendors/Loadouts/default_kits.yml`
- Map markers: `Prototypes/CMU14/RoundSetup/Platoons/vendor_markers.yml`
- Text: `Locale/en-US/CMU14/vendors/loadout-vendors.ftl`

## 1. A platoon

Nothing in the loadout files, unless it should have [default kits](#4-a-default-kit). The GOVFOR or OPFOR vendor is used whichever
platoon holds the side, and new loadouts are labelled with the platoon's `id`.

What a loadout can be made of comes from the platoon's `vendorSet`. Give it
gear vendors for the roles it has, and place their markers on the same grid as
the loadout vendor. Loadouts made in other platoons then print with the closest
match from those vendors.

## 2. A new job

A role lists the jobs of both sides, so a loadout saved on one shows on the other.
If the job is a platoon's version of an existing one, add it to that role's `jobs`:

```yaml
- type: cmuLoadoutCategory
  id: CMULoadoutSquadRifleman
  ...
  jobs:
  - AU14JobGOVFORSquadRifleman
  - AU14JobGOVFORSquadRiflemanMYPLATOON # new
```

If it is a new role, add a role. Then list its `id` in `vendors.yml`, in the
`categories` of `CMULoadoutVendorMachineBase` (the GOVFOR and OPFOR vendors) and
of `CMULoadoutVendorGeneral`. The order there is the order on the sidebar:

```yaml
- type: cmuLoadoutCategory
  id: CMULoadoutScout
  name: cmu-loadout-role-scout                # add to the .ftl
  section: cmu-loadout-section-line-infantry  # the fold it goes under
  jobs:
  - AU14JobGOVFORScout
  - AU14JobOPFORScout
```

- A new `section` only needs its text in the `.ftl`.
- Don't rename a role's `id` later. Saved loadouts are filed under it and would
  stop showing.

A job that isn't in any role can't open the GOVFOR or OPFOR vendor.

## 3. A group with its own vendor

For a group called `ABC`:

1. **Roles.** Add its roles as in step 2, listing them only on its own vendor.
2. **Vendor.** Add it to `vendors.yml`:

   ```yaml
   - type: entity
     parent: CMULoadoutVendorMachineBase
     id: CMULoadoutVendorABC
     name: ABC automated loadout vendor
     components:
     - type: AccessReader
       access: [ [ "ABCAccess" ] ]
     - type: CMULoadoutVendor
       network: cmu-loadout-network-abc
       accentColor: "#8A6D3B"
       categories:
       - CMULoadoutABCGuard
   ```

3. **Text.** Add the roles, any new section and the network line to the `.ftl`.
4. **Place it.** Put the vendor on the map directly. The markers below only cover
   GOVFOR and OPFOR.

## 4. A default kit

Default kits are listed under their role for everyone in the platoon. They are
bought from the vendors like any other kit. Add one to `default_kits.yml`:

```yaml
- type: cmuDefaultLoadout
  id: CMUDefaultLoadoutMYPLATOONRifleman
  name: cmu-loadout-default-myplatoon-rifleman # add to the .ftl
  category: CMULoadoutSquadRifleman      # the role
  platoon: MYPLATOON                     # the platoon's id
  slots:
    belt:
      proto: CMBeltMarine
      contents:
      - { proto: CMMagazineRifleM54CMK1, container: storagebase, x: 0, y: 0 }
```

- `note` is optional text shown on the kit, up to 200 characters. Add it to the `.ftl`.
- `filled: true` is for a meal, pill bottle or packet, flare pouch or flare pack
  with its normal contents. Don't list what is in it.
- `CMULoadoutDefaultsTest` fails if the platoon's vendors can't supply all of it.

## Placing vendors

| Marker | Spawns |
|---|---|
| `CMUVMarkerShipLoadoutVendor` | The vendor of the side whose ship it is |
| `CMUVMarkerGovforLoadoutVendor` | GOVFOR |
| `CMUVMarkerOpforLoadoutVendor` | OPFOR |

The ship marker works like `VMarkershipClothing` and the other ship vendor
markers: put it on the ship and it spawns for whichever side has that ship. Every
platoon gets its side's vendor. To give one platoon its own, set it in that
platoon's vendor set, like any other vendor:

```yaml
- type: platoonVendorSet
  id: ABC
  vendors:
    LoadoutVendor: CMULoadoutVendorABC
```

Admin ghosts can open any of them without an ID. Their kits are spawned, so they
don't use up the platoon's stock. Moderators can see and take down public kits, and
look at what a player has saved, with `loadoutadmin` or Loadouts in the admin menu.

The vendor needs power on the equipment channel, so put it in an area with an
APC. `CMULoadoutVendorGeneralFree` runs without. Like the gear vendors, it can't
be damaged.
`printCooldown` is the wait between two kits for the same person. Its sprite stands in until the vendor has its own.

The vendor buys from every gear vendor on its grid that the player could open
themselves. Set `linkRange` on it, in tiles, to only use nearby ones. With
`economy: Free` it spawns everything instead, for sandbox and events.

## Closest matches

Worn gear that none of the vendors stock is swapped for the most alike item that
fits the same slot. No setup is needed: it compares what the items hold, protect
against and are called, and what they inherit from. Naming a rig "ammo load rig"
and giving it the usual parent and storage whitelist is enough. Players can
choose another replacement in the viewer, and that choice is remembered.

Things inside bags are never swapped, and guns only when the player picks one:
the viewer offers every gun your vendors stock that is loaded the same way
(magazine or by hand) and is a sidearm if theirs was. The kit's magazines then
become ones the new gun's magazine slot accepts, so stock its ammo too. Players
can also pick other ammo the gun takes, and other attachments its mounts accept,
from what your vendors stock. New guns
need no setup for this.

A saved chevron always prints as the player's own current one. Saved patches are
replaced by those the platoon's uniform comes with (`startingAccessories`), or
else by the ones in its vendors.

## Checking it

```
dotnet test Content.IntegrationTests --filter "FullyQualifiedName~CMULoadout"
```

This catches a role a vendor lists that doesn't exist, a vendor that doesn't
spawn, and a marker without its vendor. Run the YAML linter for missing jobs.
To see the window without a round, start the client with
`--cvar cmu.panel_preview=loadout`.

## Where the code is

| File | What it does |
|---|---|
| `Server/Vendors/Loadouts/CMULoadoutVendorSystem.cs` | The vendor: opening it, saving and printing |
| `… .Editing.cs` | Rename, note, pin, move, duplicate, delete and taking items out |
| `… .Sharing.cs` | Default kits, public loadouts and importing |
| `CMULoadoutBuilderSystem.cs` | Reads what someone wears, and buys and builds a kit |
| `… .Swaps.cs` | Closest matches, chosen guns and ammo, chevrons and patches |
| `CMULoadoutAccessSystem.cs` | A person's job, side and platoon |
| `CMULoadoutStorageSystem.cs` | Loads and saves loadouts, one compressed row per player |
| `CMULoadoutAdminEui.cs` | The `loadoutadmin` window |
| `Shared/Vendors/SharedCMAutomatedVendorSystem.CMULoadouts.cs` | Buys from a gear vendor by its menu's own rules |
| `Shared/Vendors/Loadouts/` | The saved data, components, prototypes and UI messages |
| `Client/Vendors/Loadouts/` | The windows. `CMUVendorTerminal.cs` is the look they share |

Nothing the client sends is trusted with items: a loadout only ever gets what
was worn when it was saved, and the server buys each item again when printing.
