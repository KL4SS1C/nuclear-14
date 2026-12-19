using Content.Shared.Maps;
using Robust.Shared.Prototypes;
using Content.Shared._NW.Compatibility.Robust298;
using Content.Shared._NW.Compatibility.Robust298.List;

namespace Content.Shared.Procedural.PostGeneration;

/// <summary>
/// If external areas are found will try to generate windows.
/// </summary>
public sealed partial class ExternalWindowPostGen : IPostDunGen
{
    [DataField("entities", customTypeSerializer: typeof(PrototypeIdListSerializer<EntityPrototype>))]
    public List<string> Entities = new()
    {
        "Grille",
        "Window",
    };

    [DataField("tile", customTypeSerializer:typeof(PrototypeIdSerializer<ContentTileDefinition>))]
    public string Tile = "FloorSteel";
}
