# Weather

A map with a `CMUWeatherCycle` component runs storms by itself. Each cycle goes
**idle -> warning -> running -> cooldown** and covers every floor of the map's z-network.
It replaces the older `RMCWeatherCycle`.

## What a storm does

| Effect | Rule |
|---|---|
| Fire | Smothers fires on mobs, tile fires and campfires by `fireSmotheringStrength` every second |
| Acid | Weakened once per storm, by 10% per point of `fireSmotheringStrength` |
| Blood trails and puddles | Rain washes them away once the first dropship has landed |
| Damage | Exposed mobs take the event's `exposureDamage`, or the harm set by a `WeatherHazard` weather. The `cmu.atmos.weather_hazards` CVar turns both off |
| Lightning strikes | `strikeChance` a second, on open ground. 80% land anywhere on the map, 15% within 12 tiles of an exposed player, and 5% on the spot where one stands, without following them. With nobody exposed, all land anywhere. Sparks crackle for 2 seconds, then the bolt lands. The strike is heard within 15 tiles (`nearRange`), distant thunder from there to 80 (`farRange`), up to 2 seconds late. Other floors hear only the thunder, from right below or above too. Screens shake within 6 tiles on the same floor (`shakeRange`) |
| Struck, alive | Within 1.5 tiles: 25 shock and 25 heat, full stamina crit, a light fire, and 4 seconds (`shockDuration`) of what a taser does when held on someone: a scream, violent shaking and stuttering. What they hold lands a tile away (`throwDistance`). Mobs without stamina, like xenos, are knocked out for 4 seconds instead |
| Struck, synthetic | Also a 5% chance (`rogueSynthChance`) to become a Runaway Synth antagonist, with its role and briefing but no bounty, fax, guns or gear. A reset key undoes it |
| Struck, dead | Revived if a defibrillator could do it now, even through armor, and synthetics too. They burn for 5 seconds, convulse and take the same damage, less if that would kill them again. Whoever stays dead gets the damage, fire and twitching |
| Yautja cloak | Any weather with `CMURainWash` counts as rain |

Nothing under a roof, in an area without weather, or inside a tent is affected
(`CMUWeatherSystem.IsWeatherExposed`).

## Adding a storm to a map

```yaml
- type: CMUWeatherCycle
  minTimeBetweenEvents: 900 # seconds between storms
  weatherEvents:
  - weatherType: CMUWeatherStrataStormLight
    name: Monsoon
    displayName: cmu-weather-name-monsoon
    duration: 300
    lightningChance: 0.09
    fireSmotheringStrength: 4 # 0 none, 1 light rain, 4 heavy rain
```

A storm can also build up and throw lightning:

```yaml
    buildUpWeather: CMUWeatherStrataStormVeryLight # lighter weather it grows out of, and fades back into
    buildUpTime: 35 # seconds, at each end
    strikeChance: 0.025
```

Lightning, acid and damage only happen at full strength, not while the storm builds up or fades.

- A weather siren is wrecked at 100 damage: it hangs loose and stays silent until anyone repairs it with a blowtorch
  (5 seconds, once). At 250 damage it is destroyed for good.
- Snow, sand and ash need `cleansDecals: false`, or they wipe blood trails like rain.
- `warningMode` is `Default` (announcements), `SirenOnly`, `SirenAndAnnouncement` or `None`.
  `SirenOnly` falls back to announcements on maps with no weather sirens.
- Only the ground floor's cycle runs, so change that one. Other floors may hold a copy.
- A new rain prototype needs `CMURainWash`. Give it one of the `CMUWeatherBase...` parents.

## Admin tools

Spawn `Lightning Strike` from the entity menu to strike a spot, indoors too.

`cmuweather` opens the weather panel. `cmuweather <action> <mapId>` does the same from the console:
`status`, `start`, `end`, `roll`, `pause`, `resume`, `set`, `clear`, `siren`, `addcycle`. It replaces `znetwork-weather`.

## Where the code is

Start with the summary in `Shared/Weather/CMUWeatherSystem.cs`. Each part of the system has its own file.

| File | Holds |
|---|---|
| `Shared/Weather/CMUWeatherCycleComponent.cs` | Every setting, with its default |
| `Shared/Weather/CMUWeatherSystem.*.cs` | The cycle, warnings, effects, exposure and admin calls |
| `Shared/Weather/Shared*System.Weather.cs` | What weather may do to campfires, tile fires and acid |
| `Server/Weather/CMURainWashSystem.cs` | Puddle washing |
| `Server/Weather/WeatherHazardSystem.cs` | Damage, radiation and fire from hazard weather |
| `Server/Weather/CMUZLevelWeatherSystem.cs` | Keeps upper and lower floors on the ground's weather |
| `Server/Weather/CMULightningSystem.cs` | Lightning strikes. `CMULightningSystem.Victims.cs` holds what they do to people, `CMULightningStrikeComponent.cs` the settings |
| `Client/Weather/CMULightningBoltSystem.cs` | Draws the bolt |
| `Server/Weather/CMUWeatherPanelEui.cs`, `Client/Weather/CMUWeatherPanel*.cs` | The admin panel |
| `IntegrationTests/Weather/` | Tests: the cycle, lightning, and `EveryMapCycleIsValid`, which checks the cycle in every map file |
