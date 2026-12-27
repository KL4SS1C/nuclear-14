using System.Linq;

namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{
    private readonly Dictionary<string, LoadoutPreferenceSelector> _nwLoadoutAliases = new();

    // Preserve both prototype IDs for existing characters. Only collapse matching
    // NW/Misfits rows after the normal job, species and equipment checks.
    private void UpdateNWLoadoutAliases()
    {
        _nwLoadoutAliases.Clear();
        var rows = _loadoutPreferences.ToDictionary(row => row.Loadout.ID);
        foreach (var legacy in _loadoutPreferences)
        {
            var a = legacy.Loadout;
            if (!a.ID.StartsWith("MisfitsLoadout", StringComparison.Ordinal) ||
                !rows.TryGetValue("NW" + a.ID["Misfits".Length..], out var nw))
                continue;

            var b = nw.Loadout;
            if (a.Category != b.Category || a.Cost != b.Cost || a.Items.Count != 1 ||
                !a.Items.SequenceEqual(b.Items) || a.Exclusive != b.Exclusive ||
                a.CustomName != b.CustomName || a.CustomDescription != b.CustomDescription ||
                a.CustomColorTint != b.CustomColorTint || a.CanBeHeirloom != b.CanBeHeirloom ||
                a.Components.Count != 0 || b.Components.Count != 0 ||
                a.Functions.Length != 0 || b.Functions.Length != 0)
                continue;

            var legacyUsable = legacy.Valid && legacy.Wearable;
            var nwUsable = nw.Valid && nw.Wearable;
            var keepLegacy = legacyUsable != nwUsable
                ? legacyUsable
                : legacy.Preference.Selected && !nw.Preference.Selected;
            var shown = keepLegacy ? legacy : nw;
            var hidden = keepLegacy ? nw : legacy;
            shown.Visible = (shown.Valid && shown.Wearable) || shown.ShowUnusable;
            hidden.Visible = false;
            _nwLoadoutAliases[shown.Loadout.ID] = hidden;
        }
    }
}
