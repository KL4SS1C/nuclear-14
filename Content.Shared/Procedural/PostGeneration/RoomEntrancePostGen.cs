using Content.Shared.Maps;
using Robust.Shared.Prototypes;
using Content.Shared._NW.Compatibility.Robust298;
using Content.Shared._NW.Compatibility.Robust298.List;

namespace Content.Shared.Procedural.PostGeneration;

/// <summary>
/// Places tiles / entities onto room entrances.
/// </summary>
public sealed partial class RoomEntrancePostGen : IPostDunGen
{
    [DataField("entities", customTypeSerializer: typeof(PrototypeIdListSerializer<EntityPrototype>))]
    public List<string> Entities = new()
    {
        "CableApcExtension",
        "AirlockGlass",
    };

    [DataField("tile", customTypeSerializer:typeof(PrototypeIdSerializer<ContentTileDefinition>))]
    public string Tile = "FloorSteel";
}
