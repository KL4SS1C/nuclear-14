using Content.Server.Mind;
using Content.Server.Roles.Jobs;
using Content.Shared._NW.Remnants;
using Content.Shared.Inventory;
using Content.Shared.NPC.Systems;
using Content.Shared.Popups;
using Content.Shared.Verbs;

namespace Content.Server._NW.Remnants;

public enum NWCoverIdentity
{
    ShadowFromThePast,
    OldWorldBlues,
    Wastelander,
    Mercenary,
    Merchant,
    Raider,
    Uncovered
}

[RegisterComponent]
public sealed partial class NWRemnantAliasComponent : Component
{
    [DataField] public NWCoverIdentity? Selection;

    // Read the original two-option format when loading a saved entity.
    [DataField] public bool OldWorldBlues;
}

public sealed class NWRemnantAliasSystem : EntitySystem
{
    [Dependency] private readonly NpcFactionSystem _factions = default!;
    [Dependency] private readonly MindSystem _minds = default!;
    [Dependency] private readonly JobSystem _jobs = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<InventoryComponent, NWInspectJobEvent>(OnInspect);
        SubscribeLocalEvent<InventoryComponent, GetVerbsEvent<Verb>>(OnMenu);
    }

    private bool IsRemnant(EntityUid uid)
    {
        return _factions.IsMember(uid, "Enclave Remnants") ||
               (_minds.TryGetMind(uid, out var mind, out _) &&
                _jobs.MindTryGetJob(mind, out _, out var job) &&
                job.ID == "EnclaveRemnant");
    }

    private static readonly NWCoverIdentity[] Choices = Enum.GetValues<NWCoverIdentity>();

    private NWCoverIdentity Selected(EntityUid uid)
    {
        if (!TryComp<NWRemnantAliasComponent>(uid, out var selection))
            return NWCoverIdentity.Uncovered;

        return selection.Selection ?? (selection.OldWorldBlues
            ? NWCoverIdentity.OldWorldBlues
            : NWCoverIdentity.Uncovered);
    }

    private string Title(NWCoverIdentity choice) => choice switch
    {
        NWCoverIdentity.OldWorldBlues => Loc.GetString("nw-remnant-alias-blues"),
        NWCoverIdentity.Wastelander => Loc.GetString("nw-remnant-alias-wastelander"),
        NWCoverIdentity.Mercenary => Loc.GetString("nw-remnant-alias-mercenary"),
        NWCoverIdentity.Merchant => Loc.GetString("nw-remnant-alias-merchant"),
        NWCoverIdentity.Raider => Loc.GetString("nw-remnant-alias-raider"),
        NWCoverIdentity.Uncovered => Loc.GetString("nw-remnant-alias-uncover"),
        _ => Loc.GetString("nw-remnant-alias-shadow")
    };

    private void OnInspect(EntityUid uid, InventoryComponent inventory, ref NWInspectJobEvent args)
    {
        if (uid == args.Viewer || !IsRemnant(uid) || IsRemnant(args.Viewer))
            return;

        var selected = Selected(uid);
        if (selected != NWCoverIdentity.Uncovered)
            args.Alias = Title(selected);
    }

    private void OnMenu(EntityUid uid, InventoryComponent inventory, GetVerbsEvent<Verb> args)
    {
        if (args.User != uid || !args.CanInteract || !IsRemnant(uid))
            return;

        var category = new VerbCategory("nw-remnant-alias-menu");
        var selected = Selected(uid);
        foreach (var choice in Choices)
        {
            var uncover = choice == NWCoverIdentity.Uncovered;
            var hint = uncover
                ? (selected == choice ? "nw-remnant-alias-visible" : "nw-remnant-alias-reveal")
                : (selected == choice ? "nw-remnant-alias-current" : "nw-remnant-alias-select");
            args.Verbs.Add(new Verb
            {
                Category = category,
                Text = Title(choice),
                Disabled = selected == choice,
                Message = Loc.GetString(hint),
                Act = () =>
                {
                    if (!IsRemnant(uid))
                        return;
                    EnsureComp<NWRemnantAliasComponent>(uid).Selection = choice;
                    var message = uncover
                        ? Loc.GetString("nw-remnant-alias-visible")
                        : Loc.GetString("nw-remnant-alias-changed", ("title", Title(choice)));
                    _popup.PopupEntity(message, uid, uid);
                }
            });
        }
    }
}
