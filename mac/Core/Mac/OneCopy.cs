namespace NoFilterGPT.Code.Services;

// macOS itself brings an open app forward instead of starting it twice, so there is little to do here.
public static class OneCopy
{
    public static string OpenAfterUpdateFile => Path.Combine(UiSettings.DirectoryPath, "open-after-update");
    public static bool Begin() => true;
    public static void Listen(Func<Task<bool>> bringForward) { }
    public static Task Raise(IntPtr window) => Task.CompletedTask;

    // Copies started by automatic tests.
    public static bool TestCopy { get; } = Environment.GetEnvironmentVariable("NOFILTERGPT_DATA") is { Length: > 0 }
        && Environment.GetEnvironmentVariable("NOFILTERGPT_FRONT") != "1";
}
