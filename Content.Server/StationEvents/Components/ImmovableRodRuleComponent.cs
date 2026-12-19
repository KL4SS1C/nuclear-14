using Content.Server.StationEvents.Events;
using Robust.Shared.Prototypes;
using Content.Shared._NW.Compatibility.Robust298;

namespace Content.Server.StationEvents.Components;

[RegisterComponent, Access(typeof(ImmovableRodRule))]
public sealed partial class ImmovableRodRuleComponent : Component
{
    [DataField("rodPrototype", customTypeSerializer: typeof(PrototypeIdSerializer<EntityPrototype>))]
    public string RodPrototype = "ImmovableRodKeepTilesStill";
}
