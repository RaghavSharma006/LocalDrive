using System.IO;

namespace LocalDrive;

internal static class AllocationProbe
{
    internal static string Run(string root)
    {
        string token = "LocalDrive-allocation-" + Guid.NewGuid().ToString("N");
        string path = Path.Combine(root, token + ".exe");
        string renamed = Path.Combine(root, token + ".tmp");
        string stage = "create";
        string result;
        try
        {
            using (var f = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                stage = "allocate";
                f.SetLength(10 * 1024 * 1024);
                if (f.Length != 10 * 1024 * 1024) throw new IOException("Wrong allocated size");
                stage = "random write";
                f.Position = 5 * 1024 * 1024;
                f.WriteByte(123);
                stage = "flush";
                f.Flush(true);
                f.Position = 5 * 1024 * 1024;
                if (f.ReadByte() != 123) throw new IOException("Readback mismatch");
                stage = "shrink";
                f.SetLength(1024 * 1024);
                if (f.Length != 1024 * 1024) throw new IOException("Wrong truncated size");
            }
            stage = "rename";
            File.Move(path, renamed);
            stage = "reopen";
            if (new FileInfo(renamed).Length != 1024 * 1024) throw new IOException("Wrong persisted size");
            result = "PASS: create, allocate, write, flush, shrink and rename. Actual Steam and cloud upload are separate tests.";
        }
        catch (Exception e)
        {
            result = $"FAIL at {stage}: {e.GetType().Name}, HRESULT 0x{e.HResult:X8}.";
        }
        foreach (string temp in new[] { path, renamed })
        {
            try { if (File.Exists(temp)) File.Delete(temp); }
            catch { result += " Test file cleanup failed; remove " + Path.GetFileName(temp) + " manually."; }
        }
        try { File.WriteAllText(Path.Combine(Program.Home, "allocation-test.txt"), result); } catch { }
        return result;
    }
}
