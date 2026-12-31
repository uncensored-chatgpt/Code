using NoFilterGPT.Code.Services;
using Role = NoFilterGPT.Code.Services.HuggingFace.Role;

// run-tests.ps1 best_models : which models the app picks for which computer (no model involved, no internet).
// run-tests.ps1 best_live   : the same for today's list on Hugging Face.
static class BestModelsTests
{
    const long GB = 1_073_741_824;
    static int _bad;
    static void Check(string what, bool ok, string more = "")
    {
        if (!ok) _bad++;
        Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what + (ok || more.Length == 0 ? "" : "   got: " + more));
    }

    // How a file runs on a computer with this much memory and graphics memory: the same sums as Hardware.Rate.
    static Func<long, Fit> Pc(double ram, double card) => size =>
    {
        var need = Hardware.Needed(size);
        return card > 0 && need <= card * GB ? Fit.Fast : need <= (ram - 4 + card) * GB ? Fit.Slow : Fit.TooBig;
    };

    static HfModel M(string id, double billions, int likes = 1000, int months = 3, bool tools = true, int context = 131072, string kind = "qwen3", double active = 0, bool uncensored = false, bool downloadable = true) => new()
    {
        Id = id, Params = (long)(billions * 1e9), Likes = likes, Downloads = 500_000, Created = DateTime.UtcNow.AddDays(-30.4 * months), Tools = tools, ToolsKnown = true, Chat = true,
        Context = context, Kind = kind, Active = active, Uncensored = uncensored, Downloadable = downloadable,
    };
    static HfFile F(string tag, double gb) => new() { Path = "m-" + tag + ".gguf", Tag = tag, Size = (long)(gb * GB) };
    static string Top(IEnumerable<HfModel> all, Role role, Func<long, Fit> pc) => HuggingFace.Rank(all, role, pc).Select(r => r.Model.Id).FirstOrDefault() ?? "none";

    // The rating of a model on a computer with this much memory and graphics memory.
    static double? Rate(HfModel m, double ram, double card, double gb = 0) => HuggingFace.Rating(m, gb > 0 ? (long)(gb * GB) : m.UsualSize, Pc(ram, card), card > 0 ? (long)((card - 1) * GB / 1.15) : 0);
    static string N(double? r) => r?.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) ?? "none";

    public static int Run()
    {
        var all = new List<HfModel>
        {
            M("a/Small-4B", 4), M("a/Mid-9B", 9), M("a/Big-27B", 27), M("a/Huge-120B", 120), M("a/Smart-35B-A3B", 35, active: 3),
            M("b/Mid-9B-abliterated", 9, uncensored: true), M("b/Small-4B-heretic", 4, uncensored: true),
            M("c/Unknown-9B", 9.1, likes: 90000, kind: "madeup99"), M("c/NoTools-9B", 9.1, likes: 90000, tools: false), M("c/Short-9B", 9.1, likes: 90000, context: 8192),
            M("c/Nobody-9B", 9.1, likes: 3), M("c/Parts-9B", 9.1, likes: 90000, downloadable: false), M("c/medgemma-2-9b", 9.1, likes: 90000), M("c/Story-RP-9B", 9.1, likes: 90000),
        };
        Check("the engine knows qwen2 and qwen3", LocalEngine.Knows("qwen2") && LocalEngine.Knows("qwen3"));
        Check("the engine does not know a made-up kind", !LocalEngine.Knows("madeup99"));
        Check("no card, 8 GB: the small one", Top(all, Role.Best, Pc(8, 0)) == "a/Small-4B", Top(all, Role.Best, Pc(8, 0)));
        Check("no card, 16 GB: still the small one, not a slow big one", Top(all, Role.Best, Pc(16, 0)) == "a/Small-4B", Top(all, Role.Best, Pc(16, 0)));
        Check("8 GB card: the 9B", Top(all, Role.Best, Pc(32, 8)) == "a/Mid-9B", Top(all, Role.Best, Pc(32, 8)));
        Check("8 GB card: the uncensored 9B", Top(all, Role.Uncensored, Pc(32, 8)) == "b/Mid-9B-abliterated", Top(all, Role.Uncensored, Pc(32, 8)));
        Check("8 GB card: smarter but slower is the 35B-A3B", Top(all, Role.Smarter, Pc(32, 8)) == "a/Smart-35B-A3B", Top(all, Role.Smarter, Pc(32, 8)));
        Check("no card: nothing is called smarter but slower", Top(all, Role.Smarter, Pc(32, 0)) == "none", Top(all, Role.Smarter, Pc(32, 0)));
        Check("16 GB card: the 27B, one step smaller", Top(all, Role.Best, Pc(64, 16)) == "a/Big-27B", Top(all, Role.Best, Pc(64, 16)));
        Check("never too big, unknown to the engine, without tools, short, unliked, in parts, or for something else",
            Enum.GetValues<Role>().All(r => new[] { Pc(8, 0), Pc(16, 6), Pc(32, 8), Pc(64, 24) }.All(pc => HuggingFace.Rank(all, r, pc).All(m => !m.Model.Id.StartsWith("c/") && !m.Model.Id.Contains("120B")))));
        Check("newer wins when all else is the same", Top([M("x/Old-9B", 9, months: 14), M("x/New-9B", 9, months: 1)], Role.Best, Pc(32, 8)) == "x/New-9B");
        Check("nothing fits: no pick", Top(all, Role.Best, Pc(5, 0)) == "none", Top(all, Role.Best, Pc(5, 0)));

        var big = M("a/Big-27B", 27);
        var files = new List<HfFile> { F("Q4_K_M", 0.2), F("IQ1_S", 5.8), F("Q3_K_XL", 12.2), F("Q4_K_S", 14.3), F("Q4_K_M", 15.4), F("Q8_0", 27.1) };
        Check("24 GB card: Q4_K_M of the 27B, not its little helper file", HuggingFace.FileFor(big, files, Role.Best, Pc(64, 24)) is { Tag: "Q4_K_M", Size: > 15 * GB });
        Check("16 GB card: Q3 of the 27B", HuggingFace.FileFor(big, files, Role.Best, Pc(64, 16))?.Tag == "Q3_K_XL", HuggingFace.FileFor(big, files, Role.Best, Pc(64, 16))?.Tag ?? "none");
        List<HfFile> nine = [F("Q4_K_M", 5.4), F("Q5_K_M", 6.2), F("Q6_K", 7.0), F("Q8_0", 9.1)];
        Check("8 GB card: Q4 of the 9B", HuggingFace.FileFor(M("a/Mid-9B", 9), nine, Role.Best, Pc(32, 8))?.Tag == "Q4_K_M");
        Check("8 GB card: not a Q5 that only just fits", HuggingFace.FileFor(M("a/Mid-9B", 9), [F("Q4_K_M", 5.4), F("Q5_K_S", 6.0)], Role.Best, Pc(32, 8))?.Tag == "Q4_K_M");
        Check("12 GB card: the sharper Q6 of the 9B", HuggingFace.FileFor(M("a/Mid-9B", 9), nine, Role.Best, Pc(32, 12))?.Tag == "Q6_K");
        Check("a model whose real files are bigger than thought is passed over", HuggingFace.FileFor(M("a/Mid-9B", 9), [F("Q4_K_M", 9.5)], Role.Best, Pc(32, 8)) == null);

        double? mid = Rate(M("a/Mid-9B", 9, likes: 3500), 32, 8), four = Rate(M("a/Small-4B", 4, likes: 3500), 32, 8), slow27 = Rate(M("a/Big-27B", 27, likes: 3500), 32, 8), mix = Rate(M("a/Smart-35B-A3B", 35, likes: 3500, active: 3), 32, 8);
        Check("8 GB card: 9B rates above 4B, the small-active 35B and the slow 27B", mid > four && mid > mix && mix > slow27, $"{N(mid)} {N(four)} {N(mix)} {N(slow27)}");
        Check("a good fit rates 9 or more, a slow 27B 6 or less", mid >= 9 && slow27 <= 6, $"{N(mid)} {N(slow27)}");
        Check("the same 27B rates higher on a 24 GB card", Rate(M("a/Big-27B", 27, likes: 3500), 64, 24) > slow27 + 2);
        Check("the 9B is not as good a choice on a 24 GB card", Rate(M("a/Mid-9B", 9, likes: 3500), 64, 24) < mid);
        Check("no card: the 4B is best, but no 10", Rate(M("a/Small-4B", 4), 16, 0) is < 9.1 and > 7 && Rate(M("a/Small-4B", 4), 16, 0) > Rate(M("a/Mid-9B", 9), 16, 0), N(Rate(M("a/Small-4B", 4), 16, 0)) + " " + N(Rate(M("a/Mid-9B", 9), 16, 0)));
        Check("no rating when it will not work: too big, unknown to the engine, in parts", Rate(M("a/Huge-120B", 120), 32, 8) == null && Rate(M("c/Unknown-9B", 9, kind: "madeup99"), 32, 8) == null && Rate(M("c/Parts-9B", 9, downloadable: false), 32, 8) == null);
        Check("no coding tools, few likes and old age all cost points", new[] { M("a/x-9B", 9, tools: false), M("a/x-9B", 9, likes: 5), M("a/x-9B", 9, months: 20) }.All(m => Rate(m, 32, 8) < Rate(M("a/x-9B", 9), 32, 8)));
        string Why(HfModel m, double ram, double card) => string.Join(", ", HuggingFace.Reasons(m, m.UsualSize, Pc(ram, card), card > 0 ? (long)((card - 1) * GB / 1.15) : 0).Select(r => (r.Good ? "+" : "-") + r.Text));
        Check("the reasons for a good fit", Why(M("a/Mid-9B", 9, likes: 3500), 32, 8) == "+fast here, +as big as runs fast here, +coding tools, +3.5k likes, +3 months old", Why(M("a/Mid-9B", 9, likes: 3500), 32, 8));
        Check("the reasons for a poor one", Why(M("a/Old-27B", 27, likes: 40, months: 20, tools: false), 32, 8) == "-slow here, +big, so it can do more, -no coding tools, -40 likes, -20 months old", Why(M("a/Old-27B", 27, likes: 40, months: 20, tools: false), 32, 8));
        Check("small for a big card", Why(M("a/Mid-9B", 9), 64, 24).Contains("-small for this computer"));
        Check("always between 1 and 10", new[] { M("a/x-0.3B", 0.3, likes: 0, months: 40, tools: false, context: 2048), M("a/x-9B", 11, likes: 900000, months: 0) }.All(m => Rate(m, 32, 8) is >= 1 and <= 10));
        // Kept picks: written and read back whole, and not used for another computer or when broken.
        var home = Path.Combine(Path.GetTempPath(), "nofiltergpt-tests", "kept-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(home);
        Environment.SetEnvironmentVariable("NOFILTERGPT_DATA", home);
        void Put(DateTime at, long ram) => File.WriteAllText(Path.Combine(home, "best-models.json"), System.Text.Json.JsonSerializer.Serialize(new HuggingFace.Kept(at, ram, Hardware.Vram, [new HfPick(M("a/Mid-9B", 9, likes: 3500, active: 3), F("Q4_K_M", 5.4), 9.4)])));
        if (UiSettings.DirectoryPath != home) Check("the test uses its own data folder", false, UiSettings.DirectoryPath);
        else
        {
            Put(DateTime.UtcNow, Hardware.Ram);
            var back = HuggingFace.ReadKept()?.Picks.Single();
            Check("kept picks come back whole", back is { Rating: 9.4, Model: { Id: "a/Mid-9B", Likes: 3500, Active: 3, Tools: true, Chat: true, Kind: "qwen3", Context: 131072 }, File: { Tag: "Q4_K_M", Path: "m-Q4_K_M.gguf" } });
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Check("and are shown at once, without the internet", HuggingFace.Best().GetAwaiter().GetResult().Count == 1 && watch.ElapsedMilliseconds < 500, watch.ElapsedMilliseconds + " ms");
            Put(DateTime.UtcNow, Hardware.Ram + GB); Check("not used after more memory was put in", HuggingFace.ReadKept() == null);
            Put(DateTime.UtcNow.AddDays(-40), Hardware.Ram); Check("not used after 40 days", HuggingFace.ReadKept() == null);
            File.WriteAllText(Path.Combine(home, "best-models.json"), "{broken"); Check("a broken file is no problem", HuggingFace.ReadKept() == null);
        }
        Console.WriteLine(_bad == 0 ? "ALL PASSED" : _bad + " FAILED");
        return _bad;
    }

    public static async Task<int> Live()
    {
        var lists = await Task.WhenAll(HuggingFace.Query("", "likes", default, 100), HuggingFace.Query("", "downloads", default, 100), HuggingFace.Query("uncensored", "likes", default), HuggingFace.Query("heretic", "likes", default), HuggingFace.Query("4B", "downloads", default));
        var all = lists.SelectMany(l => l).DistinctBy(m => m.Id).ToList();
        Console.WriteLine(all.Count + " models, " + all.Count(m => !m.Opens) + " of them the engine cannot open: " + string.Join(", ", all.Where(m => !m.Opens).Select(m => m.Kind).Distinct()));
        (string Name, double Ram, double Card)[] pcs = [("no card, 8 GB", 8, 0), ("no card, 16 GB", 16, 0), ("4 GB card", 16, 4), ("6 GB card", 16, 6), ("8 GB card, 32 GB", 32, 8), ("12 GB card", 32, 12), ("16 GB card", 64, 16), ("24 GB card", 64, 24)];
        var known = new System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<Task<HfRepo>>>();
        var lines = await Task.WhenAll(pcs.Select(async pc =>
        {
            var text = "== " + pc.Name;
            foreach (var role in Enum.GetValues<Role>())
            {
                var said = role + ": none"; var skipped = 0;
                foreach (var (m, score) in HuggingFace.Rank(all, role, Pc(pc.Ram, pc.Card)).Take(5))
                {
                    var repo = await known.GetOrAdd(m.Id, id => new(() => HuggingFace.Files(id))).Value;
                    if (HuggingFace.FileFor(m, repo.Files, role, Pc(pc.Ram, pc.Card)) is not { } f) { skipped++; continue; }
                    said = $"{role}: {m.Id} {f.Tag} {HuggingFace.Gb(f.Size)} {Pc(pc.Ram, pc.Card)(f.Size)} likes {m.Likes} RATED {N(Rate(m, pc.Ram, pc.Card, f.Size / (double)GB))}" + (skipped > 0 ? $" (after {skipped} that did not fit)" : "");
                    break;
                }
                text += "\n   " + said;
            }
            return text;
        }));
        foreach (var l in lines) Console.WriteLine(l);
        foreach (var (name, ram, card) in new[] { ("8 GB card, 32 GB", 32.0, 8.0), ("no card, 16 GB", 16.0, 0.0) })
        {
            var rated = all.Select(m => (m, r: Rate(m, ram, card))).Where(x => x.r != null).OrderByDescending(x => x.r).ToList();
            Console.WriteLine($"-- all {rated.Count} that work on: {name}. Per whole number: " + string.Join(", ", rated.GroupBy(x => (int)x.r!.Value).Select(g => g.Key + ": " + g.Count())));
            foreach (var (m, r) in rated.Take(7).Concat(rated.TakeLast(4))) Console.WriteLine($"   {N(r)} {m.Id} {m.ParamsText} {Pc(ram, card)(m.UsualSize)} likes {m.Likes}{(m.Tools ? "" : " no tools")}");
        }
        return 0;
    }
}
