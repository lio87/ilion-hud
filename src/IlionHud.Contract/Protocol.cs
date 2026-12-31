namespace IlionHud.Contract
{
    /// <summary>
    /// The wire contract between the widget (AppService server) and the full-trust host
    /// (AppService client). One ValueSet per call: "cmd" + optional "json", answered with
    /// {"ok":bool,"json":string,"error":string}.
    /// </summary>
    public static class Protocol
    {
        /// <summary>AppService name. Must match Package.appxmanifest and the host.</summary>
        public const string ServiceName = "com.ilionhud.bridge";

        /// <summary>FullTrustProcessLauncher ParameterGroup for the normal (idle) launch.</summary>
        public const string FullTrustGroup = "Widget";

        /// <summary>Bumped when a payload shape changes; the widget refuses a host it does not understand.</summary>
        public const int Version = 2;

        // ValueSet keys
        public const string KeyCommand = "cmd";
        public const string KeyJson = "json";
        public const string KeyOk = "ok";
        public const string KeyError = "error";

        // widget -> host
        public const string CmdPing = "ping";
        public const string CmdStatus = "status";
        public const string CmdSetSetting = "set";
        public const string CmdVerify = "verify";
        public const string CmdInstall = "install";
        public const string CmdRollback = "rollback";

        /// <summary>Takes ILION back out of a game: every completed operation in its journal, newest first.</summary>
        public const string CmdUninstall = "uninstall";
        /// <summary>Installs MFG Unlocker 1.8.2 as an experimental variant; the default stays 1.7.0.</summary>
        public const string CmdMfgVariant = "mfgvariant";

        /// <summary>The mods this game has, each with the newest release tag GitHub publishes for it.</summary>
        public const string CmdModVersions = "modversions";

        /// <summary>Installs NoExcuse-FG from its author's release, for DX11 games with no frame gen at all.</summary>
        public const string CmdAddNoExcuse = "addnoexcuse";
        public const string CmdOpenLogFolder = "openlog";
        public const string CmdApplyBest = "best";
        public const string CmdProfiles = "profiles";
        public const string CmdSaveProfile = "saveprofile";
        public const string CmdApplyProfile = "applyprofile";
        public const string CmdDeleteProfile = "delprofile";
        public const string CmdZipLogs = "ziplogs";
        public const string CmdAddLossy = "addlossy";
        public const string CmdRestart = "restart";
        public const string CmdBackupOld = "backupold";
        public const string CmdRestoreOld = "restoreold";
        public const string CmdRestoreIni = "restoreini";
        public const string CmdUpdateCheck = "updatecheck";
        public const string CmdUpdateDownload = "updatedownload";
        public const string CmdUpdateInstall = "updateinstall";
        public const string CmdSaveKey = "savekey";
        public const string CmdKeyStatus = "keystatus";

        /// <summary>OptiScaler installed by the widget itself, with no ILION in between.</summary>
        public const string CmdOptiStatus = "optistatus";
        public const string CmdOptiInstall = "optiinstall";
        public const string CmdOptiUninstall = "optiuninstall";

        /// <summary>Writes the widget's diagnostic report where he can find it: the Desktop.</summary>
        public const string CmdSaveReport = "savereport";

        // host -> widget (fire-and-forget notice; the widget answers with an empty ok)
        public const string CmdEvent = "event";
    }
}
