using System.Reflection;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Server._NW.Compatibility;

/// <summary>Supplement the official validator for NW's legacy annotated string fields.</summary>
public static class NWLegacyPrototypeValidation
{
    public static List<string> Validate(Type type, Dictionary<Type, HashSet<string>> prototypes)
    {
        var errors = new List<string>();
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Public |
                                   BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        for (Type? current = type; current != null; current = current.BaseType)
        {
            foreach (var field in current.GetFields(flags))
            {
#pragma warning disable CS0618
                var attribute = field.GetCustomAttribute(typeof(ValidatePrototypeIdAttribute<>), false);
#pragma warning restore CS0618
                if (attribute == null)
                    continue;
                var kind = attribute.GetType().GetGenericArguments()[0];
                var value = field.GetValue(null);
                IEnumerable<string> ids = value switch
                {
                    string single => new[] { single },
                    IEnumerable<string> many => many,
                    _ => Array.Empty<string>() // Typed prototype fields use the native validator.
                };
                foreach (var id in ids)
                {
                    if (!prototypes.TryGetValue(kind, out var valid) || !valid.Contains(id))
                        errors.Add($"Unknown {kind.Name} '{id}' in {current.FullName}.{field.Name}");
                }
            }
        }
        return errors;
    }
}
