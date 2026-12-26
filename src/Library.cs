using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

sealed class Game {
    public string Key { get; set; }
    public string Title { get; set; }
    public string Circle { get; set; }
    public string Genres { get; set; }
    public string Tags { get; set; }
    public string Release { get; set; }
    public string Cover { get; set; }
    public string Selected { get; set; }
    public bool Favorite { get; set; }
    public List<string> Files { get; set; }
    public Game() { Files = new List<string>(); }

    // 起動操作は呼び出し側に限定する。消失した実行ファイルは再指定を求める。
    internal ProcessStartInfo StartInfo() {
        if (!Files.Contains(Selected, StringComparer.OrdinalIgnoreCase) ||
            !Library.Exe(Selected) || !File.Exists(Selected))
            throw new FileNotFoundException("起動先がありません。起動先を選び直してください。");
        return new ProcessStartInfo(Selected) {
            WorkingDirectory = Path.GetDirectoryName(Selected), UseShellExecute = false
        };
    }
    public override string ToString() { return (Favorite ? "★  " : "     ") + Title; }
}

sealed class Catalog {
    public List<Game> Games { get; set; }
    public List<string> Hidden { get; set; }
    public Catalog() { Games = new List<Game>(); Hidden = new List<string>(); }
}

sealed partial class Library {
    readonly string root, store;
    readonly Catalog state;
    static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
    internal List<Game> Items { get { return state.Games; } }
    internal Library(string folder, string data) {
        root = Path.GetFullPath(folder);
        Directory.CreateDirectory(data);
        store = Path.Combine(data, "library.json");
        state = File.Exists(store) ? new JavaScriptSerializer().Deserialize<Catalog>(File.ReadAllText(store)) : new Catalog();
        if (state == null || state.Games == null || state.Hidden == null)
            throw new InvalidDataException("管理データを読み込めません。");
    }
    internal void Save() {
        string temp = store + ".tmp";
        File.WriteAllText(temp, new JavaScriptSerializer().Serialize(state));
        if (File.Exists(store)) File.Replace(temp, store, null);
        else File.Move(temp, store);
    }
    internal static string Id(string name) {
        return Regex.IsMatch(name, @"\Ad_[0-9]+\z") ? name : "";
    }
    internal static bool Exe(string file) {
        return Names.Equals(Path.GetExtension(file), ".exe");
    }
    internal static void Regular(string path) {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("リンク先への書き込みはできません。");
    }
    internal Game Find(string key) {
        return Items.FirstOrDefault(g => Names.Equals(g.Key, key));
    }
    internal bool AcceptImport(string key, Func<bool> confirm) {
        if (Id(key)=="") throw new InvalidDataException("作品IDが不正です。");
        return (Find(key)==null && !Directory.Exists(Path.Combine(root,key))) || confirm();
    }
    // 作品IDのない既存作品は直下のフォルダ単位、管理外の手動登録はファイル単位。
    string KeyFor(string file) {
        string prefix = root + Path.DirectorySeparatorChar;
        if (!file.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)) return file;
        string[] parts = file.Substring(prefix.Length).Split(Path.DirectorySeparatorChar);
        return parts.Length == 1 ? file : parts[0];
    }
    Game Merge(string key, IEnumerable<string> paths) {
        var game = Find(key);
        if (game == null) {
            string title = Path.IsPathRooted(key) ? Path.GetFileNameWithoutExtension(key) : key;
            if (Id(key)!="") {
                string first = paths.First();
                string folder = Path.GetFileName(Path.GetDirectoryName(first));
                if (folder!=key && !Regex.IsMatch(folder,@"^\d{4}-\d{2}-\d{2}(-\d+)?$")) title=folder;
            }
            game = new Game { Key = key, Title = title };
            Items.Add(game);
        }
        foreach (var path in paths)
            if (!game.Files.Contains(path, Names)) game.Files.Add(path);
        if (game.Selected == null && game.Files.Count == 1) game.Selected = game.Files[0];
        return game;
    }
    internal Game Add(string file) {
        file = Path.GetFullPath(file);
        if (!Exe(file) || !File.Exists(file)) throw new FileNotFoundException("実行ファイルを選んでください。");
        string key = KeyFor(file);
        state.Hidden.RemoveAll(k => Names.Equals(k,key));
        var game = Merge(key, new[]{file});
        game.Selected = file;
        Save();
        return game;
    }
    internal void Remove(Game game) {
        state.Hidden.Add(game.Key);
        Items.Remove(game);
        Save();
    }
    static IEnumerable<string> Walk(string folder) {
        foreach (string path in Directory.EnumerateFileSystemEntries(folder)) {
            var flags = File.GetAttributes(path);
            if ((flags & FileAttributes.ReparsePoint) != 0) continue;
            if ((flags & FileAttributes.Directory) != 0) {
                if (Path.GetFileName(path).StartsWith(".shelf-",StringComparison.OrdinalIgnoreCase)) continue;
                foreach (string nested in Walk(path)) yield return nested;
            } else if (Exe(path)) yield return path;
        }
    }
    internal void Scan() {
        if (!Directory.Exists(root)) return;
        foreach (var group in Walk(root).GroupBy(KeyFor, Names)) {
            if (state.Hidden.Contains(group.Key, Names)) continue;
            var game = Merge(group.Key, group);
            game.Files.RemoveAll(f => !File.Exists(f) && !Names.Equals(f,game.Selected));
        }
        Save();
    }
}
