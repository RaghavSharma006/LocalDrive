namespace LocalDrive;

internal static class MountConfiguration
{
    internal const string FilePermissions = "0755";
    internal const string DirectoryPermissions = "0755";

    internal static string[] CommonArguments(string cacheDirectory, int cacheSizeGb = 2, bool steamAccess = false)
    {
        var args = new List<string>
        {
            "--file-perms", steamAccess ? "0770" : FilePermissions,
            "--dir-perms", steamAccess ? "0770" : DirectoryPermissions,
            "--vfs-cache-mode", "full",
            "--vfs-write-back", steamAccess ? "10m" : "2s",
            "--dir-cache-time", steamAccess ? "30m" : "2m",
            "--cache-dir", cacheDirectory,
            "--vfs-cache-max-size", Math.Clamp(cacheSizeGb, 1, 4096).ToString(System.Globalization.CultureInfo.InvariantCulture) + "G"
        };
        if (steamAccess)
        {
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            string sid = identity.User?.Value ?? throw new InvalidOperationException("Current Windows user SID is unavailable");
            // Grant access only to this user and SYSTEM, not Everyone.
            args.Add("--option");
            args.Add("FileSecurity=D:P(A;;FA;;;" + sid + ")(A;;FA;;;SY)");
            // WinFsp 2.2 preserves write-EA access when translating writable modes.
            args.Add("--option");
            args.Add("AddWriteEaAccess");
        }
        return args.ToArray();
    }
}
