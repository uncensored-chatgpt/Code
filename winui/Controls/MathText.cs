using System.Text;
using System.Text.RegularExpressions;

namespace NoFilterGPT.Code.Controls;

// Some models write numbers as LaTeX: $8.1\text{ g/dL}$. This app does not draw formulas, so they are turned into
// ordinary text: 8.1 g/dL. Prices ($5 to $10), shell variables and everything in code stay as they are.
public static partial class MathText
{
    // Code comes first, so a formula sign inside it is never looked at.
    [GeneratedRegex(@"```[\s\S]*?(?:```|\z)|`[^`\n]+`|\$\$(?<m>[^$]{1,1000}?)\$\$|\\\[(?<m>[\s\S]{1,1000}?)\\\]|\\\((?<m>[^\n]{1,400}?)\\\)|(?<![\w$\\])\$(?<m>(?!\s)(?:[^$\n\\]|\\.){1,400}?)(?<!\s)\$(?![\w$])")]
    private static partial Regex SpanRx();

    [GeneratedRegex(@"\\(?:[,;:!% ]|[A-Za-z]+)")]
    private static partial Regex CommandRx();

    [GeneratedRegex(@"[\w)}]\s*[\^_]\s*[{\w+\-\\]")]
    private static partial Regex RaisedRx();

    // $8.1$, $< 5$, $12.0 - 16.0$, $90\%$, $x$
    [GeneratedRegex(@"^(?:[<>=~≈≤≥±+\-]?\s*\d[\d.,\s%–\-]*|[A-Za-z])$")]
    private static partial Regex PlainNumberRx();

    static readonly Dictionary<string, string> Signs = new()
    {
        ["times"] = "×", ["cdot"] = "·", ["div"] = "÷", ["pm"] = "±", ["mp"] = "∓", ["leq"] = "≤", ["le"] = "≤", ["geq"] = "≥", ["ge"] = "≥",
        ["lt"] = "<", ["gt"] = ">", ["neq"] = "≠", ["ne"] = "≠", ["approx"] = "≈", ["sim"] = "~", ["equiv"] = "≡", ["infty"] = "∞", ["propto"] = "∝",
        ["rightarrow"] = "→", ["to"] = "→", ["leftarrow"] = "←", ["Rightarrow"] = "⇒", ["implies"] = "⇒", ["leftrightarrow"] = "↔", ["uparrow"] = "↑", ["downarrow"] = "↓",
        ["circ"] = "°", ["degree"] = "°", ["sum"] = "Σ", ["prod"] = "Π", ["int"] = "∫", ["partial"] = "∂", ["ldots"] = "…", ["dots"] = "…", ["cdots"] = "…",
        ["alpha"] = "α", ["beta"] = "β", ["gamma"] = "γ", ["delta"] = "δ", ["epsilon"] = "ε", ["varepsilon"] = "ε", ["zeta"] = "ζ", ["eta"] = "η", ["theta"] = "θ",
        ["kappa"] = "κ", ["lambda"] = "λ", ["mu"] = "µ", ["nu"] = "ν", ["xi"] = "ξ", ["pi"] = "π", ["rho"] = "ρ", ["sigma"] = "σ", ["tau"] = "τ", ["phi"] = "φ", ["varphi"] = "φ",
        ["chi"] = "χ", ["psi"] = "ψ", ["omega"] = "ω", ["Gamma"] = "Γ", ["Delta"] = "Δ", ["Theta"] = "Θ", ["Lambda"] = "Λ", ["Sigma"] = "Σ", ["Phi"] = "Φ", ["Psi"] = "Ψ", ["Omega"] = "Ω",
        ["quad"] = "  ", ["qquad"] = "  ", ["log"] = "log", ["ln"] = "ln", ["exp"] = "exp", ["sin"] = "sin", ["cos"] = "cos", ["tan"] = "tan", ["min"] = "min", ["max"] = "max",
        // These only change how something looks.
        ["left"] = "", ["right"] = "", ["displaystyle"] = "", ["text"] = "", ["textbf"] = "", ["textit"] = "", ["textrm"] = "", ["mathrm"] = "", ["mathbf"] = "", ["mathit"] = "", ["operatorname"] = "", ["boxed"] = "",
        ["frac"] = "", ["dfrac"] = "", ["tfrac"] = "", ["sqrt"] = "",
    };

    const string UpFrom = "0123456789+-=()n", UpTo = "⁰¹²³⁴⁵⁶⁷⁸⁹⁺⁻⁼⁽⁾ⁿ", DownFrom = "0123456789+-=()", DownTo = "₀₁₂₃₄₅₆₇₈₉₊₋₌₍₎";

    public static string Plain(string text)
    {
        if (!text.Contains('$') && !text.Contains(@"\(", StringComparison.Ordinal) && !text.Contains(@"\[", StringComparison.Ordinal))
            return text;
        return SpanRx().Replace(text, m =>
        {
            var inner = m.Groups["m"];
            if (!inner.Success || !IsMath(inner.Value))
                return m.Value;
            var at = 0;
            return string.Join(' ', Read(inner.Value, ref at, false).Split([' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries));
        });
    }

    static bool IsMath(string s) => s.Count(c => c == '{') == s.Count(c => c == '}') && (PlainNumberRx().IsMatch(s.Replace(@"\%", "%").Trim()) || RaisedRx().IsMatch(s)
        || CommandRx().Matches(s).Any(c => c.Length > 2 && Signs.ContainsKey(c.Value[1..])));

    // Reads up to the closing brace of the group it is in, or to the end.
    static string Read(string s, ref int at, bool group)
    {
        var made = new StringBuilder();
        while (at < s.Length)
        {
            if (s[at] == '}')
            {
                at++;
                if (group)
                    break;
                continue;
            }
            made.Append(One(s, ref at));
        }
        return made.ToString();
    }

    // One thing: a {group}, a \command with what belongs to it, a raised or lowered part, or a character.
    static string One(string s, ref int at)
    {
        var c = s[at++];
        if (c == '{')
            return Read(s, ref at, true);
        if (c is '^' or '_')
        {
            var part = Next(s, ref at).Trim();
            if (part.Length == 0 || part == "°")
                return part;
            var (from, to) = c == '^' ? (UpFrom, UpTo) : (DownFrom, DownTo);
            if (part.All(x => from.Contains(x)))
                return string.Concat(part.Select(x => to[from.IndexOf(x)]));
            return c == '_' ? part : part.Length == 1 ? "^" + part : "^(" + part + ")";
        }
        if (c != '\\' || at >= s.Length)
            return c.ToString();
        if (!char.IsAsciiLetter(s[at]))
            return s[at++] switch { ',' or ';' or ':' or ' ' or '\\' => " ", '!' => "", var x => x.ToString() };
        var start = at;
        while (at < s.Length && char.IsAsciiLetter(s[at]))
            at++;
        var name = s[start..at];
        if (name is "frac" or "dfrac" or "tfrac")
        {
            var top = Next(s, ref at).Trim();
            return Wrap(top) + "/" + Wrap(Next(s, ref at).Trim());
        }
        if (name == "sqrt")
            return "√" + Wrap(Next(s, ref at).Trim());
        return Signs.TryGetValue(name, out var sign) ? sign : name;
    }

    static string Next(string s, ref int at)
    {
        while (at < s.Length && s[at] == ' ')
            at++;
        return at < s.Length && s[at] != '}' ? One(s, ref at) : "";
    }

    static string Wrap(string s) => s.Any(x => x is ' ' or '+' or '-' or '×' or '·' or '/') ? "(" + s + ")" : s;
}
