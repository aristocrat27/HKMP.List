using System;
using System.Collections.Generic;
using System.IO;
using HKMP.List.Shared;
using Newtonsoft.Json;

namespace HKMP.List.UI;

internal static class Locale
{
    private static readonly Dictionary<string,string> Russian = Load();

    private static Dictionary<string,string> Load()
    {
        try
        {
            using var stream = typeof(Locale).Assembly.GetManifestResourceStream("HKMP.List.Resources.Localization.json");
            using var reader = new StreamReader(stream);
            return JsonConvert.DeserializeObject<Dictionary<string,string>>(reader.ReadToEnd())
                ?? new Dictionary<string,string>();
        }
        catch (Exception error)
        {
            System.Diagnostics.Trace.TraceWarning("HKMP.List localization: " + error.Message);
            return new Dictionary<string,string>();
        }
    }

    internal static string Get(string source) => Translate(source,ListMod.GlobalSettings?.English == true);

    internal static string Translate(string source,bool english)
    {
        if (string.IsNullOrEmpty(source)) return "";
        return !english && Russian.TryGetValue(source,out var text) && !string.IsNullOrWhiteSpace(text)
            ? text : source;
    }

    internal static string CountFormat(string source, int count)
    {
        if (ListMod.GlobalSettings?.English == true)
            return count == 1 && source == "{0} skins     ·     Page {1} of {2}"
                ? "{0} skin     ·     Page {1} of {2}" : source;
        if (count % 100 is >= 11 and <= 14) return Get(source);
        string suffix = (count % 10) switch
        {
            1 => " [one]",
            2 or 3 or 4 => " [few]",
            _ => null
        };
        return suffix != null && Russian.TryGetValue(source+suffix,out var form) ? form : Get(source);
    }
    internal static string AdminResult(AdminActionResultData result)
    {
        string message = result.Message ?? "";
        if (ListMod.GlobalSettings?.English == true)
            return result.Success ? message : "Admin action failed: " + message;

        const string denied = "Your administrator role does not permit: ";
        if (message.StartsWith(denied,StringComparison.Ordinal))
        {
            var permission = message.Substring(denied.Length);
            return Russian.TryGetValue(permission,out var action)
                ? Get("Your administrator role does not permit")+" "+action+"."
                : Get("Not enough permissions");
        }

        const string leader = " is now leader of ";
        int split = message.LastIndexOf(leader,StringComparison.Ordinal);
        if (result.Code == "TEAM_LEADER_ASSIGNED" && split > 0 && message.EndsWith(".",StringComparison.Ordinal))
            return string.Format(Get("{0} is now leader of {1}."),message.Substring(0,split),
                message.Substring(split+leader.Length,message.Length-split-leader.Length-1));

        string template = result.Code switch
        {
            "TEAM_MEMBER_REMOVED" => "{0} was removed from the team and remains connected.",
            "TEAM_ASSIGNMENT_SENT" => "Team assignment sent to {0}.",
            "IDENTITY_BUNDLE_EXPORTED" => "Identity bundle exported to {0}.",
            "IDENTITY_BUNDLE_IMPORTED" => "Imported {0} identity records. HKMP permission settings were not changed.",
            _ => null
        };
        if (template != null)
        {
            int start = template.IndexOf("{0}",StringComparison.Ordinal);
            string suffix = template.Substring(start+3);
            int length = message.Length-start-suffix.Length;
            if (length > 0 && message.StartsWith(template.Substring(0,start),StringComparison.Ordinal)
                && message.EndsWith(suffix,StringComparison.Ordinal))
            {
                string value = message.Substring(start,length);
                if (result.Code == "IDENTITY_BUNDLE_IMPORTED" && int.TryParse(value,out int count))
                    return string.Format(CountFormat(template,count),value);
                return string.Format(Get(template),value);
            }
        }
        return Status(message);
    }

    internal static string Status(string message)
    {
        if (string.IsNullOrEmpty(message)) return "";
        if (ListMod.GlobalSettings?.English == true) return message;
        var exact = Get(message);
        if (exact != message) return exact;
        const string duplicate = "Duplicate local ID ";
        if (message.StartsWith(duplicate,StringComparison.Ordinal))
            return string.Format(Get("Duplicate local ID {0}"),message.Substring(duplicate.Length));
        const string hosting = "Hosting · ";
        if (message.StartsWith(hosting,StringComparison.Ordinal))
            return string.Format(Get("Hosting on port {0}"),message.Substring(hosting.Length));
        int end = message.IndexOf(": ",StringComparison.Ordinal);
        if (end > 0 && Russian.TryGetValue(message.Substring(0,end),out var prefix))
            return prefix+" · "+Get(message.Substring(end+2));
        int split = message.IndexOf(" · ",StringComparison.Ordinal);
        if (split > 0)
        {
            var first = message.Substring(0,split);
            var rest = message.Substring(split+3);
            // Skin errors end in a file name. Profile errors start with a file path.
            if (Russian.TryGetValue(first,out var label)) return label+" · "+rest;
            if (first.EndsWith("integrations.json",StringComparison.OrdinalIgnoreCase))
                return Get(rest)+" · "+first;
        }
        return message;
    }
}
