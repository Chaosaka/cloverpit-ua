using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

internal static class UnityRegistration
{
    private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

    public static bool IsManifest(string file)
    {
        return file == "ScriptingAssemblies.json" || file == "RuntimeInitializeOnLoads.json";
    }

    public static byte[] Change(byte[] original, string file, string assembly, bool install)
    {
        var data = Json.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(original).TrimStart('\uFEFF'));
        bool changed = file == "ScriptingAssemblies.json"
            ? Assemblies(data, assembly + ".dll", install)
            : Initializers(data, assembly, install);
        return changed ? Encoding.UTF8.GetBytes(Json.Serialize(data)) : original;
    }

    private static bool Assemblies(Dictionary<string, object> data, string module, bool install)
    {
        var names = ((IEnumerable)data["names"]).Cast<string>().ToList();
        var types = ((IEnumerable)data["types"]).Cast<int>().ToList();
        if (names.Count != types.Count || !names.Contains("Assembly-CSharp.dll"))
            throw new FormatException("Invalid Unity scripting assembly manifest.");

        var owned = Enumerable.Range(0, names.Count)
            .Where(i => string.Equals(names[i], module, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (install && owned.Length == 1 && names[owned[0]] == module && types[owned[0]] == 16)
            return false;
        if (!install && owned.Length == 0)
            return false;
        foreach (int index in owned.Reverse())
        {
            names.RemoveAt(index);
            types.RemoveAt(index);
        }
        if (install)
        {
            names.Add(module);
            types.Add(16);
        }
        data["names"] = names;
        data["types"] = types;
        return true;
    }

    private static bool Initializers(Dictionary<string, object> data, string assembly, bool install)
    {
        var entries = ((IEnumerable)data["root"]).Cast<Dictionary<string, object>>().ToList();
        var owned = entries.Where(entry =>
        {
            object name;
            return entry.TryGetValue("assemblyName", out name) &&
                string.Equals(name as string, assembly, StringComparison.OrdinalIgnoreCase);
        }).ToArray();
        var expected = new Dictionary<string, object>
        {
            { "assemblyName", assembly },
            { "nameSpace", assembly },
            { "className", "Locale" },
            { "methodName", "Initialize" },
            { "loadTypes", 1 },
            { "isUnityClass", false }
        };
        if (install && owned.Length == 1 && expected.All(pair =>
        {
            object value;
            return owned[0].TryGetValue(pair.Key, out value) && Equals(value, pair.Value);
        }))
            return false;
        if (!install && owned.Length == 0)
            return false;
        foreach (var entry in owned)
            entries.Remove(entry);
        if (install)
            entries.Add(expected);
        data["root"] = entries;
        return true;
    }
}
