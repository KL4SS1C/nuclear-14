namespace Content.Shared._NW.Remnants;

/// <summary>Presentation only. The actual ID and its access remain unchanged.</summary>
[ByRefEvent]
public record struct NWInspectJobEvent(EntityUid Viewer)
{
    public string? Alias;
}
