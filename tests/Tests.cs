using System;
using System.IO;
using System.IO.Compression;
using System.Linq;

class Tests {
    static int passed;
    static void Check(bool ok, string name) {
        if (!ok) throw new Exception(name);
        Console.WriteLine("PASS " + name);
        passed++;
    }
    static void Reject(Action action, string name) {
        try { action(); }
        catch (InvalidDataException) { Check(true, name); return; }
        throw new Exception(name);
    }
    static string root, zip;
    static void Pack(string entry, int attrs = 0) {
        using (var z = new ZipArchive(File.Create(zip), ZipArchiveMode.Create)) {
            var file = z.CreateEntry(entry);
            file.ExternalAttributes = attrs;
            using (var w = new StreamWriter(file.Open())) w.Write("fixture");
        }
    }
    [STAThread]
    static int Main() {
        if (Environment.GetEnvironmentVariable("SHELF_TEST_LAUNCH")=="1")
            return Path.GetDirectoryName(typeof(Tests).Assembly.Location)==Environment.CurrentDirectory ? 0 : 1;
        root = Path.Combine(Path.GetTempPath(), "ShelfTests-" + Guid.NewGuid());
        Directory.CreateDirectory(root);
        try {
            Run();
            Console.WriteLine(passed + " tests passed");
            return 0;
        } catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { Directory.Delete(root, true); }
    }
    static void Run() {
        string games = Path.Combine(root, "games");
        var lib = new Library(games, Path.Combine(root, "data"));
        zip = Path.Combine(root, "d_001234.zip");
        Check(Library.Id("d_001234") == "d_001234", "leading zeros");
        Check(Library.Id("d_123_backup") == "" && Library.Id("d_１２") == "", "strict ID");
        Pack("サンプル/Game.exe");
        Check(lib.AcceptImport("d_001234",()=>false),"first install without prompt");
        int progress = 0;
        var first = lib.Install(zip,"d_001234",p=>progress=p);
        Check(progress==100 && first.Selected.Contains("サンプル"), "progress and Japanese file name");
        Check(first.Files.Count == 1 && File.Exists(zip) && File.Exists(first.Selected), "install and preserve ZIP");
        string old = first.Selected;
        Check(!lib.AcceptImport("d_001234",()=>false) && first.Selected==old && first.Files.Count==1,"cancel update");
        first.Favorite = true;
        lib.Save();
        Pack("更新/Game.exe");
        var next = lib.Install(zip,"d_001234",null);
        Check(next.Selected == old && next.Files.Count == 2 && File.Exists(old), "side by side update");
        next.Selected = next.Files.Single(x => x != old);
        lib.Save();
        lib = new Library(games,Path.Combine(root,"data"));
        lib.Scan(); lib.Scan();
        var game = lib.Items.Single();
        Check(game.Favorite && game.Selected == next.Selected && game.Files.Count == 2, "reload and rescan");
        game.Selected = old;
        Check(game.StartInfo().WorkingDirectory == Path.GetDirectoryName(old), "rollback launch directory");
        foreach (string bad in new[]{"../bad.exe","/bad.exe","C:/x.exe","x/../bad.exe","CON.txt","x.exe:ads","x./a.exe"}) {
            Pack(bad);
            Reject(()=>lib.Install(zip,game.Key,null), "reject " + bad);
        }
        Pack("link.exe", unchecked((int)0xA1FF0000));
        Reject(()=>lib.Install(zip,game.Key,null),"reject symlink");
        File.WriteAllText(zip,"not zip");
        Reject(()=>lib.Install(zip,game.Key,null),"corrupt ZIP");
        lib.Scan();
        Check(!File.Exists(Path.Combine(root,"bad.exe")) && game.Files.Count == 2, "failed imports isolated");
        lib.Remove(game);
        lib.Scan();
        Check(lib.Items.Count == 0 && File.Exists(old), "unregister without deleting");
        lib.Add(old).Favorite=true;
        lib.Scan();
        Check(lib.Items.Count == 1,"manual restore");
        string loose = Path.Combine(games,"No ID","game.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(loose));
        File.WriteAllText(loose,"test");
        lib.Scan();
        Check(lib.Items.Count == 2,"legacy folder");
        var legacy = lib.Items.Single(g=>g.Selected==loose);
        Check(!Shelf.Match(legacy,"No ID",true) && Shelf.Match(legacy,"no id",false), "filter by favorites and title");
        Check(Shelf.Match(lib.Find("d_001234")," 0012 ",true),"favorite ID search");
        MetadataTests(lib);
        Reject(()=>Library.Space(100,99),"insufficient disk space");
        Library.Space(100,100);
        Check(true,"exact disk space");
        Reject(()=>lib.Install(zip,"../outside",null),"invalid ID");
        Pack("readme.txt");
        Reject(()=>lib.Install(zip,"d_001234",null),"no executable");
        Pack("test.exe");
        byte[] bytes=File.ReadAllBytes(zip);
        int index=Enumerable.Range(0,bytes.Length-4).Single(i=>BitConverter.ToUInt32(bytes,i)==0x02014b50);
        bytes[index+16]^=1;
        File.WriteAllBytes(zip,bytes);
        Reject(()=>lib.Install(zip,"d_001234",null),"CRC mismatch");
        File.Delete(loose);
        try { legacy.StartInfo(); throw new Exception("missing launch target"); }
        catch (FileNotFoundException) { Check(true,"missing launch target"); }
        using (var window=new Shelf(lib)) {
            window.RefreshList(legacy);
            Check(window.Controls.Count>0,"window binding");
            using(var bitmap=new System.Drawing.Bitmap(window.Width,window.Height)) {
                window.RefreshList(lib.Find("d_001234"));
                window.DrawToBitmap(bitmap,window.ClientRectangle);
                var list=window.Controls.OfType<System.Windows.Forms.ListBox>().Single();
                Check(list.ItemHeight>=60 && list.SelectedItem==lib.Find("d_001234"),"thumbnail layout and selection");
            }
        }
        zip=Path.Combine(root,"d_777.zip");
        using (var z=new ZipArchive(File.Create(zip),ZipArchiveMode.Create))
        using (var dst=z.CreateEntry("Fixture.exe").Open())
        using (var src=File.OpenRead(typeof(Tests).Assembly.Location)) src.CopyTo(dst);
        var fixture=lib.Install(zip,"d_777",null);
        string original=fixture.Selected;
        lib.Install(zip,"d_777",null);
        foreach (var target in new[]{fixture.Files.Last(),original}) {
            fixture.Selected=target;
            var info=fixture.StartInfo();
            info.EnvironmentVariables["SHELF_TEST_LAUNCH"]="1";
            info.CreateNoWindow=true;
            using (var process=System.Diagnostics.Process.Start(info)) {
                Check(process.WaitForExit(5000) && process.ExitCode==0 && info.FileName==target,
                      target==original ? "launch old version" : "launch new version");
            }
        }
    }
    static void MetadataTests(Library lib) {
        var g=lib.Find("d_001234");
        g.Title="編集済み";
        g.Circle="架空制作";
        g.Release="2026/01/01";
        g.Genres="冒険, パズル";
        g.Tags="好き, 短編";
        using(var image=new System.Drawing.Bitmap(10,20))
        using(var stream=new MemoryStream()) {
            image.Save(stream,System.Drawing.Imaging.ImageFormat.Png);
            stream.Position=0;
            g.Cover=lib.Cache(stream);
        }
        lib.Save();
        string data=Path.Combine(root,"data");
        string path=Path.Combine(data,"library.json");
        string json=File.ReadAllText(path);
        Check(!json.Contains("\"Online\"") && !json.Contains("\"HasMetadata\""),"no download settings");
        // 旧版で通信設定が有効だったライブラリもそのまま開ける。
        File.WriteAllText(path,json.Insert(1,"\"Online\":true,").Replace("\"Title\":","\"HasMetadata\":true,\"Title\":"));
        var again=new Library(Path.Combine(root,"games"),data);
        again.Scan();
        var saved=again.Find(g.Key);
        Check(saved.Title==g.Title && saved.Circle==g.Circle && saved.Release==g.Release,"legacy manual metadata preserved");
        Check(Shelf.Match(saved,"パズル",false) && Shelf.Match(saved,"架空制作",false) && Shelf.Match(saved,"短編",false),"genre circle and tag search");
        using(var img=again.Picture(saved,50)) Check(img!=null && img.Height==img.Width*2,"local cover aspect");
        saved.Cover="00000000000000000000000000000000.jpg";
        Check(again.Picture(saved,100)==null,"missing image fallback");
    }
}
