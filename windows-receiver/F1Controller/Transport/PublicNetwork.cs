using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace F1Controller.Transport;

/// <summary>
/// Windows often marks a phone's hotspot Public, where its firewall drops the phone's packets without a word.
/// Setup only allows FullLock on Private networks, on purpose, so the user has to be told.
/// </summary>
public static class PublicNetwork
{
    private const int Connected = 1, CategoryPublic = 0;                    // NLM_ENUM_NETWORK, NLM_NETWORK_CATEGORY
    private const int PublicProfile = 4, Inbound = 1, Allow = 1, Udp = 17, AnyProtocol = 256; // NET_FW_*

    internal readonly record struct Rule(bool Allows, int Profiles, int Protocol);

    /// <summary>Slow (about 0.3 s), so never on a steering thread. False when Windows won't say: this is only advice.</summary>
    public static bool BlocksPhone()
    {
        try
        {
            if (!OnPublicNetwork()) return false;
            dynamic policy = Create(Type.GetTypeFromProgID("HNetCfg.FwPolicy2"));
            if (!(bool)policy.FirewallEnabled[PublicProfile]) return false;
            return (bool)policy.BlockAllInboundTraffic[PublicProfile] || !LetsIn(RulesFor(policy, Environment.ProcessPath));
        }
        catch (Exception) { return false; }
    }

    // shortcut: only networks with internet count, because virtual adapters are often Public too; a router without internet is missed
    private static bool OnPublicNetwork()
    {
        dynamic networks = Create(Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B")));
        foreach (dynamic n in networks.GetNetworks(Connected))
            if ((bool)n.IsConnectedToInternet && (int)n.GetCategory() == CategoryPublic) return true;
        return false;
    }

    private static List<Rule> RulesFor(dynamic policy, string? exe)
    {
        var rules = new List<Rule>();
        foreach (dynamic r in policy.Rules)
            if (string.Equals((string?)r.ApplicationName, exe, StringComparison.OrdinalIgnoreCase) && (bool)r.Enabled && (int)r.Direction == Inbound)
                rules.Add(new Rule((int)r.Action == Allow, (int)r.Profiles, (int)r.Protocol));
        return rules;
    }

    /// <summary>A block rule beats any allow rule, and without an allow rule Windows blocks.</summary>
    internal static bool LetsIn(IEnumerable<Rule> rules)
    {
        bool allowed = false;
        foreach (var r in rules)
        {
            if ((r.Profiles & PublicProfile) == 0 || r.Protocol is not (Udp or AnyProtocol)) continue;
            if (!r.Allows) return false;
            allowed = true;
        }
        return allowed;
    }

    private static object Create(Type? type) => Activator.CreateInstance(type!)!;

    /// <summary>Open the page where the user can set the network to Private.</summary>
    public static void OpenSettings()
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:network-status") { UseShellExecute = true }); }
        catch (Exception) { /* the text says what to change */ }
    }
}
