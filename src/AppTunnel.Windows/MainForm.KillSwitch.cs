using AppTunnel.Core;
using static AppTunnel.Core.Localized;

namespace AppTunnel.Windows;

internal sealed partial class MainForm
{
    private readonly ThemeCheckBox killSwitch = MakeKillSwitch();

    private static ThemeCheckBox MakeKillSwitch()
    {
        var check = (ThemeCheckBox)MakeCheck("Kill switch", padlock: true);
        check.Detail = T("Block the apps if the VPN drops", "Bloquear os apps se a VPN cair", "Блокировать приложения, если VPN отключится");
        return check;
    }
    // Firewall rules are holding the apps back right now (they outlive AppTunnel, so this is read from Windows on start).
    private bool blocked;

    public bool HasSession => activeSession is not null;

    private bool ReadBlocked()
    {
        try { return KillSwitchFirewall.IsActive(); }
        catch (Exception error) when (Expected(error)) { AddLog(error.Message); return false; }
    }

    private void KillSwitchChanged()
    {
        if (initializing) return;
        settings.KillSwitch = killSwitch.Checked;
        Changed(apply: false);
        if (!killSwitch.Checked) _ = LiftBlockReportingErrors();
    }

    private async Task LiftBlockReportingErrors()
    {
        try { await LiftBlock(); }
        catch (Exception error) when (Expected(error)) { if (!IsDisposed && !Disposing) Failure(error); }
    }

    // The apps get their connection back; called wherever the VPN comes up or is turned off on purpose.
    private async Task LiftBlock()
    {
        if (!blocked) return;
        await Task.Run(KillSwitchFirewall.Release);
        blocked = false;
        AddLog(T("Kill switch released. The apps can connect again.", "Kill switch liberado. Os apps podem se conectar de novo.",
            "Kill switch снят. Приложения снова могут подключаться."));
        if (!IsDisposed && !Disposing) UpdateState();
    }

    private async Task BlockApps(TunnelSession session)
    {
        try
        {
            await Task.Run(() => KillSwitchFirewall.Block(session.RequestedPrograms));
            blocked = true;
            AddLog(T("Kill switch on: the VPN is down, so the selected apps are blocked.", "Kill switch ativo: a VPN caiu, então os apps selecionados estão bloqueados.",
                "Kill switch включён: VPN отключён, выбранные приложения заблокированы."));
            footer.Text = T("The VPN is down. The selected apps are blocked until it connects again.",
                "A VPN caiu. Os apps selecionados ficam bloqueados até ela conectar de novo.", "VPN отключён. Выбранные приложения заблокированы до повторного подключения.");
        }
        catch (Exception error) when (Expected(error)) { if (!IsDisposed && !Disposing) Failure(error); }
        if (!IsDisposed && !Disposing) UpdateState();
    }

    // Turns the VPN off for good before AppTunnel closes. With the kill switch, the apps stay blocked after AppTunnel is
    // gone, and stay that way (the VPN is not restored on the next start) until it connects or the kill switch is turned off.
    // Returns false when AppTunnel must stay open because something failed.
    public async Task<bool> StopForExit(bool block)
    {
        if (block) killSwitch.Checked = true;
        await ChangeConnection(starting: false, blockApps: block);
        return activeSession is null && (!block || blocked);
    }
}
