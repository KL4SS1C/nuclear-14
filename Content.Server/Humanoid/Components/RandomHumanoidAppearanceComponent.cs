using Content.Shared.Humanoid.Prototypes;
using Content.Shared._NW.Compatibility.Robust298.Set;

namespace Content.Server.CharacterAppearance.Components;

[RegisterComponent]
public sealed partial class RandomHumanoidAppearanceComponent : Component
{
    [DataField("randomizeName")] public bool RandomizeName = true;
}
