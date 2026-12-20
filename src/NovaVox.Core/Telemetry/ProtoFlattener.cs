using System.Collections;
using System.Globalization;
using Google.Protobuf;
using Google.Protobuf.Reflection;

namespace NovaVox.Core.Telemetry;

/// <summary>
/// Aplatit récursivement un message protobuf en paires (chemin, valeur) — une
/// paire par champ scalaire/énum "feuille", le chemin étant préfixé par le
/// nom de chaque message parent (ex. "vehicle.state.doors.lock_state").
/// Construit depuis le schéma (FieldDescriptor), comme frame.ToString()
/// (JsonFormatter.ToDiagnosticString) déjà utilisé pour le dump JSON du Mode
/// debug : tout nouveau champ ajouté côté jeu apparaît automatiquement, sans
/// code supplémentaire à maintenir ici. Voir Debug/TelemetryVariablesWindow.
/// </summary>
public static class ProtoFlattener
{
    public static IReadOnlyList<(string Path, string Value)> Flatten(IMessage message)
    {
        var result = new List<(string, string)>();
        FlattenInto(message, "", result);
        return result;
    }

    private static void FlattenInto(IMessage message, string prefix, List<(string, string)> result)
    {
        foreach (var field in message.Descriptor.Fields.InDeclarationOrder())
        {
            var name = prefix.Length == 0 ? field.Name : $"{prefix}.{field.Name}";
            if (field.IsMap)
            {
                var map = (IDictionary)field.Accessor.GetValue(message);
                if (map.Count == 0)
                {
                    result.Add((name, "{}"));
                    continue;
                }
                foreach (DictionaryEntry entry in map)
                {
                    var entryName = $"{name}[{entry.Key}]";
                    if (entry.Value is IMessage nestedMapValue) FlattenInto(nestedMapValue, entryName, result);
                    else result.Add((entryName, Format(entry.Value)));
                }
            }
            else if (field.IsRepeated)
            {
                var list = (IList)field.Accessor.GetValue(message);
                if (list.Count == 0)
                {
                    result.Add((name, "[]"));
                    continue;
                }
                for (var i = 0; i < list.Count; i++)
                {
                    var itemName = $"{name}[{i}]";
                    if (list[i] is IMessage nestedItem) FlattenInto(nestedItem, itemName, result);
                    else result.Add((itemName, Format(list[i])));
                }
            }
            else if (field.FieldType == FieldType.Message)
            {
                var value = field.Accessor.GetValue(message);
                if (value is IMessage nested) FlattenInto(nested, name, result);
                else result.Add((name, "—"));
            }
            else
            {
                result.Add((name, Format(field.Accessor.GetValue(message))));
            }
        }
    }

    private static string Format(object? value) => value switch
    {
        null => "—",
        bool b => b ? "true" : "false",
        float f => f.ToString("0.####", CultureInfo.InvariantCulture),
        double d => d.ToString("0.####", CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "—",
    };
}
