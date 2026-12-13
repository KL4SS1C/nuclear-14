using Content.Shared._NW.HMG.RMC;
using Content.Shared.CombatMode;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.Input;
using Robust.Shared.Timing;

namespace Content.Client._NW.HMG;

public sealed partial class NWHMGAimSystem : EntitySystem
{
    [Dependency] private readonly IPlayerManager _player = default!;
    [Dependency] private readonly IInputManager _input = default!;
    [Dependency] private readonly InputSystem _inputSystem = default!;
    [Dependency] private readonly IEyeManager _eye = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly SharedGunSystem _guns = default!;
    private TimeSpan _nextAim;

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_player.LocalEntity is not {} user ||
            !TryComp<CombatModeComponent>(user, out var combat) || !combat.IsInCombatMode ||
            !_guns.TryGetGun(user, out var gun, out var gunComp) || !HasComp<NWHMGWeaponComponent>(gun))
            return;

        // Use the same bound fire input as GunSystem, including remapped controls.
        var fireKey = gunComp.UseKey ? EngineKeyFunctions.Use : EngineKeyFunctions.UseSecondary;
        if (_inputSystem.CmdStates.GetState(fireKey) != BoundKeyState.Down)
        {
            // A new click should aim immediately, even shortly after the previous click.
            _nextAim = TimeSpan.Zero;
            return;
        }

        if (_timing.CurTime < _nextAim)
            return;

        var target = _eye.PixelToMap(_input.MouseScreenPosition);
        if (target.MapId != Transform(gun).MapID)
            return;

        RaiseNetworkEvent(new NWHMGAimRequest(GetNetEntity(gun), target));
        _nextAim = _timing.CurTime + TimeSpan.FromSeconds(0.05);
    }
}
