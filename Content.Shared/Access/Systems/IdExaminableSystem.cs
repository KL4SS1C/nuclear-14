using Content.Shared.Access.Components;
using Content.Shared._NW.Remnants;
using Robust.Shared.Network;
using Content.Shared.Examine;
using Content.Shared._Misfits.Pets;
using Content.Shared.Inventory;
using Content.Shared.PDA;
using Content.Shared.Verbs;
using Robust.Shared.Utility;

namespace Content.Shared.Access.Systems;

public sealed class IdExaminableSystem : EntitySystem
{
    [Dependency] private readonly ExamineSystemShared _examineSystem = default!;
    [Dependency] private readonly InventorySystem _inventorySystem = default!;

    [Dependency] private readonly INetManager _network = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<IdExaminableComponent, GetVerbsEvent<ExamineVerb>>(OnGetExamineVerbs);
    }

    private void OnGetExamineVerbs(EntityUid uid, IdExaminableComponent component, GetVerbsEvent<ExamineVerb> args)
    {
        var detailsRange = _examineSystem.IsInDetailsRange(args.User, uid);

        var verb = new ExamineVerb()
        {
            Act = () =>
            {
                // Only the server knows both roles. Never predict the unmasked job.
                if ((_network.IsClient && !IsClientSide(uid)) ||
                    !_examineSystem.IsInDetailsRange(args.User, uid))
                    return;

                var markup = FormattedMessage.FromMarkup(GetMessage(uid, args.User));
                _examineSystem.SendExamineTooltip(args.User, uid, markup, false, false);
            },
            Text = Loc.GetString("id-examinable-component-verb-text"),
            Category = VerbCategory.Examine,
            Disabled = !detailsRange,
            Message = detailsRange ? null : Loc.GetString("id-examinable-component-verb-disabled"),
            Icon = new SpriteSpecifier.Texture(new("/Textures/Interface/character.svg.192dpi.png"))
        };

        args.Verbs.Add(verb);
    }

    public string GetMessage(EntityUid uid, EntityUid? viewer = null)
    {
        return GetInfo(uid, viewer) ?? Loc.GetString("id-examinable-component-verb-no-id");
    }

    public string? GetInfo(EntityUid uid, EntityUid? viewer = null)
    {
        if (_inventorySystem.TryGetSlotEntity(uid, "id", out var idUid))
        {
            if (TryComp(idUid, out PetCollarComponent? _) &&
                (!TryComp<TransformComponent>(idUid.Value, out var xform) || !TryComp<PetCollarHolderComponent>(xform.ParentUid, out _)))
            {
                return null;
            }

            // PDA
            if (EntityManager.TryGetComponent(idUid, out PdaComponent? pda) &&
                TryComp<IdCardComponent>(pda.ContainedId, out var id))
            {
                return GetNameAndJob(id, uid, viewer);
            }
            // ID Card
            if (EntityManager.TryGetComponent(idUid, out id))
            {
                return GetNameAndJob(id, uid, viewer);
            }
        }
        return null;
    }

    private string GetNameAndJob(IdCardComponent id, EntityUid wearer, EntityUid? viewer)
    {
        var title = id.LocalizedJobTitle;
        if (viewer is { } observer && observer != wearer)
        {
            var query = new NWInspectJobEvent(observer);
            RaiseLocalEvent(wearer, ref query);
            title = query.Alias ?? title;
        }

        var jobSuffix = string.IsNullOrWhiteSpace(title) ? string.Empty : $" ({title})";

        var val = string.IsNullOrWhiteSpace(id.FullName)
            ? Loc.GetString(id.NameLocId,
                ("jobSuffix", jobSuffix))
            : Loc.GetString(id.FullNameLocId,
                ("fullName", id.FullName),
                ("jobSuffix", jobSuffix));

        return val;
    }
}
