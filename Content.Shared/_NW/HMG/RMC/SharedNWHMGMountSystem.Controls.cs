using Content.Shared.Actions;
using Content.Shared.Buckle.Components;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Foldable;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Serialization;

namespace Content.Shared._NW.HMG.RMC;

public abstract partial class SharedNWHMGMountSystem
{
    private void InitializeControls()
    {
        SubscribeLocalEvent<NWHMGMountComponent, ActivateInWorldEvent>(OnOperate,
            before: new[] { typeof(SharedGunSystem) });
        SubscribeLocalEvent<NWHMGMountComponent, GetVerbsEvent<InteractionVerb>>(OnControlVerbs);
        SubscribeLocalEvent<NWHMGMountComponent, NWHMGDismountActionEvent>(OnDismountAction);
        SubscribeLocalEvent<NWHMGMountComponent, NWHMGRepairDoAfterEvent>(OnRepair);
        SubscribeLocalEvent<NWHMGMountComponent, NWHMGUnsecureDoAfterEvent>(OnUnsecure);
    }

    private void OnOperate(Entity<NWHMGMountComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex) return;
        args.Handled = true;
        Operate(ent, args.User);
    }

    private void Operate(Entity<NWHMGMountComponent> ent, EntityUid user)
    {
        if (!TryComp<BuckleComponent>(user, out var buckle)) return;
        if (buckle.BuckledTo == ent.Owner)
        {
            _buckle.TryUnbuckle(user, user, buckle, popup: true);
            return;
        }
        _buckle.TryBuckle(user, user, ent.Owner, buckle, popup: true);
    }

    private void OnDismountAction(Entity<NWHMGMountComponent> ent, ref NWHMGDismountActionEvent args)
    {
        if (ent.Comp.User != args.Performer) return;
        args.Handled = true;
        _buckle.TryUnbuckle(args.Performer, args.Performer, popup: true);
    }

    private void OnControlVerbs(Entity<NWHMGMountComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null) return;
        var user = args.User;
        var owner = ent;
        if (TryComp<FoldableComponent>(ent, out var fold) && fold.IsFolded && !ent.Comp.FixedNest)
        {
            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString("nw-hmg-deploy"),
                Act = () =>
                {
                    if (!CanDeployPopup(owner, user, out _, out _)) return;
                    _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, owner.Comp.AssembleDelay,
                        new NWHMGDeployDoAfterEvent(), owner, owner)
                    { NeedHand = true, BreakOnMove = true, BreakOnHandChange = true });
                }
            });
        }
        else
        {
            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString(ent.Comp.User == user ? "nw-hmg-leave" : "nw-hmg-operate"),
                Act = () => Operate(owner, user)
            });
            if (ent.Comp.MountedEntity != null && ent.Comp.IsWeaponSecured && !ent.Comp.IsWeaponLocked)
                args.Verbs.Add(new InteractionVerb
                {
                    Text = Loc.GetString("nw-hmg-unsecure"),
                    Act = () => _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user,
                        owner.Comp.DisassembleDelay, new NWHMGUnsecureDoAfterEvent(), owner, owner)
                        { NeedHand = true, BreakOnMove = true, BreakOnHandChange = true })
                });
            if (ent.Comp.MountedEntity != null && !ent.Comp.IsWeaponSecured && !ent.Comp.Broken)
                args.Verbs.Add(new InteractionVerb
                {
                    Text = Loc.GetString("nw-hmg-secure"),
                    Act = () => _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user,
                        owner.Comp.AssembleDelay, new NWHMGSecureDoAfterEvent(), owner, owner)
                        { NeedHand = true, BreakOnMove = true, BreakOnHandChange = true })
                });
        }
    }

    private void OnUnsecure(Entity<NWHMGMountComponent> ent, ref NWHMGUnsecureDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || ent.Comp.IsWeaponLocked || ent.Comp.MountedEntity == null) return;
        args.Handled = true;
        _buckle.StrapSetEnabled(ent, false);
        ent.Comp.IsWeaponSecured = false;
        Dirty(ent);
        UpdateAppearance(ent);
    }

    private void OnRepair(Entity<NWHMGMountComponent> ent, ref NWHMGRepairDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || !_net.IsServer || !TryComp<DamageableComponent>(ent, out var damage)) return;
        args.Handled = true;
        var total = damage.TotalDamage.Float();
        if (total > 0)
            _damage.TryChangeDamage(ent, damage.Damage * (-Math.Min(40f, total) / total), ignoreResistances: true);
        ent.Comp.Broken = false;
        Dirty(ent);
        UpdateAppearance(ent);
    }
}

public sealed partial class NWHMGDismountActionEvent : InstantActionEvent;

[Serializable, NetSerializable]
public sealed partial class NWHMGRepairDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class NWHMGUnsecureDoAfterEvent : SimpleDoAfterEvent;
