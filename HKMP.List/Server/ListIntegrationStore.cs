using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using HKMP.List.Shared;

namespace HKMP.List.Server;

internal sealed class ListIntegrationStore
{
    private readonly string path;
    internal string Error { get; private set; }
    internal IntegrationRules Current { get; private set; } = new IntegrationRules();
    internal int Revision { get; private set; } = 1;

    internal static bool DirectAccess(bool host, bool admin, AdminPermissions rights)
    {
        if (host) return true;
        if (!admin || rights?.CanChangeServerSettings != true) throw new UnauthorizedAccessException();
        return rights.CanChangeServerSettingsDirectly;
    }

    internal ListIntegrationStore(string root)
    {
        path = Path.Combine(root, "HKMP.List", "integrations.json");
        try { if (File.Exists(path)) Current = Read(path); }
        catch (Exception e) { Error = path + " · " + e.Message; }
    }

    private static IntegrationRules Read(string file)
    {
        if (new FileInfo(file).Length > 131072) throw new InvalidDataException("Profile too large");
        var json = JObject.Parse(File.ReadAllText(file));
        if ((int?)json["Version"] != 1) throw new InvalidDataException("Unsupported integrations.json");
        var rules = json.ToObject<IntegrationRules>();
        rules.Validate();
        return rules;
    }

    internal void Save(IntegrationRules rules, int revision)
    {
        if (Error != null) throw new IOException(Error);
        if (revision != Revision) throw new InvalidOperationException("Profile changed. Reload before editing");
        rules.Validate();
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temp, JsonConvert.SerializeObject(rules, Formatting.Indented));
            var next = Read(temp);
            if (File.Exists(path)) File.Replace(temp, path, path + ".bak");
            else File.Move(temp, path);
            Current = next;
            Revision++;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
