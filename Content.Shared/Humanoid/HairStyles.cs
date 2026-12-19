using Content.Shared.Humanoid.Markings;

namespace Content.Shared.Humanoid
{
    public static class HairStyles
    {
        [Content.Shared._NW.Compatibility.Robust298.ValidatePrototypeId<MarkingPrototype>]
        public const string DefaultHairStyle = "HairBald";

        [Content.Shared._NW.Compatibility.Robust298.ValidatePrototypeId<MarkingPrototype>]
        public const string DefaultFacialHairStyle = "FacialHairShaved";

        public static readonly IReadOnlyList<Color> RealisticHairColors = new List<Color>
        {
            Color.Yellow,
            Color.Black,
            Color.SandyBrown,
            Color.Brown,
            Color.Wheat,
            Color.Gray
        };
    }
}
