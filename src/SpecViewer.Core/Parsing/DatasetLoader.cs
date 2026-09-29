using System.Text.RegularExpressions;
using SpecViewer.Core.Model;

namespace SpecViewer.Core.Parsing;

/// <summary>調査結果フォルダ（技術仕様書＋パラメータシート＋出典一覧表）を探して読み込む。</summary>
public static class DatasetLoader
{
    private static readonly Regex SpecFile = new(@"^\d+_.*(technical_spec|_spec)\.html$", RegexOptions.IgnoreCase);
    private static readonly Regex ParamFile = new(@"^\d+_.*parameter_sheet\.html$", RegexOptions.IgnoreCase);
    private static readonly Regex SourceFile = new(@"^\d+_.*(source_list|sources)\.html$", RegexOptions.IgnoreCase);

    /// <summary>1 フォルダを調べ、3 点セットが見つかれば SpecFolder を返す。</summary>
    public static SpecFolder? Inspect(string folder)
    {
        if (!Directory.Exists(folder)) return null;

        var files = Directory.GetFiles(folder, "*.html").Select(Path.GetFileName)
            .Where(f => f is not null).Select(f => f!).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();

        var specs = files.Where(f => SpecFile.IsMatch(f)).ToList();
        var pars = files.Where(f => ParamFile.IsMatch(f)).ToList();
        var srcs = files.Where(f => SourceFile.IsMatch(f)).ToList();

        if (specs.Count == 0 && pars.Count == 0) return null;

        var result = new SpecFolder
        {
            Path = folder,
            DisplayName = ReadIndexTitle(folder) ?? Path.GetFileName(folder),
        };

        int setCount = Math.Max(specs.Count, Math.Max(pars.Count, srcs.Count));
        for (int i = 0; i < setCount; i++)
        {
            var set = new SpecSet
            {
                FolderPath = folder,
                SpecPath = i < specs.Count ? Path.Combine(folder, specs[i]) : null,
                ParameterPath = i < pars.Count ? Path.Combine(folder, pars[i]) : null,
                SourcePath = i < srcs.Count ? Path.Combine(folder, srcs[i]) : null,
            };
            set.Name = setCount == 1 ? result.DisplayName : $"{result.DisplayName}（第 {i + 1} 編）";
            result.Sets.Add(set);
        }
        return result;
    }

    /// <summary>親フォルダ配下を 1 階層だけ走査して、調査結果フォルダを列挙する。</summary>
    public static List<SpecFolder> Discover(string rootFolder)
    {
        var list = new List<SpecFolder>();
        if (!Directory.Exists(rootFolder)) return list;

        foreach (var dir in Directory.GetDirectories(rootFolder).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
        {
            var name = Path.GetFileName(dir);
            if (name.StartsWith('.') || name is "bin" or "obj" or "node_modules") continue;
            var folder = Inspect(dir);
            if (folder is not null) list.Add(folder);
        }
        return list;
    }

    /// <summary>セットの HTML を読み込む（既に読み込み済みなら何もしない）。</summary>
    public static SpecSet Load(SpecSet set, bool force = false)
    {
        if (set.IsLoaded && !force) return set;

        if (set.SpecPath is not null && File.Exists(set.SpecPath))
        {
            set.Spec = SpecParser.ParseFile(set.SpecPath);
        }
        if (set.ParameterPath is not null && File.Exists(set.ParameterPath))
        {
            set.Parameters = ParameterParser.ParseFile(set.ParameterPath);
        }
        if (set.SourcePath is not null && File.Exists(set.SourcePath))
        {
            set.Sources = SourceParser.ParseFile(set.SourcePath);
        }
        return set;
    }

    private static string? ReadIndexTitle(string folder)
    {
        var index = Path.Combine(folder, "index.html");
        if (!File.Exists(index)) return null;
        try
        {
            var title = SpecParser.ExtractTitle(File.ReadAllText(index));
            if (title.Length == 0) return null;
            return title.Replace(" 一式", string.Empty).Trim();
        }
        catch (IOException)
        {
            return null;
        }
    }
}
