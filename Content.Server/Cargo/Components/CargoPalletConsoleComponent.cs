using Content.Server.Cargo.Systems;
using Content.Shared.Stacks;
using Content.Shared._NW.Compatibility.Robust298;

namespace Content.Server.Cargo.Components;

[RegisterComponent]
[Access(typeof(CargoSystem))]
public sealed partial class CargoPalletConsoleComponent : Component
{
    [ViewVariables(VVAccess.ReadWrite), DataField("cashType", customTypeSerializer: typeof(PrototypeIdSerializer<StackPrototype>))]
    public string CashType = "Caps";
}
