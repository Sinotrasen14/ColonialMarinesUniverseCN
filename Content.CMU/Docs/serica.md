# USS Serica and Ground Assault

Ship made by @arbs0485, @steelpoint and @.f.f

In Distress Signal, planets with a Govfor ship start offer **USS Serica** alongside the platoon’s usual ship after the Govfor platoon vote. The lobby uses the selected ship’s full name. After choosing the planet and platoon in the lobby, use `setgovfor ship CMUSerica` or `setopfor ship CMUSerica` for the side that starts aboard. This stops the vote sequence. The landing computer is in forward CIC on deck 3, at source tile **(24, 63, 3)**.

The deck 3 CIC armory has a command tablet cabinet immediately east of the staff locker on the north wall, at source tile **(18, 58, 3)** or local **(-4.5, 24.5)**. The owning side’s command access opens it. Round setup stocks a single matching tablet. Taking the tablet does not respawn it. Ship markers use the selected platoon’s vendors. Serica keeps the original appearance of its custom consoles and doors when assigning faction controls.

| Deck | Landmarks |
| --- | --- |
| 1 · Well deck | Lower dropship berth, vehicle lift and four boarding ramps with 18 independently mapped door tiles |
| 2 · Hangar | Requisitions, barracks, squad prep, medical, telecoms, port escape pod and starboard lifeboat |
| 3 · Operations | CIC, upper dropship berth, engineering, research, liaison office, security and starboard escape pod |
| 4 · Command | Upper CIC, briefing room, brig, AI core and liaison escape pod |

[Four-deck map preview](Serica/decks.png) · [Atmospheric entry at 88 seconds](Serica/entry.png)

The map preview shows the well deck and hangar across the top, then operations and command below. It shows the layout before round setup spawns the dropships. The sky preview comes from the reentry shader.

## Flight orders

Officers with the owning side’s command access can open the landing computer in deck 3 CIC. Select a center in cyan. The orange outline shows the full ship and the orange fill shows the well deck and ramp approaches. The computer reports the obstruction count. To adjust it, type the exact signed X and Y coordinates or move one tile with North, South, East or West. Yellow previews a local change. **Scan site** or Enter asks the server to check it and share the new designation. **Reset** restores the current shared plan. Another officer can change the shared designation. Confirm the final order with a second click.

- **Remain in orbit** commits the ship to normal dropship deployment and hijack rules. Corsat and maps without primary LZs use this mode automatically.
- **Begin descent** unlocks 15 minutes into the round. At minute 25 automatic descent tries the designated point first. It surveys the primary zones of the owning side out to 24 tiles on each axis, preferring clear sites and then the least obstructed site in its sample. If no site passes, the ship holds altitude and rescans.
- **Site checks** cover map bounds, occupied pads, traffic, protected hive structures, towers, the well deck and three tiles beyond the ramp lips. A new hazard can still abort the approach. Clearance fire only targets destructible collision obstacles inside the filled area. It leaves the ground under upper-deck overhangs alone.
- **Descent** takes three minutes. The landing computer confirms the lock locally. Other crew hear the hull and engine loads. The surface hears incoming rounds and the atmospheric pressure front. The flight computer shows the current stage.
- **Orbital clearance** starts 30 seconds after locking a cluttered site. Up to three salvos launch seven seconds apart, each taking 4.25 seconds to arrive. The crew hears the launch tubes and distant hits. The surface hears the incoming rounds and impacts. Up to three visible warheads trail smoke over each group of targets for the last second of flight. Impacts use the HE orbital bombardment flash, shock wave and debris. The damage stays confined to the rechecked obstructions.
- **Final clearance** uses the same lower hull and ramp footprint. Dense sites split the sweep between both passes. At 2 minutes 30 seconds the ship surveys the site again, warns of any remaining obstructions and checks for new construction. Close-range shots leave at 2 minutes 38, 40 and 43 seconds as needed, with 1.25 seconds to impact. Each shot rechecks its targets and skips cleared ground. New protected structures cause a wave-off. A clear site stays silent through both passes.
- **Hull sounds** carry through all four decks during the quieter parts of the descent. Listen for the rivets popping after the pressure waves. The close-range battery has a stronger impact onboard and a separate flyby and blast outside.
- **Atmospheric entry** begins at 1 minute 5 seconds. The second shock passes at 1 minute 44 seconds. The ship casts its full shadow at 2 minutes 30 seconds. Downwash begins six seconds before contact. After touchdown the gear settles for another 5.25 seconds. Vent condensation leaves the air mixture unchanged.
- **Cabin lighting** shifts from alternating yellow warnings into staggered circuit flickers, red emergency lighting and rolling brownouts. A yellow chase runs down the ship on final approach. After contact, the powered fixtures return to their own colors and brightness.
- **Window views** change as the amber horizon rises into view. Red plasma fills the sky, swept by three pressure fronts and streaks of burning debris. The clouds below become visible as Serica slows. The same sky clock runs across all four decks.
- **Deck clearance** happens on contact. Each upper level removes colony floors, walls, furniture, loose items and decals inside the ship, including empty landing pad spaces, open shafts and parked craft. Exterior cutouts and neighboring tiles stay intact. The ground keeps its terrain. The well deck covers landing lights underneath it, including their stripes and glow. They reappear in place on liftoff. The two Mohawks lock in place after docking and regain flight control at departure.
- **Touchdown** counts as the first marine landing for xeno evolution, medical access, intel announcements, weather cleanup and LZ defenses. This works without launching a dropship. It opens the ramps and deploys temporary perimeter sentries for ten minutes. Buckle in before impact. Anyone underneath an arriving deck risks fatal injuries. The hull array covers the first 15 tiles around the perimeter and provides partial coverage to 35 tiles. Surface operations disable orbital fire and supply launches. Hive boons waive the marine count check and tower takeover can start by minute 40.
- **Charge ascent engines** unlocks 30 minutes after landing. The 20-minute charge pauses when at least six of the twelve drive reactors are down. An officer may abort while more than ten minutes remain. Liftoff takes another 30 seconds. Ramps seal ten seconds before departure.
- A ground nuclear device never launches the ship. Only the crew can order it to leave. <!-- CNCMU -->

## Admin flight controls

Run **cmuserica land** or **cmuserica launch** in the console. <!-- CNCMU --> They set the switches below.

Open **server VV** on the **well deck grid** and expand **CMUSericaFlight**. Each switch resets itself after the server processes it.

- Set **ForceLanding** to true to start the normal three-minute descent before clearance or override a voluntary orbital hold. A selected site must still pass its survey. With no selection, the computer looks for a safe location near an eligible pad. Corsat and maps without usable landing zones stay in orbit.
- Set **ForceRelaunch** to true while landed or charging to skip the ground wait and engine charge. The normal 30-second liftoff begins immediately. Ramps seal with ten seconds left. **Withdrawal ends the round** when Serica returns to orbit.

## Equipment

Coordinates use the DMM convention of (x, y, deck), starting in the southwest. The comparison viewer’s highlight button covers 32 placements on the well deck, 151 in the hangar, 154 on operations, 67 on command and 13 on the lifeboat.

Rooms with a mapped APC use that room's equipment, lighting and environment circuits when the ship is prepared. CM14 represents a room on each grid separately. Controller-less strips of the hull, ramps and auxiliary hangar retain ship supply. Removing the medical APC interrupts cryo without shutting down the research analyzer.

### Medical

- Drag a patient onto either cryo chamber at (36–37, 26, 2). Insert a beaker, select **Start** and watch damage, chamber temperature and reagent volume. Treatment accepts one patient at a time. The patient can move to escape. Power loss ejects the occupant. **Release** ejects the patient and **Eject sample** returns the beaker.
- The oxygen rack at (38, 26, 2) starts with ten tanks. Choose **Dispense oxygen** to take one and use a held tank on the rack to return it. Use an empty gel bottle on the fabricator at (39, 14, 2) to refill it.
- Six sleepers use the CM14 patient bay and console systems with their own medication lists. Apply a sleeper disk to the pod or its nearest sleeper console to expand the medicine selection and increase dialysis from 3 to 8 units per second. The four synthetic maintenance stations use the CM14 charging and repair cycle.

### Research and containment

- At (35, 22, 3), insert a xenonid heart and select **Process**. The analyzer starts with 1,000 biomass. It queues up to ten purchases. Available outputs are a laser scalpel, an incision manager, an upgraded incinerator tank, a chemical extractor, reinforced splints, and upgrade disks for sleepers and reagent grinders.
- Use a grinder disk on one of the four reagent grinders to raise capacity from 16 to 25 and cut the cycle from six seconds to three. The kitchen juicer has its own large beaker.
- Use a folded extractor in hand to deploy it, then use a sample beaker on it. Only the volume accepted by the laboratory is removed. Use an empty hand to pack the extractor.
- Each research panel controls the doors, shutters and flashers on its own circuit. Either emergency button at (37, 19, 3) or (44, 23, 3) toggles the six internal lockdown shutters and changes the alert. Each button has its own five-minute cooldown. The shutters remain locked until a button lifts the lockdown.
- The tag case contains seven tags and a multitool. Program a tag with the multitool, then keep it in hand during the five-second implantation. The multitool removes the tag and its added IFF membership.

### Brig and supplies

- Security can set a timed sentence, pause or resume, reset the timer, release the cell, or fire its linked flashers. The permanent cell needs a manual release. The controls use the ship’s security and command access groups.
- Forensic solution reveals existing fingerprints for one minute when it contacts an object with recorded prints. Each evidence bag holds a single item. The corporate codebook generates ten challenge and response pairs shared across copies for that round.
- At either payment scanner, the seller sets an amount and note. The buyer uses their own ID on the scanner. The server checks both accounts and records the debit and credit. The ATM uses the CM14 banking system.
- Apply brown face paint in hand and remove it with paper. Use a toner cartridge on a photocopier with depleted toner. Deploy folded tents using their native CM14 actions.

## Source and conversion

The input maps are `USS_Serica.dmm` and the matching Serica lifeboat from [CMSS13 PR 13655](https://github.com/cmss13-devs/cmss13/pull/13655). Credits go to Steelpoint, Mary, Arbs and CM-SS13 contributors. The conversion used [CMU Cartographer](https://cmu14.com/) to read the DMM and resolve the local CM14 prototype catalog. New RSI metadata and the tile and audio attribution files identify the original assets.

Keep all four origins aligned. Source tile `(x,y,z)` maps to grid tile `(x-23,y-34)` on deck `z`. Its center is `(x-22.5,y-33.5)`. The source spans 54 by 67 tiles per level, including staging spaces beyond the 45 by 67 main hull. The well deck owns the flight. The upper levels follow the Z network. Escape craft have independent grids.

| Grid | Non-space tiles | Area entries | Placed entities |
| --- | ---: | ---: | ---: |
| Well deck | 953 | 953 | 852 |
| Hangar | 1,957 | 2,275 | 2,880 |
| Operations | 2,505 | 2,515 | 2,611 |
| Command | 2,060 | 2,348 | 1,541 |
| Lifeboat | 69 | 82 | 81 |

For either side starting aboard Serica, Omaha uses the lower hangar and Midway uses the upper hangar. Their landing gear sits on decks 1 and 3, with the cabin one level above. The service and requisitions lifts use separate sets of retractable railings. Retracted rails leave the path clear and raised rails block movement along their edge.

Security monitors show the three decks with mapped cameras. The tactical table reconstructs all four ship grids. The four short perspective stair graphics are same-deck transitions in the DMM. Only paired flights change decks. Serica stairs do not automatically open the upstairs preview.

The deck maps retain the original wall, floor, open-space and room coordinates. A two-tile airlock uses two adjacent CM14 doors facing each other. All 28 climbs use the native CM14 stair height curve. Walk along a flight to move between floors. The upper trim has no second movement trigger. Furniture and loose items use map coordinates, with grid-mounted equipment aligned to the tile that provides power, sealing or interaction. There are 32 source pixels per tile.

Each main deck has a fixed position and zero rotation in its current map. The server removes its shuttle controls, enforces static physics and restores its assigned berth if anything displaces it. Only a scripted landing or liftoff changes the berth. Dropships and escape craft keep their own movement.

Open shafts between decks have 197 air seals along their edges so the atmosphere system does not treat the level below as vacuum. The seals leave the view and movement through the shafts clear. Across all five grids, 2,148 solid tiles have no initial gas. When changing the layout, keep the grid atmosphere in sync with the anchored airtight objects. Air stored in a solid wall gets pushed into nearby rooms at startup and can trip the firelocks.

All 97 firelocks start open. The source assigns 58 to east and 39 to south. Each one seals its passage during an atmosphere alarm and opens again on all-clear. Keep the inherited turf directions when importing floors. In the deck 3 CIC, the nine tiles at x 22–24 and y 53–55 use nine different frames of the same emblem. The diagonal direction on full-tile framed windows is a placement flag in the source. Their CM14 transforms stay on the grid axes.

CM14 uses platoon vendors, latejoin points, native escape pods and a life support vent system. A single ramp door also enforces the exterior seal. The DMM's hidden pipe network, auxiliary docking ports, response-team start points and hunter teleport landmarks have no individual equivalent in this map. The 417 previously generic placements now use dedicated mappings. The source itself includes solid engine housings, signs, prop weapons and nonfunctional spare hatches. CM14's active machines, equipment, doors, lights and auto-tiling can differ from the DMM's editor frames.

### Known gameplay differences

The CM14 implementation preserves the map coordinates and uses native systems where the games differ. Remaining differences include the following.

- CM14 cryo uses its damage and reagent systems. It does not reproduce CMSS13 body temperature, death-stage warnings or every drug interaction. The kitchen processor excludes synthetic occupants. CMSS13 has special limb handling for them.
- CM14 hearts preserve tier, so yields use tier when the donor caste is unavailable. The analyzer implements seven products. The royal research tree, research contracts, armor plate upgrades, dedicated smoke tank and global autodoc unlocks remain outside this implementation. The extractor credits a shared chemical reserve. CMSS13’s reagent-specific research progression differs.
- IFF tags store one programmed CM14 faction. Payment terminals, brig records, alarms, wearable gear, dropship parts and tent interiors use CM14 rules. The original random crate and barrel choices are fixed. The AR visor lacks the CMSS13 cycling color effect. Three manual types that pointed to external wiki pages open native CM14 guides.
- The gun-spawner marker resolves to a damaged prop rifle. The six orientation pamphlets use the paper sprite from their subtype. The original art, positions and behavior notes for the 417 placements are recorded in the accompanying comparison package.

## Verification

Run `dotnet test Content.IntegrationTests -c Tools --filter FullyQualifiedName~CMUSericaTest` for faction-specific tablets and access, both clearance passes, hull and ground audio routing, interrupted approaches, light timing, reentry shader loading, ship loading, docked Mohawk physics, upper-level clearance, deck alignment, the CIC emblem, the five drop pads, console art, light offsets, moving rail collision, camera grids, four-deck reconstruction, sprite layers and tints, firelock alarms, paired doors, stairs, protected sites, occupied landings, emergency departure, reactor interruption, return to orbit, loaded inventories, oxygen, cryo, cell circuits, APC removal and replacement, research, codebooks and fingerprint reveal. A live round with the stock launcher is still needed to check presentation, player interaction, the selected platoon's equipment and dropship operations.
