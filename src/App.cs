using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

static class Program {
    [STAThread]
    static void Main() {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using (var guard = new Mutex(false,@"Local\DmmGameShelf")) {
            try { if (!guard.WaitOne(0)) { MessageBox.Show("すでに起動しています。"); return; } }
            catch (AbandonedMutexException) {}
            try {
                var lib = new Library(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"dmm-game"),
                    Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"..\data")));
                Application.Run(new Shelf(lib));
            } catch (Exception e) { MessageBox.Show(e.Message,"起動エラー"); }
            finally { guard.ReleaseMutex(); }
        }
    }
}

sealed partial class Shelf : Form {
    readonly Library lib;
    readonly TextBox search = new TextBox { Width=220 };
    readonly CheckBox favorites = new CheckBox { Text="お気に入りのみ", AutoSize=true };
    readonly ListBox list = new ListBox { Dock=DockStyle.Fill, IntegralHeight=false, BorderStyle=BorderStyle.None };
    readonly Label title = new Label { AutoEllipsis=true, Height=70, Dock=DockStyle.Top };
    readonly ComboBox paths = new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList, Dock=DockStyle.Top };
    readonly Label status = new Label { Dock=DockStyle.Bottom, Height=34 };
    readonly ProgressBar bar = new ProgressBar { Dock=DockStyle.Bottom, Height=6 };
    readonly Button star = new Button();
    readonly Panel details = new Panel { Dock=DockStyle.Right, Width=465, Padding=new Padding(20), BackColor=Color.White };
    bool busy;
    Game Current { get { return list.SelectedItem as Game; } }

    static Button ButtonFor(string label, Action click) {
        var b = new Button { Text=label,AutoSize=true,Height=36,FlatStyle=FlatStyle.Flat,BackColor=Color.White,Padding=new Padding(7,2,7,2) };
        b.FlatAppearance.BorderColor=Color.LightSteelBlue;
        b.Click += delegate { click(); };
        return b;
    }
    static Label Caption(string text) {
        return new Label { Text=text,AutoSize=true,Margin=new Padding(4,7,10,7) };
    }
    internal Shelf(Library library) {
        lib=library;
        Text="同人ゲーム管理   /   Game Shelf";
        Font=new Font("Yu Gothic UI",10);
        ForeColor=Color.FromArgb(29,48,72);
        BackColor=Color.FromArgb(239,244,249);
        Size=new Size(1030,650);
        MinimumSize=new Size(980,650);
        StartPosition=FormStartPosition.CenterScreen;
        Padding=new Padding(22);
        var tools=new FlowLayoutPanel { Dock=DockStyle.Top,Height=58 };
        var import=ButtonFor("＋  ZIPを取り込む",()=>Pick(true));
        import.BackColor=Color.FromArgb(18,99,107);
        import.ForeColor=Color.White;
        tools.Controls.AddRange(new Control[]{import,ButtonFor("ライブラリ更新",()=>Run(()=>{lib.Scan();return null;})),
            ButtonFor("ゲームを登録",()=>Pick(false)),Caption("ZIPファイルをここにドロップできます")});
        var filters=new FlowLayoutPanel { Dock=DockStyle.Top, Height=46 };
        filters.Controls.AddRange(new Control[]{Caption("検索"),search,favorites});
        var actions=new FlowLayoutPanel { Dock=DockStyle.Bottom,Height=115 };
        star.AutoSize=true;
        star.Click += delegate { Edit(g=>g.Favorite=!g.Favorite); };
        var play=ButtonFor("▶  ゲームを起動",Launch);
        play.BackColor=import.BackColor;
        play.ForeColor=Color.White;
        actions.Controls.AddRange(new Control[]{play,star,ButtonFor("作品情報を編集",EditInfo),ButtonFor("登録解除",Remove)});
        var hint=new Label { Text="起動先  •  版を選択すると保存されます",Dock=DockStyle.Top,Height=30 };
        title.Font=new Font(Font.FontFamily,15,FontStyle.Bold);
        paths.DropDownWidth=720;
        details.Controls.AddRange(new Control[]{paths,hint,title,actions});
        SetupInfo(filters);
        Controls.AddRange(new Control[]{list,details,filters,tools,status,bar});
        list.SelectedIndexChanged += delegate { ShowGame(); };
        list.DoubleClick += delegate { Launch(); };
        paths.SelectionChangeCommitted += delegate { Edit(g=>g.Selected=(string)paths.SelectedItem); };
        search.TextChanged += delegate { RefreshList(Current); };
        favorites.CheckedChanged += delegate { RefreshList(Current); };
        AllowDrop=true;
        DragEnter += delegate(object sender, DragEventArgs e) {
            if (!busy && Zip(e)!=null) e.Effect=DragDropEffects.Copy;
        };
        DragDrop += delegate(object sender, DragEventArgs e) {
            string file=Zip(e);
            if (!busy && file!=null) Import(file);
        };
        FormClosing += delegate(object sender,FormClosingEventArgs e) { if (busy) e.Cancel=true; };
        Shown += delegate { Run(()=>{lib.Scan();return null;}); };
    }
    static string Zip(DragEventArgs e) {
        var input=e.Data.GetData(DataFormats.FileDrop) as string[];
        return input!=null && input.Length==1 && input[0].EndsWith(".zip",StringComparison.OrdinalIgnoreCase) ? input[0] : null;
    }
    internal static bool Match(Game g,string term,bool onlyStars) {
        string fields=string.Join(" ",g.Title,g.Key,g.Circle,g.Genres,g.Tags);
        return (!onlyStars || g.Favorite) && fields.IndexOf(term.Trim(),StringComparison.OrdinalIgnoreCase)>=0;
    }
    internal void RefreshList(Game focus) {
        list.BeginUpdate();
        list.Items.Clear();
        foreach (var g in lib.Items.Where(x=>Match(x,search.Text,favorites.Checked) && MatchesField(x)).OrderBy(x=>x.Title))
            list.Items.Add(g);
        if (focus!=null && list.Items.Contains(focus)) list.SelectedItem=focus;
        else if (list.Items.Count>0) list.SelectedIndex=0;
        list.EndUpdate();
        ShowGame();
        status.Text=list.Items.Count+" 作品   /   全 "+lib.Items.Count+" 作品";
    }
    void ShowGame() {
        var g=Current;
        details.Enabled=g!=null;
        title.Text=g==null ? "作品を選択してください" : g.Title+"\n"+Library.Id(g.Key);
        paths.Items.Clear();
        DisplayInfo(g);
        if (g==null) return;
        star.Text=g.Favorite ? "★  お気に入り解除" : "☆  お気に入り";
        paths.Items.AddRange(g.Files.ToArray());
        paths.SelectedItem=g.Selected;
    }
    void Error(Exception e) { MessageBox.Show(this,e.Message,"処理を完了できませんでした",MessageBoxButtons.OK,MessageBoxIcon.Warning); }
    async void Run(Func<Game> work) {
        if (busy) return;
        busy=true;
        Enabled=false;
        status.Text="処理中…";
        Game focus=Current;
        try {
            var result=await Task.Run(work);
            if (result!=null) {
                focus=result;
                field.SelectedIndex=0;
                search.Clear();
                favorites.Checked=false;
            }
        } catch (Exception e) { Error(e); }
        finally {
            Enabled=true;
            busy=false;
            bar.Value=0;
            RefreshList(focus);
        }
    }
    void Pick(bool archive) {
        using (var dlg=new OpenFileDialog { Filter=archive ? "ZIP|*.zip" : "ゲーム|*.exe" }) {
            if (dlg.ShowDialog(this)!=DialogResult.OK) return;
            string file=dlg.FileName;
            if (archive) Import(file);
            else Run(()=>lib.Add(file));
        }
    }
    string Ask(string caption,string value,bool showIds=false) {
        using (var dialog=new Form { Text=caption,Font=Font,ClientSize=new Size(420,110),
                StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false }) {
            Control input;
            if (showIds) {
                var combo=new ComboBox { DropDownStyle=ComboBoxStyle.DropDown };
                combo.Items.AddRange(lib.Items.Select(g=>Library.Id(g.Key)).Where(k=>k!="").ToArray());
                input=combo;
            } else input=new TextBox();
            input.SetBounds(16,14,388,32);
            input.Text=value;
            var ok=new Button { Left=195,Top=60,Width=100,Height=32,Text="決定",DialogResult=DialogResult.OK };
            var cancel=new Button { Left=304,Top=60,Width=100,Height=32,Text="キャンセル",DialogResult=DialogResult.Cancel };
            dialog.Controls.AddRange(new Control[]{input,ok,cancel});
            dialog.AcceptButton=ok;
            dialog.CancelButton=cancel;
            return dialog.ShowDialog(this)==DialogResult.OK ? input.Text.Trim() : null;
        }
    }
    bool Confirm(string message) {
        return MessageBox.Show(this,message,Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
    }
    void Import(string file) {
        string id=Library.Id(Path.GetFileNameWithoutExtension(file));
        if (id=="") id=Ask("作品IDを選択または入力（例 d_001234）","",true);
        if (id==null) return;
        if (Library.Id(id)=="") { MessageBox.Show(this,"d_ と半角数字で入力してください。");return; }
        if (!lib.AcceptImport(id,()=>{
            return Confirm(id+" は登録済みです。別の版として追加しますか？\n旧版と現在の起動先は維持されます。");
        })) return;
        var progress=new Progress<int>(p=>{bar.Value=p;status.Text="展開中  "+p+"%";});
        Run(()=>lib.Install(file,id,((IProgress<int>)progress).Report));
    }
    void Edit(Action<Game> change) {
        var g=Current;
        if (g==null) return;
        try { change(g);lib.Save();RefreshList(g); }
        catch (Exception e) { Error(e); }
    }
    void Remove() {
        if (Confirm("一覧から登録を解除しますか？ ゲーム本体は残ります。"))
            Edit(g=>lib.Remove(g));
    }
    void Launch() {
        if (Current==null) return;
        if (Current.Selected==null) { paths.DroppedDown=true;return; }
        try { using (Process.Start(Current.StartInfo())) {} }
        catch (Exception e) { Error(e); }
    }
}
