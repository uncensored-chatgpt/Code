using System.Runtime.InteropServices;

namespace NoFilterGPT.Code.Services;

// What this Mac can run. With an Apple chip the graphics share the Mac's memory, and macOS lets them use about two
// thirds of it (three quarters on big ones). A model that fits in that part runs fast; a bit more still runs, slowly.
public static class Hardware
{
    const long GB = 1_073_741_824;

    public static long Ram { get; } = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
    static bool Apple => RuntimeInformation.OSArchitecture == Architecture.Arm64;
    public static string GpuName { get; } = Chip();
    public static long Vram { get; } = Apple ? Ram <= 36 * GB ? Ram * 2 / 3 : Ram * 3 / 4 : 0;

    static string Chip()
    {
        try
        {
            nint size = 0;
            if (!Mac.Is || sysctlbyname("machdep.cpu.brand_string", null, ref size, IntPtr.Zero, 0) != 0 || size <= 1)
                return "";
            var text = new byte[size];
            return sysctlbyname("machdep.cpu.brand_string", text, ref size, IntPtr.Zero, 0) == 0 ? System.Text.Encoding.UTF8.GetString(text).TrimEnd('\0') : "";
        }
        catch (Exception) { return ""; }
    }

    [DllImport("libc")] static extern int sysctlbyname(string name, byte[]? value, ref nint size, IntPtr set, nint setSize);

    // Not known on a Mac: macOS moves memory around by itself.
    public static long VramInUse() => 0;

    // The file plus room for the conversation itself.
    public static long Needed(long fileSize) => (long)(fileSize * 1.15) + GB;

    public static Fit Rate(long fileSize)
    {
        if (fileSize <= 0)
            return Fit.Slow;
        var need = Needed(fileSize);
        if (Vram > 0 && need <= Vram)
            return Fit.Fast;
        return need <= Ram - 4 * GB ? Fit.Slow : Fit.TooBig;
    }

    public static string Word(Fit fit) => fit switch { Fit.Fast => "Fast", Fit.Slow => "Slow", _ => "Too big" };

    // Largest file size that still gets each rating, for the summary line.
    public static long FastUpTo => Vram > 0 ? Math.Max(0, (long)((Vram - GB) / 1.15)) : 0;
    public static long SlowUpTo => Math.Max(FastUpTo, (long)((Ram - 5 * GB) / 1.15));

    public static string Summary(long freeDisk)
    {
        var text = "This Mac: " + (GpuName.Length > 0 ? GpuName + " with " : "") + HuggingFace.Gb(Ram) + " of memory";
        if (freeDisk > 0)
            text += ", " + HuggingFace.Gb(freeDisk) + " of free disk space";
        return text + ". " + (FastUpTo > 0
            ? "Models up to about " + HuggingFace.Gb(FastUpTo) + " run fast; up to about " + HuggingFace.Gb(SlowUpTo) + " run slowly; bigger ones will not work."
            : "Models up to about " + HuggingFace.Gb(SlowUpTo) + " run, slowly; bigger ones will not work.");
    }
}
