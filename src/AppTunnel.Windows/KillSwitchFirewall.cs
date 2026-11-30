using static AppTunnel.Core.Localized;

namespace AppTunnel.Windows;

// Blocks every connection of the routed apps while the VPN is down, so they never fall back to the direct connection.
// The rules outlive AppTunnel on purpose: they only go when the VPN connects again or the kill switch is turned off.
internal static class KillSwitchFirewall
{
    private const string Prefix = "AppTunnel kill switch ";
    // shortcut: a folder rule blocks at most this many executables, raise it when a real app needs more.
    private const int MaxRules = 300;

    public static bool IsActive()
    {
        var found = false;
        Ipv6Firewall.Apply(policy =>
        {
            foreach (var rule in policy.Rules)
            {
                if (rule.Name is string name && name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) { found = true; break; }
            }
        }, Unavailable);
        return found;
    }

    public static void Block(IEnumerable<string> programs)
    {
        Release();
        var files = programs.SelectMany(Executables).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxRules).ToArray();
        Ipv6Firewall.Apply(policy =>
        {
            foreach (var profile in new[] { 1, 2, 4 })
            {
                if (((int)policy.CurrentProfileTypes & profile) != 0 && !(bool)policy.FirewallEnabled[profile])
                    throw new InvalidOperationException(Unavailable());
            }
            for (var i = 0; i < files.Length; i++)
            {
                dynamic rule = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FWRule", throwOnError: true)!)!;
                rule.Name = Prefix + i;
                rule.ApplicationName = files[i];
                rule.Protocol = 256; // NET_FW_IP_PROTOCOL_ANY
                rule.Direction = 2; // NET_FW_RULE_DIR_OUT
                rule.Action = 0; // NET_FW_ACTION_BLOCK
                rule.Profiles = 7;
                rule.Enabled = true;
                policy.Rules.Add(rule);
            }
        }, Unavailable);
    }

    public static void Release() => Ipv6Firewall.Apply(policy =>
    {
        var names = new List<string>();
        foreach (var rule in policy.Rules)
        {
            if (rule.Name is string name && name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) names.Add(name);
        }
        foreach (var name in names.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try { policy.Rules.Remove(name); }
            catch (Exception error) when (error.HResult == unchecked((int)0x80070002)) { }
        }
    }, Unavailable);

    // A firewall rule names one executable, so a folder expands to the executables inside it.
    private static IEnumerable<string> Executables(string match)
    {
        if (File.Exists(match)) return [match];
        if (!Directory.Exists(match)) return [];
        return Directory.EnumerateFiles(match, "*.exe", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true });
    }

    private static string Unavailable() => T("Windows Firewall could not apply the kill switch rules. Check the active firewall profiles and group policy.",
        "O Firewall do Windows não conseguiu aplicar as regras do kill switch. Verifique os perfis ativos e a política de grupo.",
        "Брандмауэр Windows не смог применить правила kill switch. Проверьте активные профили и групповую политику.");
}
