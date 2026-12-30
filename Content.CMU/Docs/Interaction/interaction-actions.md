# CMU14 right-click interaction actions

Port of the SpaceFront/Wega interaction action system, added on 2026-12-31.
Source reference: `vaciliykotov-sketch/space-front-erp-marines` commit
`55bfc1a4cc6c3c5d4b4d2c2f608ce5bb7d9c535a` (Wega `_Wega` interaction code
and audio). The underlying Wega implementation is licensed under GPL-3.0; a
copy of the license is included at
`Content.CMU/Resources/Audio/CMU14/Interaction/LICENSE-Wega.txt`.

## Behavior

Humanoids expose an additional verb category, `交互` / `Interactions` / `Взаимодействия`, in the right-click menu. The seven actions are:

- Spank (拍打)
- Slap (耳光)
- Kiss (亲吻)
- Knock Down (推倒)
- Pat (轻抚)
- Twist Arm (扭臂)
- Cauterize with a cigarette (烟头烫)

The original conditions and effects were preserved, with these CMU14 adaptations:

- Stamina damage falls back to `RMCStamina` because CMU14 humanoids do not use the base `Stamina` component.
- The `WeaknessGen` whitelist condition from SpaceFront is omitted because that component does not exist in CMU14.
- Action prototypes are defined flat rather than with prototype inheritance. CMU14's current serializer triggers a Debug assertion when composing parent/child action condition lists.
- The component is deliberately not networked; verbs and cooldown state are server-authoritative and delivered through the normal server verb request path.

Only the right-click interaction actions were ported. SpaceFront's ERP toys and NSFW preference page were not imported. The component is on `MobHuman` and `RMCBaseMobSpeciesOrganic` (covering `CMMobHuman`); other mobs such as xenonids do not currently receive the verb category.

## Files

- Code: `Content.CMU/Shared/InteractionActions/`
- Action prototypes: `Content.CMU/Resources/Prototypes/CMU14/Interaction/`
- Localization: `Content.CMU/Resources/Locale/{en-US,zh-CN,ru-RU}/CMU14/Interaction/`
- Sound assets and provenance: `Content.CMU/Resources/Audio/CMU14/Interaction/`
- Integration test: `Content.CMU/IntegrationTests/Interaction/CMUInteractionActionsTest.cs`

The humanoid component attachments are marked with `# CMU14` in:

- `Resources/Prototypes/Body/Species/human.yml`
- `Resources/Prototypes/_RMC14/Entities/Mobs/Species/base.yml`

## Verification

Using the local .NET 10 SDK and NuGet cache:

```powershell
dotnet build Content.Server\Content.Server.csproj --configuration Tools
dotnet build Content.Client\Content.Client.csproj --configuration Tools
dotnet test Content.IntegrationTests\Content.IntegrationTests.csproj --configuration Debug --filter 'FullyQualifiedName~CMUInteractionActionsTest'
```

The integration test verifies that `CMMobHuman` has the interaction component, that the category contains exactly the seven expected verbs, and that executing Pat starts its cooldown.

Integration tests use the `Debug` configuration and overwrite the same `bin\Content.Server` and `bin\Content.Client` outputs as the Tools build. Re-run the two Tools builds after running tests before starting the production server.
