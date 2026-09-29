using System.Text.RegularExpressions;
using SpecViewer.Core.Model;

namespace SpecViewer.Core.Learn;

public enum ValueVerdict
{
    /// <summary>照合に使える語が値から取れなかった（説明文だけの値など）。</summary>
    NoToken,

    /// <summary>記録した値の語が、取得した本文にすべて残っていた。</summary>
    Match,

    /// <summary>記録した値の語の一部が本文に見当たらない。原典を読んで確認する。</summary>
    Miss,

    /// <summary>本文が取れていない（取得失敗・URL なし）。</summary>
    NoBody,
}

public sealed class ValueCheck
{
    public string ParameterId { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string SourceId { get; init; } = string.Empty;
    public string Value { get; init; } = string.Empty;
    public string Range { get; init; } = string.Empty;
    public List<string> Tokens { get; } = new();
    public List<string> Missing { get; } = new();
    public ValueVerdict Verdict { get; set; }

    public string VerdictLabel => Verdict switch
    {
        ValueVerdict.Match => "一致",
        ValueVerdict.Miss => "要確認",
        ValueVerdict.NoToken => "照合語なし",
        _ => "本文なし",
    };
}

/// <summary>
/// パラメータに記録した値が、取得し直した出典本文にまだ残っているかを見る。
///
/// できるのは「**記録した値が本文から消えたかどうか**」の判定までで、新しい値を決めることはしない。
/// 消えていたら原典を読んで人が直す、という順にするための道具。
/// </summary>
public static class ValueVerifier
{
    // 「2026-09-25」。日付は照合語にしない（本文の書き方が違うため）。
    private static readonly Regex DatePattern = new(@"\d{4}-\d{2}-\d{2}", RegexOptions.Compiled);

    // 「200」「1,000」「10.5」「10.0.26100」。
    private static readonly Regex NumberPattern = new(@"\d[\d,]*(?:\.\d+)+|\d[\d,]*", RegexOptions.Compiled);

    // 「WindowsDefenderATP」「MDM」「P1」のような英字の語。
    private static readonly Regex WordPattern = new(@"[A-Za-z][A-Za-z0-9._\-]{2,}", RegexOptions.Compiled);

    /// <summary>
    /// 成果物が使っている略記と、Learn 本文での書き方の対応。**成果物側の用語集**であって
    /// 一般的な同義語ではない。ここに無い略記は「本文に無い語」として出るので、
    /// 表記違いだと分かった時点で足していく。
    /// </summary>
    private static readonly Dictionary<string, string[]> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["M365"] = new[] { "Microsoft 365" },
        ["O365"] = new[] { "Office 365" },
        ["MDE"] = new[] { "Defender for Endpoint" },
        ["WCF"] = new[] { "web content filtering" },
        ["PUA"] = new[] { "potentially unwanted" },
        ["RSS"] = new[] { "Restricted SharePoint Search" },
        ["RCD"] = new[] { "Restricted Content Discovery" },
        ["SLA"] = new[] { "service level" },
        ["BAA"] = new[] { "business associate" },
        ["HKLM"] = new[] { "HKEY_LOCAL_MACHINE" },
        ["HKCU"] = new[] { "HKEY_CURRENT_USER" },
        ["Auto-IR"] = new[] { "automated investigation" },
        ["OEMConfig"] = new[] { "OEM Config", "OEMConfig" },
        ["ProgramFiles"] = new[] { "Program Files" },
        ["IME"] = new[] { "Intune management extension" },
        ["ConfigMgr"] = new[] { "Configuration Manager" },
        ["SCM"] = new[] { "Supply Chain Management" },
        ["USL"] = new[] { "user subscription license" },
        ["GPO"] = new[] { "Group Policy" },
        ["LCS"] = new[] { "Lifecycle Services" },
        ["OCI"] = new[] { "Oracle Cloud Infrastructure" },
        ["ADK"] = new[] { "Assessment and Deployment Kit", "Windows ADK" },
        ["WinPE"] = new[] { "Windows PE", "Preinstallation Environment" },
    };

    // 「aka.ms/CopilotLicenseDetails」「config.office.com」のような URL は、本文抽出で
    // リンク先を落としているため本文テキストには出てこない。ドメインだけでなく**パスも含めて**
    // 伏せる（`CopilotLicenseDetails` のようなパス部分が語として残ると必ず「本文に無い語」になる）。
    private static readonly Regex UrlLike = new(
        @"(?:https?://)?[A-Za-z0-9\-]+(?:\.[A-Za-z0-9\-]+)*\.(?:com|ms|net|org|io|jp|cloud)(?:/[^\s、。）)（(]*)*",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly HashSet<string> Stopwords = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "and", "for", "with", "from", "not", "any", "all", "per", "その", "なし", "あり",
        "OFF", "ON", "Yes", "No", "URL", "ID", "OS", "PC",
        // 「Microsoft 365」「Dynamics 365」「Office 365」の一部として出るだけで、
        // それ自体が設定値になることはない。
        "365",
    };

    /// <summary>値のセルから照合に使う語を取り出す。</summary>
    public static List<string> Tokenize(string value)
    {
        var tokens = new List<string>();
        if (value.Length == 0) return tokens;

        // 「—」「未確認」「該当なし」のように値が入っていないものは照合しない
        var trimmed = value.Trim();
        if (trimmed is "—" or "-" or "―" || trimmed.Contains("該当なし") || trimmed.Contains("記載なし")) return tokens;

        // 日付は照合語にしない。Learn の本文は「July 25, 2025」のように書くので
        // 「2025-07-25」では一致せず、必ず「本文に無い語」になってしまう。
        // 伏せておかないと「07」「25」のような断片が数字として拾われる。
        var masked = UrlLike.Replace(trimmed, m => new string('　', m.Length));
        masked = DatePattern.Replace(masked, m => new string('　', m.Length));

        foreach (Match m in NumberPattern.Matches(masked))
        {
            var t = m.Value.Trim('.', ',');
            // 2 桁以下の数字は本文のどこにでも出るので照合語にしない（版番号「2503」や
            // 上限値「20,000」は残る）。小数・ドット区切りの版番号は桁数にかかわらず残す。
            var digits = t.Replace(",", string.Empty).Replace(".", string.Empty);
            if (digits.Length < 3 && !t.Contains('.')) continue;
            if (!tokens.Contains(t)) tokens.Add(t);
        }
        foreach (Match m in WordPattern.Matches(masked))
        {
            var t = m.Value.Trim('.', '-', '_');
            if (t.Length < 3 || Stopwords.Contains(t)) continue;
            if (!tokens.Contains(t)) tokens.Add(t);
        }
        return tokens;
    }

    /// <summary>本文にその語があるか。数字はけた区切りの有無を吸収する。</summary>
    public static bool Contains(string body, string token)
    {
        if (body.Length == 0 || token.Length == 0) return false;
        if (body.Contains(token, StringComparison.OrdinalIgnoreCase)) return true;

        if (Aliases.TryGetValue(token, out var alt) && alt.Any(a => body.Contains(a, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        if (!char.IsDigit(token[0])) return false;

        // 「1,000」は本文では「1000」「1 000」と書かれていることがある。
        var bare = token.Replace(",", string.Empty);
        if (bare != token && body.Contains(bare, StringComparison.Ordinal)) return true;

        // 逆に記録が「1000」で本文が「1,000」の場合。
        if (!long.TryParse(bare, out var n)) return false;
        if (bare.Length > 3 && body.Contains(n.ToString("N0"), StringComparison.Ordinal)) return true;

        // 英語の文書は大きい数を語で書く（PostgreSQL は「The default is 50 million transactions」）。
        // 「50,000,000」と「50 million」を同じものとして扱う。
        foreach (var (unit, word) in new[] { (1_000_000_000L, "billion"), (1_000_000L, "million"), (1_000L, "thousand") })
        {
            if (n < unit) continue;
            var scaled = (decimal)n / unit;
            var text = scaled == decimal.Truncate(scaled)
                ? decimal.Truncate(scaled).ToString(System.Globalization.CultureInfo.InvariantCulture)
                : scaled.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
            if (body.Contains(text + " " + word, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>
    /// 指定した出典を根拠にするパラメータを、その出典の本文と突き合わせる。
    /// </summary>
    /// <param name="otherBodies">
    /// その行が併記しているほかの出典の本文。**同じ行が複数の出典を挙げているとき、
    /// 片方に書いていない語でも、もう片方に書いていれば裏付けはある**。
    /// これを渡さないと「Surface Hub は S-17 側に書いてある」といった行が誤検知になる。
    /// </param>
    public static List<ValueCheck> Check(
        ParameterSheet sheet, string sourceId, string? body, Func<string, string?>? otherBodies = null)
    {
        var checks = new List<ValueCheck>();
        int sourceCol = sheet.SourceColumnIndex;
        if (sourceCol < 0) return checks;

        // 列名は成果物ごとに違う。「既定値／設定可能範囲・上限」が標準だが、Fabric と Dynamics 365 は
        // 「値・仕様／備考」、Windows 11 のレジストリ編は「既定値・本機値／意味・設定可能範囲」。
        // キーワードの並び順が優先されるので、狭い語を先に置く（「既定値」を「値」より先に）。
        int valueCol = IndexOf(sheet.Columns, "既定値", "値・仕様", "値");
        int rangeCol = IndexOf(sheet.Columns, "設定可能範囲", "上限", "内容", "備考");
        int nameCol = IndexOf(sheet.Columns, "パラメータ", "項目");

        foreach (var row in sheet.Rows)
        {
            var ids = row.Cell(sourceCol).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (!ids.Any(id => string.Equals(id, sourceId, StringComparison.OrdinalIgnoreCase))) continue;

            var check = new ValueCheck
            {
                ParameterId = row.Id,
                Name = nameCol >= 0 ? row.Cell(nameCol) : string.Empty,
                SourceId = sourceId,
                Value = valueCol >= 0 ? row.Cell(valueCol) : string.Empty,
                Range = rangeCol >= 0 ? row.Cell(rangeCol) : string.Empty,
            };
            check.Tokens.AddRange(Tokenize(check.Value));
            foreach (var t in Tokenize(check.Range))
            {
                if (!check.Tokens.Contains(t)) check.Tokens.Add(t);
            }

            if (string.IsNullOrEmpty(body)) check.Verdict = ValueVerdict.NoBody;
            else if (check.Tokens.Count == 0) check.Verdict = ValueVerdict.NoToken;
            else
            {
                var bodies = new List<string> { body };
                if (otherBodies is not null)
                {
                    foreach (var id in ids)
                    {
                        if (string.Equals(id, sourceId, StringComparison.OrdinalIgnoreCase)) continue;
                        var other = otherBodies(id);
                        if (!string.IsNullOrEmpty(other)) bodies.Add(other);
                    }
                }
                foreach (var t in check.Tokens)
                {
                    if (!bodies.Any(b => Contains(b, t))) check.Missing.Add(t);
                }
                check.Verdict = check.Missing.Count == 0 ? ValueVerdict.Match : ValueVerdict.Miss;
            }
            checks.Add(check);
        }
        return checks;
    }

    private static int IndexOf(IReadOnlyList<string> columns, params string[] keywords)
    {
        foreach (var k in keywords)
        {
            for (int i = 0; i < columns.Count; i++)
            {
                if (columns[i].Contains(k)) return i;
            }
        }
        return -1;
    }
}
