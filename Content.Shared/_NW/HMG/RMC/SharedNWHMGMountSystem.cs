using Content.Shared.Maps;
using System.Diagnostics.CodeAnalysis;
using Content.Shared._Misfits.Scope;
using Content.Shared._NW.HMG.RMC;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.CombatMode;
using Content.Shared.Construction.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Coordinates;
using Content.Shared.Damage;
using Content.Shared.Destructible;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Foldable;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Prototypes;
using Content.Shared.Tools.Systems;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Whitelist;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Shared._NW.HMG.RMC;

public abstract partial class SharedNWHMGMountSystem : EntitySystem
{

    [Dependency] private readonly ActionBlockerSystem _actionBlockerSystem = default!;
    [Dependency] private readonly SharedActionsSystem _actions = default!;
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly SharedBuckleSystem _buckle = default!;
    [Dependency] private readonly CollisionWakeSystem _collisionWake = default!;
    [Dependency] private readonly IComponentFactory _componentFactory = default!;
    [Dependency] private readonly SharedContainerSystem _container = default!;
    [Dependency] private readonly SharedCombatModeSystem _combatMode = default!;
    [Dependency] private readonly DamageableSystem _damage = default!;
    [Dependency] private readonly SharedDoAfterSystem _doAfter = default!;
    [Dependency] private readonly FixtureSystem _fixture = default!;
    [Dependency] private readonly FoldableSystem _foldable = default!;
    [Dependency] private readonly SharedGunSystem _gun = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedItemSystem _item = default!;
    [Dependency] private readonly SharedMapSystem _mapSystem = default!;
    [Dependency] private readonly MetaDataSystem _metaData = default!;
    [Dependency] private readonly INetManager _net = default!;
    [Dependency] private readonly SharedPhysicsSystem _physics = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedScopeSystem _scope = default!;
    [Dependency] private readonly ItemSlotsSystem _slots = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SharedToolSystem _tool = default!;
    [Dependency] private readonly EntityWhitelistSystem _whitelist = default!;

    private const string AmmoExamineColor = "yellow";
    private const string FireRateExamineColor = "yellow";
    private const string ModeExamineColor = "cyan";
    private const string ToolExamineColor = "cyan";
    private const string MagazineKey = "gun_magazine";

    public override void Initialize()
    {
        base.Initialize();
        InitializeControls();
        SubscribeLocalEvent<NWHMGMountComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<NWHMGMountComponent, FoldAttemptEvent>(OnFoldAttempt);
        SubscribeLocalEvent<NWHMGMountComponent, AnchorAttemptEvent>(OnAnchorAttempt);
        SubscribeLocalEvent<NWHMGMountComponent, UnanchorAttemptEvent>(OnUnanchorAttempt);
        SubscribeLocalEvent<NWHMGMountComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<NWHMGMountComponent, StrapAttemptEvent>(OnStrapAttempt);
        SubscribeLocalEvent<NWHMGMountComponent, StrappedEvent>(OnStrapped);
        SubscribeLocalEvent<NWHMGMountComponent, UnstrappedEvent>(OnUnStrapped);
        SubscribeLocalEvent<NWHMGMountComponent, ExaminedEvent>(OnExamine);
        SubscribeLocalEvent<NWHMGMountComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<NWHMGMountComponent, GetVerbsEvent<AlternativeVerb>>(OnAltVerb);
        SubscribeLocalEvent<NWHMGMountComponent, BreakageEventArgs>(OnBreak);
        SubscribeLocalEvent<NWHMGMountComponent, BeforeDamageChangedEvent>(OnDamageModified);
        SubscribeLocalEvent<NWHMGMountComponent, InteractHandEvent>(OnInteractHand, before: new[] { typeof(SharedBuckleSystem) });

        // Relayed events
        SubscribeLocalEvent<NWHMGMountComponent, NWHMGRelayedEvent<NWHMGOverheatedEvent>>(OnWeaponOverheated);
        SubscribeLocalEvent<NWHMGMountComponent, NWHMGRelayedEvent<NWHMGHeatGainedEvent>>(OnWeaponHeatGained);

        // Mount Assembly/Disassembly
        SubscribeLocalEvent<NWHMGMountComponent, NWHMGAttachDoAfterEvent>(OnAttachToMount);
        SubscribeLocalEvent<NWHMGMountComponent, NWHMGSecureDoAfterEvent>(OnSecureToMount);
        SubscribeLocalEvent<NWHMGMountComponent, NWHMGDetachDoAfterEvent>(OnDetachFromMount);
        SubscribeLocalEvent<NWHMGMountComponent, NWHMGDeployDoAfterEvent>(OnMountDeploy);
        SubscribeLocalEvent<NWHMGMountComponent, NWHMGUndeployDoAfterEvent>(OnMountUndeploy);
    }

    private void OnMapInit(Entity<NWHMGMountComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.FixedWeaponPrototype == null)
            return;

        var container = _container.EnsureContainer<ContainerSlot>(ent, ent.Comp.WeaponSlotId);
        container.OccludesLight = false;

        if (container.ContainedEntities.Count > 0)
            return;

        var weapon = SpawnInContainerOrDrop(ent.Comp.FixedWeaponPrototype, ent, ent.Comp.WeaponSlotId);
        ent.Comp.MountedEntity = weapon;
        DirtyField(ent.Owner, ent.Comp, nameof(NWHMGMountComponent.MountedEntity));

        if (!TryComp(weapon, out NWHMGWeaponComponent? mountedWeapon))
            return;

        mountedWeapon.MountedTo = GetNetEntity(ent.Owner);
        Dirty(weapon, mountedWeapon);
    }

    private void OnInteractUsing(Entity<NWHMGMountComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled) return;
        if (_tool.HasQuality(args.Used, "Welding") && TryComp<DamageableComponent>(ent, out var damage) && damage.TotalDamage > 0)
        {
            args.Handled = _tool.UseTool(args.Used, args.User, ent, 8f, new[] { "Welding" }, new NWHMGRepairDoAfterEvent(), fuel: 1f);
            return;
        }
        // Reload the weapon that is attached to the mount
        if (ent.Comp.MountedEntity != null &&
            _slots.TryGetSlot(ent.Comp.MountedEntity.Value, MagazineKey, out var itemSlot) &&
            TryComp(args.Used, out BallisticAmmoProviderComponent? ballistic))
        {
            if (!TryComp(args.User, out HandsComponent? hands) ||
                !_slots.CanInsert(ent.Comp.MountedEntity.Value, args.Used, args.User, itemSlot, true) ||
                !_hands.TryDrop(args.User, args.Used))
                return;

            if (itemSlot.Item != null && !_slots.TryEjectToHands(ent.Comp.MountedEntity.Value, itemSlot, args.User))
            {
                _hands.TryPickupAnyHand(args.User, args.Used);
                return;
            }

            if (!_slots.TryInsert(ent.Comp.MountedEntity.Value, MagazineKey, args.Used, args.User, null, true))
            {
                _hands.TryPickupAnyHand(args.User, args.Used);
                return;
            }

            var ammoSpriteKey = NWHMGMountVisuals.MountedAmmo;
            if (TryComp(ent, out FoldableComponent? foldableComp) && foldableComp.IsFolded)
                ammoSpriteKey = NWHMGMountVisuals.FoldedAmmo;

            var ammo = new GetAmmoCountEvent();
            RaiseLocalEvent(args.Used, ref ammo);
            _appearance.SetData(ent, ammoSpriteKey, ammo.Count > 0);
            args.Handled = true;
            return;
        }

        if (ent.Comp.IsWeaponLocked || TryComp(ent, out FoldableComponent? foldable) && foldable.IsFolded)
            return;

        // Attach equipment to the mount
        if (HasComp<NWHMGWeaponComponent>(args.Used) && Transform(ent).Anchored && ent.Comp.MountedEntity == null)
        {
            args.Handled = TryAttachToMount(ent, args.User, args.Used);
            return;
        }

        // Rotate the mount.
        if (_tool.HasQuality(args.Used, ent.Comp.RotationTool))
            RotateMount(ent, args.User);

        // Detach equipment from the mount.
        else if (_tool.HasQuality(args.Used, ent.Comp.DismantlingTool) &&
                 _container.TryGetContainer(ent, ent.Comp.WeaponSlotId, out var container) &&
                 container.ContainedEntities.Count > 0 &&
                 !ent.Comp.IsWeaponSecured)
        {
            TryDetachFromMount(ent, args.User, args.Used);
        }
    }

    private void OnUseInHand(Entity<NWHMGMountComponent> ent, ref UseInHandEvent args)
    {
        args.Handled = true;

        if (!CanDeployPopup(ent, args.User, out _, out _))
            return;

        var doAfterArgs = new DoAfterArgs(EntityManager,
            args.User,
            ent.Comp.AssembleDelay,
            new NWHMGDeployDoAfterEvent(),
            ent,
            ent,
            args.User)
        {
            NeedHand = true,
            BreakOnMove = true,
            BreakOnHandChange = true,
        };

        _doAfter.TryStartDoAfter(new DoAfterArgs(doAfterArgs));
    }

    private void OnFoldAttempt(Entity<NWHMGMountComponent> ent, ref FoldAttemptEvent args)
    {
        // All deployment/packing runs through the cancellable DoAfter workflow.
        args.Cancelled = true;
    }

    private void OnAnchorAttempt(Entity<NWHMGMountComponent> ent, ref AnchorAttemptEvent args)
    {
        if (TryComp(ent, out FoldableComponent? foldable) && foldable.IsFolded)
        {
            args.Cancel();
        }
    }

    private void OnUnanchorAttempt(Entity<NWHMGMountComponent> ent, ref UnanchorAttemptEvent args)
    {
        if (TryComp(ent, out FoldableComponent? foldable) && foldable.IsFolded)
        {
            args.Cancel();
            return;
        }

        var delay = ent.Comp.DisassembleDelay;


        if (ent.Comp.MountedEntity != null)
        {
            args.Cancel();
            if (!ent.Comp.IsWeaponSecured)
            {
                var doAfterArgs = new DoAfterArgs(EntityManager,
                    args.User,
                    delay,
                    new NWHMGSecureDoAfterEvent(),
                    ent,
                    ent,
                    args.Tool)
                {
                    NeedHand = true,
                    BreakOnMove = true,
                    BreakOnHandChange = true,
                };

                _doAfter.TryStartDoAfter(new DoAfterArgs(doAfterArgs));
                return;
            }

            if (foldable == null)
                return;

            TryUndeployMount(ent, args.User, args.Tool);
        }
    }

    private void OnAttachToMount(Entity<NWHMGMountComponent>ent, ref NWHMGAttachDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;
        args.Handled = true;

        if (!TryComp(args.Used, out NWHMGWeaponComponent? weapon) || args.Used == null)
            return;

        if (!CanAssembleMount(ent, args.User) || !Transform(ent).Anchored || ent.Comp.Broken ||
            ent.Comp.IsWeaponLocked || !IsViableWeapon(args.Used.Value, ent) ||
            TryComp<FoldableComponent>(ent, out var fold) && fold.IsFolded)
            return;

        var container = _container.EnsureContainer<ContainerSlot>(ent, ent.Comp.WeaponSlotId);
        container.OccludesLight = false;
        if (container.ContainedEntities.Count > 0)
            return;

        if (!_container.Insert(args.Used.Value, container))
            return;

        weapon.MountedTo = GetNetEntity(ent);
        Dirty(args.Used.Value, weapon);

        var fixture = ent.Comp.DeployFixture is { } fixtureId && TryComp(ent, out FixturesComponent? fixtures)
            ? _fixture.GetFixtureOrNull(ent, fixtureId, fixtures)
            : null;

        if (fixture != null)
            _physics.SetHard(ent, fixture, true);

        ent.Comp.MountedEntity = args.Used;
        _collisionWake.SetEnabled(ent, false);
        _item.SetSize(ent, ent.Comp.MountedWeaponSize);

        DirtyField(ent.Owner, ent.Comp, nameof(NWHMGMountComponent.MountedEntity));

        UpdateAppearance(ent);
        _audio.PlayPredicted(ent.Comp.RotateSound, ent, args.User);
    }

    private void OnSecureToMount(Entity<NWHMGMountComponent>ent, ref NWHMGSecureDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;
        args.Handled = true;

        if (ent.Comp.MountedEntity == null || ent.Comp.Broken || !Transform(ent).Anchored ||
            TryComp<FoldableComponent>(ent, out var fold) && fold.IsFolded) return;

        ent.Comp.IsWeaponSecured = true;
        DirtyField(ent.Owner, ent.Comp, nameof(NWHMGMountComponent.IsWeaponSecured));

        _buckle.StrapSetEnabled(ent, true);

        if (TryComp(ent.Comp.MountedEntity, out MetaDataComponent? mountedMeta) && mountedMeta.EntityPrototype != null)
        {
            _metaData.SetEntityName(ent, mountedMeta.EntityName);

        }

        _audio.PlayPredicted(ent.Comp.SecureSound, ent, args.User);
    }

    private void OnDetachFromMount(Entity<NWHMGMountComponent>ent, ref NWHMGDetachDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;
        args.Handled = true;

        if (ent.Comp.IsWeaponLocked || ent.Comp.IsWeaponSecured ||
            !_container.TryGetContainer(ent, ent.Comp.WeaponSlotId, out var container))
            return;

        _container.EmptyContainer(container);
        if (TryComp(ent.Comp.MountedEntity, out NWHMGWeaponComponent? mountableWeapon))
        {
            mountableWeapon.MountedTo = null;
            Dirty(ent.Comp.MountedEntity.Value, mountableWeapon);
        }

        if (TryComp(ent.Comp.MountedEntity, out MetaDataComponent? mountedMeta) && mountedMeta.EntityPrototype != null)
        {


        }

        var fixture = ent.Comp.DeployFixture is { } fixtureId && TryComp(ent, out FixturesComponent? fixtures)
            ? _fixture.GetFixtureOrNull(ent, fixtureId, fixtures)
            : null;

        if (fixture != null)
            _physics.SetHard(ent, fixture, false);

        ent.Comp.MountedEntity = null;
        _buckle.StrapSetEnabled(ent, false);
        _collisionWake.SetEnabled(ent, true);
        _item.SetSize(ent, ent.Comp.MountSize);

        DirtyField(ent.Owner, ent.Comp, nameof(NWHMGMountComponent.MountedEntity));

        UpdateAppearance(ent);
        _audio.PlayPredicted(ent.Comp.DetachSound, ent, args.User);
    }

    private void OnMountDeploy(Entity<NWHMGMountComponent>ent, ref NWHMGDeployDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;
        args.Handled = true;

        if (!CanDeployPopup(ent, args.User, out var coordinates, out var rotation))
            return;

        if (_hands.IsHolding(args.User, ent) && !_hands.TryDrop(args.User, ent)) return;
        if (TryComp(ent, out FoldableComponent? foldable))
            _foldable.SetFolded(ent, foldable, false);

        var fixture = ent.Comp.DeployFixture is { } fixtureId && TryComp(ent, out FixturesComponent? fixtures)
            ? _fixture.GetFixtureOrNull(ent, fixtureId, fixtures)
            : null;

        if (fixture != null)
            _physics.SetHard(ent, fixture, true);

        var xform = Transform(ent);
        _transform.SetCoordinates(ent, xform, coordinates, rotation);
        if (!_transform.AnchorEntity(ent, xform))
        {
            if (foldable != null) _foldable.SetFolded(ent, foldable, true);
            if (fixture != null) _physics.SetHard(ent, fixture, false);
            _buckle.StrapSetEnabled(ent, false);
            _hands.TryPickupAnyHand(args.User, ent);
            return;
        }
        ent.Comp.IsWeaponSecured = ent.Comp.MountedEntity != null;
        Dirty(ent);
        _buckle.StrapSetEnabled(ent, ent.Comp.IsWeaponSecured);
        _collisionWake.SetEnabled(ent, false);

        if (ent.Comp.MountOnDeploy && ent.Comp.MountedEntity != null)
        {
            var ammoCountEvent = new GetAmmoCountEvent();
            RaiseLocalEvent(ent.Comp.MountedEntity.Value, ref ammoCountEvent);
            if (ammoCountEvent.Count > 0)
            {
                if (!HasHandsFreePopup(args.User, ent))
                    return;

                _buckle.TryBuckle(args.User, args.User, ent, popup: false);
            }
        }


        UpdateAppearance(ent);
        _audio.PlayPredicted(ent.Comp.DeploySound, ent, args.User);
    }

    private void OnMountUndeploy(Entity<NWHMGMountComponent>ent, ref NWHMGUndeployDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;
        args.Handled = true;

        if (!TryComp(ent, out FoldableComponent? foldable))
            return;

        UndeployMount(ent, args.User, foldable);
    }

    public void UndeployMount(Entity<NWHMGMountComponent> ent, EntityUid? user = null, FoldableComponent? foldable = null)
    {
        if (!Resolve(ent, ref foldable, false))
            return;

        ent.Comp.IsWeaponSecured = false;
        DirtyField(ent.Owner, ent.Comp, nameof(NWHMGMountComponent.IsWeaponSecured));

        _transform.Unanchor(ent);

        var fixture = ent.Comp.DeployFixture is { } fixtureId && TryComp(ent, out FixturesComponent? fixtures)
            ? _fixture.GetFixtureOrNull(ent, fixtureId, fixtures)
            : null;

        if (fixture != null)
            _physics.SetHard(ent, fixture, false);

        _foldable.SetFolded(ent, foldable, true);
        _buckle.StrapSetEnabled(ent, false);
        _collisionWake.SetEnabled(ent, true);

        if (TryComp(user, out HandsComponent? hands))
            _hands.TryPickupAnyHand(user.Value, ent, handsComp: hands);


        UpdateAppearance(ent);
        _audio.PlayPredicted(ent.Comp.UndeploySound, ent, user);
    }

    private bool CanDeployPopup(Entity<NWHMGMountComponent> ent, EntityUid user, out EntityCoordinates coordinates, out Angle rotation)
    {
        var mover = _transform.GetMoverCoordinateRotation(user, Transform(user));
        rotation = mover.worldRot.GetCardinalDir().ToAngle();
        coordinates = mover.Coords.Offset(rotation.GetCardinalDir().ToVec());
        if (ent.Comp.Broken || ent.Comp.FixedNest || Transform(ent).Anchored)
            return false;
        if (!coordinates.TryGetTileRef(out var tile, EntityManager, _mapSystem) || tile.Value.Tile.IsEmpty ||
            IsBlocked(coordinates, CollisionGroup.Impassable))
        {
            _popup.PopupClient(Loc.GetString("nw-hmg-clear-ground"), user, user);
            return false;
        }
        var grid = _transform.GetGrid((user, Transform(user)));
        if (TryComp(grid, out MapGridComponent? mapGrid) &&
            HasWeaponMountNearbyPopup((grid.Value, mapGrid), coordinates, ent.Owner,
                Math.Max(1, ent.Comp.MountExclusionAreaSize), user))
            return false;
        return true;
    }

    public bool IsBlocked(EntityCoordinates coordinates, CollisionGroup group)
    {
        return !coordinates.TryGetTileRef(out var tile, EntityManager, _mapSystem) || tile.Value.Tile.IsEmpty ||
            EntityManager.System<TurfSystem>().IsTileBlocked(tile.Value, group);
    }


    private void OnInteractHand(Entity<NWHMGMountComponent> ent, ref InteractHandEvent args)
    {
        if (_combatMode.IsInCombatMode(args.User) && TryComp(ent, out FoldableComponent? foldable) && !foldable.IsFolded)
            args.Handled = true;


    }

    private void OnStrapAttempt(Entity<NWHMGMountComponent> ent, ref StrapAttemptEvent args)
    {
        if (ent.Comp.Broken || ent.Comp.MountedEntity == null || !ent.Comp.IsWeaponSecured ||
            !Transform(ent).Anchored || TryComp<FoldableComponent>(ent, out var folded) && folded.IsFolded || args.User != args.Buckle ||
            !HasHandsFreePopup(args.Buckle, ent, args.Popup))
        {
            args.Cancelled = true;
            return;
        }
        var relative = _transform.GetWorldPosition(args.Buckle) - _transform.GetWorldPosition(ent);
        var forward = _transform.GetWorldRotation(ent).ToWorldVec();
        if (relative.LengthSquared() > ent.Comp.MountableDistance * ent.Comp.MountableDistance ||
            System.Numerics.Vector2.Dot(relative, forward) > 0.05f)
        {
            if (args.Popup) _popup.PopupClient(Loc.GetString("nw-hmg-stand-behind"), args.Buckle, args.Buckle);
            args.Cancelled = true;
        }
    }


    private void OnStrapped(Entity<NWHMGMountComponent> ent, ref StrappedEvent args)
    {
        ent.Comp.User = args.Buckle;
        DirtyField(ent.Owner, ent.Comp, nameof(NWHMGMountComponent.User));

        if (ent.Comp.MountedEntity is not { } weapon)
            return;



        if (TryComp(weapon, out ScopeComponent? scope))
        {
            _scope.StartScoping((weapon, scope), args.Buckle);
        }

        _actions.AddAction(args.Buckle, ref ent.Comp.DismountActionEntity, ent.Comp.DismountAction, ent);

    }

    private void OnUnStrapped(Entity<NWHMGMountComponent> ent, ref UnstrappedEvent args)
    {
        ent.Comp.User = null;
        DirtyField(ent.Owner, ent.Comp, nameof(NWHMGMountComponent.User));


        if (TryComp(ent.Comp.MountedEntity, out ScopeComponent? scope))
        {
            _scope.Unscope((ent.Comp.MountedEntity.Value, scope));
        }

        _actions.RemoveAction(ent.Comp.DismountActionEntity);
    }

    private void OnExamine(Entity<NWHMGMountComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        // Weapon stats
        if (TryComp(ent.Comp.MountedEntity, out GunComponent? gunComponent))
        {
            if (TryGetWeaponAmmo(ent, out var ammoCount, out _))
            {
                args.PushMarkup(Loc.GetString("gun-magazine-examine", ("color", AmmoExamineColor), ("count", ammoCount)));
                args.PushMarkup(Loc.GetString("gun-selected-mode-examine", ("color", ModeExamineColor),
                    ("mode",Loc.GetString($"gun-{Enum.GetName(typeof(SelectiveFire), gunComponent.SelectedMode)}"))), priority: 4);
                args.PushMarkup(Loc.GetString("gun-fire-rate-examine", ("color", FireRateExamineColor),
                    ("fireRate", $"{gunComponent.FireRateModified:0.0}")), priority: 3);
            }
        }

        // Broken information
        if (ent.Comp.Broken)
            args.PushMarkup(Loc.GetString("emplacement-mount-broken-examine"), priority: 0);

        if (ent.Comp.IsWeaponLocked)
            return;

        // Assembly/Dismantle instructions
        using (args.PushGroup(nameof(NWHMGMountComponent)))
        {
            string? message = null;
            if (!Transform(ent).Anchored && !_foldable.IsFolded(ent))
                message = "emplacement-mount-unanchored-examine";
            else if (ent.Comp.MountedEntity == null && Transform(ent).Anchored)
                message = "emplacement-mount-anchored-examine";
            else if (!ent.Comp.IsWeaponSecured && ent.Comp.MountedEntity != null && !_foldable.IsFolded(ent))
                message = "emplacement-mount-weapon-unsecured-examine";
            else if (ent.Comp.IsWeaponSecured && Transform(ent).Anchored)
                message = "emplacement-mount-weapon-secured-examine";

            if (message != null)
                args.PushMarkup(Loc.GetString(message, ("color", ToolExamineColor)), priority: 1);
        }
    }

    private void OnAltVerb(EntityUid uid, NWHMGMountComponent component, GetVerbsEvent<AlternativeVerb> args)
    {
        TryComp(component.MountedEntity, out GunComponent? gun);

        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract || args.Hands == null)
            return;





        // Add the fire mode change verb
        if (gun != null && gun.SelectedMode != gun.AvailableModes)
        {
            AlternativeVerb verb = new()
            {
                Act = () => _gun.CycleFire(component.MountedEntity!.Value, gun, args.User),
                Text = Loc.GetString("nw-hmg-cycle-mode"),
                Icon = new SpriteSpecifier.Texture(new("/Textures/Interface/VerbIcons/fold.svg.192dpi.png")),
                Priority = 3,
            };

            args.Verbs.Add(verb);
        }

        // Add the Undeploy verb
        if (!component.FixedNest && TryComp(uid, out FoldableComponent? foldable) && !foldable.IsFolded)
        {
            AlternativeVerb dismantleVerb = new()
            {
                Act = () => TryUndeployMount((uid, component), args.User),
                Text = Loc.GetString("emplacement-mount-undeploy"),
                Icon = new SpriteSpecifier.Texture(new ("/Textures/Interface/VerbIcons/fold.svg.192dpi.png")),
                Priority = 3,
            };
            args.Verbs.Add(dismantleVerb);
        }

        // Add the ammo eject verb
        if (TryComp(component.MountedEntity, out ItemSlotsComponent? itemSlots))
        {
            foreach (var slot in itemSlots.Slots.Values)
            {
                if (slot.EjectOnInteract || slot.DisableEject)
                    continue;

                if (!_slots.CanEject(component.MountedEntity!.Value, args.User, slot))
                    continue;

                if (!_actionBlockerSystem.CanPickup(args.User, slot.Item!.Value))
                    continue;

                var verbSubject = slot.Name != string.Empty
                    ? Loc.GetString(slot.Name)
                    : Comp<MetaDataComponent>(slot.Item.Value).EntityName;

                AlternativeVerb verb = new()
                {
                    IconEntity = GetNetEntity(slot.Item),
                    Act = () => EjectMagazine(component.MountedEntity.Value, slot, args.User, uid)
                };

                if (slot.EjectVerbText == null)
                {
                    verb.Text = verbSubject;
                    verb.Category = VerbCategory.Eject;
                }
                else
                {
                    verb.Text = Loc.GetString(slot.EjectVerbText);
                }

                verb.Priority = 3;
                args.Verbs.Add(verb);
            }
        }
    }



    /// <summary>
    ///     Check if a weapon mount is anchored near the given coordinates.
    /// </summary>
    /// <param name="grid">The map grid being checked.</param>
    /// <param name="coordinates">The coordinates used as the center</param>
    /// <param name="range">The radius of the search area</param>
    /// <param name="checking">The <see cref="EntityPrototype"/> requiring the check</param>
    /// <param name="user">The entity performing the search</param>
    /// <returns>True if an anchored entity with a <see cref="NWHMGMountComponent"/> within the specified range</returns>
    public bool HasWeaponMountNearbyPopup(Entity<MapGridComponent> grid, EntityCoordinates coordinates, EntityPrototype? checking = null, float range = 1.5f, EntityUid? user = null)
    {
        var hasNearbyMounts = TryGetNearbyMounts(grid, coordinates, out var mounts, range);

        if (checking == null)
            return hasNearbyMounts;

        hasNearbyMounts = false;

        if (checking.TryGetComponent(out NWHMGMountComponent? mountComp, _componentFactory))
        {
            foreach (var mount in mounts)
            {
                if (TryComp(mount, out MetaDataComponent? metaData) &&
                    metaData.EntityPrototype == checking &&
                    mountComp.MountExclusionAreaSize > 0)
                {
                    hasNearbyMounts = true;
                }
            }
        }

        if (hasNearbyMounts && user != null && _net.IsServer)
        {
            var msg = Loc.GetString("emplacement-mount-too-close", ("mount", mounts[0]));
            _popup.PopupEntity(msg, user.Value, user.Value, PopupType.SmallCaution );
        }

        return hasNearbyMounts;
    }

    /// <summary>
    ///     Check if a weapon mount is anchored near the given coordinates.
    /// </summary>
    /// <param name="grid">The map grid being checked.</param>
    /// <param name="user">The entity performing the search</param>
    /// <param name="coordinates">The coordinates used as the center</param>
    /// <param name="range">The radius of the search area</param>
    /// <param name="checking">The EntityUid of the entity requiring the check</param>
    /// <returns>True if an anchored entity with a <see cref="NWHMGMountComponent"/> within the specified range</returns>
    public bool HasWeaponMountNearbyPopup(Entity<MapGridComponent> grid, EntityCoordinates coordinates, EntityUid checking, float range = 1.5f, EntityUid? user = null)
    {
        if (!TryComp(checking, out MetaDataComponent? metaData) || metaData.EntityPrototype is not { } prototype)
            return false;

        return HasWeaponMountNearbyPopup(grid, coordinates, prototype, range, user);
    }

    private bool TryGetNearbyMounts(Entity<MapGridComponent> grid, EntityCoordinates coordinates, out List<Entity<NWHMGMountComponent>> mounts, float range = 1.5f)
    {
        mounts = new List<Entity<NWHMGMountComponent>>();
        var position = _mapSystem.LocalToTile(grid, grid, coordinates);
        var checkArea = new Box2(position.X - range + 1, position.Y - range + 1, position.X + range, position.Y + range);
        var enumerable = _mapSystem.GetLocalAnchoredEntities(grid, grid, checkArea);

        foreach (var anchored in enumerable)
        {
            if (!TryComp(anchored, out NWHMGMountComponent? mount) || mount.MountedEntity == null)
                continue;

            mounts.Add((anchored, mount));
        }

        return mounts.Count > 0;
    }

    /// <summary>
    ///     Checks if the mount can be assembled at its current location.
    /// </summary>
    /// <param name="ent">The mount being assembled</param>
    /// <param name="user">The entity attempting to assemble the mount.</param>
    /// <returns>True if the mount can be assembled</returns>
    private bool CanAssembleMount(Entity<NWHMGMountComponent> ent, EntityUid user)
    {
        if (ent.Comp.MountExclusionAreaSize == 0)
            return true;

        var grid = _transform.GetGrid((ent, Transform(ent)));
        if (!TryComp(grid, out MapGridComponent? mapGrid))
            return true;

        if (HasWeaponMountNearbyPopup((grid.Value, mapGrid), _transform.GetMoverCoordinates(ent), ent.Owner, ent.Comp.MountExclusionAreaSize, user))
            return false;

        return true;
    }

    /// <summary>
    ///     Rotate the mount.
    /// </summary>
    /// <param name="ent">The entity being rotated</param>
    /// <param name="user">The entity rotating the mount</param>
    /// <param name="rotationDegrees">The rotation of the mount in degrees</param>
    public void RotateMount(Entity<NWHMGMountComponent> ent, EntityUid? user, int rotationDegrees = 90)
    {
        _transform.SetWorldRotation(ent, _transform.GetWorldRotation(ent) + Angle.FromDegrees(rotationDegrees));
        _audio.PlayPredicted(ent.Comp.RotateSound, ent, user);

        if (ent.Comp.User == null || !TryComp(ent.Comp.MountedEntity, out ScopeComponent? scope))
            return;

        _scope.StartScoping((ent.Comp.MountedEntity.Value, scope), ent.Comp.User.Value);
    }

    /// <summary>
    ///     Try to start a DoAfter that will attach an entity to the mount if it succeeds.
    /// </summary>
    /// <param name="ent">The mount the entity is being attached to</param>
    /// <param name="user">The entity that tried to attach</param>
    /// <param name="used">The entity being attached</param>
    /// <returns></returns>
    private bool TryAttachToMount(Entity<NWHMGMountComponent> ent, EntityUid user, EntityUid used)
    {
        if (!CanAssembleMount(ent, user))
            return false;

        if (!IsViableWeapon(used, ent))
            return false;

        var doAfterArgs = new DoAfterArgs(EntityManager,
            user,
            ent.Comp.AssembleDelay,
            new NWHMGAttachDoAfterEvent(),
            ent,
            ent,
            used)
        {
            NeedHand = true,
            BreakOnMove = true,
            BreakOnHandChange = true,
        };

        _doAfter.TryStartDoAfter(new DoAfterArgs(doAfterArgs));
        return true;
    }

    /// <summary>
    ///     Try to start a DoAfter that removes the attached entity from the mount.
    /// </summary>
    /// <param name="ent">The mount that is being detached from</param>
    /// <param name="user">The entity that tried to detach</param>
    /// <param name="used">The entity being used to detach</param>
    /// <returns></returns>
    private bool TryDetachFromMount(Entity<NWHMGMountComponent> ent, EntityUid user, EntityUid? used = null)
    {
        var doAfterArgs = new DoAfterArgs(EntityManager,
            user,
            ent.Comp.DisassembleDelay,
            new NWHMGDetachDoAfterEvent(),
            ent,
            ent,
            used)
        {
            NeedHand = true,
            BreakOnMove = true,
            BreakOnHandChange = true,
        };

        _doAfter.TryStartDoAfter(new DoAfterArgs(doAfterArgs));
        return true;
    }

    private bool TryUndeployMount(Entity<NWHMGMountComponent> ent, EntityUid user, EntityUid? used = null)
    {
        var delay = ent.Comp.DisassembleDelay;


        var undeployDoAfterArgs = new DoAfterArgs(EntityManager,
            user,
            delay,
            new NWHMGUndeployDoAfterEvent(),
            ent,
            ent,
            used)
        {
            NeedHand = true,
            BreakOnMove = true,
            BreakOnHandChange = true,
        };

        _doAfter.TryStartDoAfter(new DoAfterArgs(undeployDoAfterArgs));
        return true;
    }

    private void EjectMagazine(EntityUid uid, ItemSlot slot, EntityUid user, EntityUid mount)
    {
        if (_slots.TryEjectToHands(uid, slot, user, excludeUserAudio: true))
        {
            var ammoSpriteKey = NWHMGMountVisuals.MountedAmmo;
            if (TryComp(mount, out FoldableComponent? foldableComp) && foldableComp.IsFolded)
                ammoSpriteKey = NWHMGMountVisuals.FoldedAmmo;

            _appearance.SetData(mount, ammoSpriteKey, false);
        }
    }

    private void OnBreak(Entity<NWHMGMountComponent> ent, ref BreakageEventArgs args)
    {
        TryComp(ent, out FoldableComponent? foldable);
        ent.Comp.Broken = true;
        DirtyField(ent.Owner, ent.Comp, nameof(NWHMGMountComponent.Broken));

        UndeployMount(ent, null, foldable);
        UpdateAppearance(ent);
    }

    private void OnDamageModified(Entity<NWHMGMountComponent> ent, ref BeforeDamageChangedEvent args)
    {
        if (args.Damage.GetTotal() < 0)
            return;

        // Receive no damage while folded.
        if (TryComp(ent, out FoldableComponent? foldable) && foldable.IsFolded)
            args.Cancelled = true;
    }



    /// <summary>
    ///     Checks if the entity is able to be attached to the mount.
    /// </summary>
    /// <param name="weapon">The entity being attached</param>
    /// <param name="mount">The mount being attached to</param>
    /// <param name="weaponMountComponent">The <see cref="NWHMGMountComponent"/> of the mount</param>
    /// <returns>True if the weapon is able to be attached to the mount</returns>
    public bool IsViableWeapon(EntityUid weapon, EntityUid mount, NWHMGMountComponent? weaponMountComponent = null)
    {
        if (!Resolve(mount, ref weaponMountComponent, false))
            return false;

        return _whitelist.IsWhitelistPassOrNull(weaponMountComponent.MountableWhitelist, weapon);
    }

    private void OnWeaponOverheated(Entity<NWHMGMountComponent> ent, ref NWHMGRelayedEvent<NWHMGOverheatedEvent> args)
    {
        if (args.Args.Damage == null)
            return;

        _damage.TryChangeDamage(ent, args.Args.Damage);
        if (ent.Comp.MountedEntity != null)
        {
            _popup.PopupClient(Loc.GetString("emplacement-mounted-weapon-overheated",
                    ("weapon", ent.Comp.MountedEntity.Value)),
                ent,
                ent.Comp.User,
                PopupType.SmallCaution);
        }
    }

    private void OnWeaponHeatGained(Entity<NWHMGMountComponent> ent, ref NWHMGRelayedEvent<NWHMGHeatGainedEvent> args)
    {
        UpdateAppearance(ent);
    }



    public void UpdateAppearance(EntityUid mount, NWHMGMountComponent? mountComponent = null)
    {
        if (!Resolve(mount, ref mountComponent, false))
            return;

        if (TryComp(mount, out FoldableComponent? foldable))
        {
            //Deployed with weapon attached
            _appearance.SetData(mount, NWHMGMountVisuals.Mounted, !foldable.IsFolded && mountComponent.MountedEntity != null);
            //Folded with weapon attached
            _appearance.SetData(mount, NWHMGMountVisuals.Folded, foldable.IsFolded && mountComponent.MountedEntity != null);
            //Broken while folded
            _appearance.SetData(mount, NWHMGMountVisuals.Broken, mountComponent.Broken);
        }

        var ammo = new GetAmmoCountEvent();
        if (mountComponent.MountedEntity is { } weapon) RaiseLocalEvent(weapon, ref ammo);
        _appearance.SetData(mount, NWHMGMountVisuals.MountedAmmo, ammo.Count > 0 && (foldable == null || !foldable.IsFolded));
        _appearance.SetData(mount, NWHMGMountVisuals.FoldedAmmo, ammo.Count > 0 && foldable != null && foldable.IsFolded);

        if (mountComponent.MountedEntity == null || !TryComp(mountComponent.MountedEntity.Value, out NWHMGOverheatComponent? overheat))
            return;

        // Overheat visual that gradually increases/decreases its visibility depending on the amount of heat stacks
        var color = Color.White;

        var showHeated = foldable == null || !foldable.IsFolded;


        var alpha = Math.Clamp(overheat.Heat / overheat.MaxHeat, 0f, 1f);
        _appearance.SetData(mount, NWHMGMountVisuals.Overheated, color.WithAlpha(showHeated ? alpha : 0f));
    }

    /// <summary>
    ///     Tries to get the current amount of ammo and max amount of ammo of the weapon attached to the mount.
    /// </summary>
    /// <param name="mount">The mount</param>
    /// <param name="ammoCount">The current amount of ammo</param>
    /// <param name="ammoCapacity">The maximum amount of ammo</param>
    /// <param name="mountComponent">The <see cref="NWHMGMountComponent"/> of the mount</param>
    /// <returns>True if an ammo count is found.</returns>
    public bool TryGetWeaponAmmo(EntityUid mount, [NotNullWhen(true)] out int? ammoCount, [NotNullWhen(true)] out int? ammoCapacity, NWHMGMountComponent? mountComponent = null)
    {
        ammoCount = null;
        ammoCapacity = null;
        if (!Resolve(mount, ref mountComponent, false) || mountComponent.MountedEntity == null)
            return false;

        if (!_slots.TryGetSlot(mountComponent.MountedEntity.Value, "gun_magazine", out var itemSlot) ||  itemSlot.Item == null)
            return false;

        var ammoEv = new GetAmmoCountEvent();
        RaiseLocalEvent(itemSlot.Item.Value, ref ammoEv);

        ammoCount = ammoEv.Count;
        ammoCapacity = ammoEv.Capacity;
        return true;
    }

    private bool HasHandsFreePopup(EntityUid user, EntityUid mount, bool popup = true)
    {
        if (TryComp<HandsComponent>(user, out var hands) && hands.Hands.Count >= 2 && hands.CountFreeHands() == hands.Hands.Count)
            return true;

        if (popup)
        {
            _popup.PopupClient(Loc.GetString("emplacement-mount-need-hands-free"),
                mount,
                user,
                PopupType.MediumCaution);
        }

        return false;
    }
}

/// <summary>
///     DoAfter event for attaching equipment to an equipment mount.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class NWHMGAttachDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
///     DoAfter event for detaching equipment from an equipment mount.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class NWHMGDetachDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
///     DoAfter event for securing  equipment to an equipment mount.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class NWHMGSecureDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
///     DoAfter event for deploying the mount.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class NWHMGDeployDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
///     DoAfter event for attempting to pick up a deployed mount.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class NWHMGUndeployDoAfterEvent : SimpleDoAfterEvent;
