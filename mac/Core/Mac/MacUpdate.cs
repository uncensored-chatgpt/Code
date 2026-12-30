using System.Diagnostics;

namespace NoFilterGPT.Code.Services;

// Puts a downloaded version in the place of this one. Updater has checked the file by then; the app inside it must also
// carry the same Apple signature as the one that is running.
static class MacUpdate
{
    // Not when it runs from the disk image or from the hidden place macOS uses for apps that were never moved.
    public static bool CanUpdate
    {
        get
        {
            if (Mac.Bundle.Length == 0 || Mac.Bundle.StartsWith("/Volumes/", StringComparison.Ordinal) || Mac.Bundle.Contains("/AppTranslocation/", StringComparison.Ordinal))
                return false;
            try
            {
                var probe = Path.Combine(Path.GetDirectoryName(Mac.Bundle)!, ".nfg-" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(probe, "");
                File.Delete(probe);
                return true;
            }
            catch (Exception) { return false; }
        }
    }

    // $1 app, $2 zip, $3 process to wait for, $4 1 = open it again
    const string Script = """
        app=$1; zip=$2; waitfor=$3; again=$4
        for i in {1..300}; do kill -0 $waitfor 2>/dev/null || break; sleep 0.1; done
        kill -0 $waitfor 2>/dev/null && exit 1
        parent=${app:h}
        new=$(mktemp -d "$parent/.nfg-update-XXXXXX") || exit 1
        team() { codesign -dv "$1" 2>&1 | sed -n 's/^TeamIdentifier=//p' }
        ok=0
        if ditto -x -k "$zip" "$new"; then
          made=$(print -l "$new"/*.app(N[1]))
          if [[ -n $made ]] && codesign --verify --deep --strict "$made" 2>/dev/null && [[ $(team "$made") == $(team "$app") ]]; then
            if mv "$app" "$new/old"; then
              if mv "$made" "$app"; then ok=1; else mv "$new/old" "$app"; fi
            fi
          fi
        fi
        [[ -e $app ]] && rm -rf "$new"
        [[ $ok == 1 ]] && rm -f "$zip"
        [[ $again == 1 ]] && open "$app"
        exit 0
        """;

    public static void Install(string zip, bool relaunch)
    {
        var psi = new ProcessStartInfo("/bin/zsh") { UseShellExecute = false, WorkingDirectory = "/" };
        foreach (var a in new[] { "-f", "-c", Script, "update", Mac.Bundle, zip, Environment.ProcessId.ToString(), relaunch ? "1" : "0" })
            psi.ArgumentList.Add(a);
        Process.Start(psi)?.Dispose();
    }
}
