using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

sealed partial class Shelf {
    readonly PictureBox cover=new PictureBox { Dock=DockStyle.Left, Width=175, SizeMode=PictureBoxSizeMode.Zoom,BackColor=Color.WhiteSmoke };
    readonly Label info=new Label { Dock=DockStyle.Fill,Padding=new Padding(12),AutoEllipsis=true,UseMnemonic=false };
    readonly ComboBox field=new ComboBox { Width=112,DropDownStyle=ComboBoxStyle.DropDownList };

    bool MatchesField(Game g) {
        if (field.SelectedIndex<=0) return true;
        string value=field.SelectedIndex==1 ? g.Circle : field.SelectedIndex==2 ? g.Genres : g.Tags;
        return (value??"").IndexOf(search.Text.Trim(),StringComparison.OrdinalIgnoreCase)>=0;
    }

    void SetupInfo(FlowLayoutPanel filters) {
        var panel=new Panel { Dock=DockStyle.Fill,Padding=new Padding(0,14,0,14) };
        panel.Controls.AddRange(new Control[]{info,cover});
        details.Controls.Add(panel);
        panel.BringToFront();
        title.UseMnemonic=false;
        field.Items.AddRange(new[]{"すべて","サークル","ジャンル","タグ"});
        field.SelectedIndex=0;
        filters.Controls.Add(field);
        filters.Controls.SetChildIndex(field,1);
        field.SelectedIndexChanged+=delegate { RefreshList(Current); };
        list.DrawMode=DrawMode.OwnerDrawFixed;
        list.ItemHeight=62;
        list.DrawItem+=DrawGame;
        Disposed+=delegate { if (cover.Image!=null) cover.Image.Dispose(); };
    }
    void DisplayInfo(Game game) {
        var old=cover.Image;
        cover.Image=lib.Picture(game,480);
        if (old!=null) old.Dispose();
        info.Text=game==null ? "" : (cover.Image==null ? "画像なし\n":"")+
            "サークル　"+(game.Circle??"")+"\n発売日　"+(game.Release??"")+
            "\nジャンル　"+(game.Genres??"")+"\nタグ　"+(game.Tags??"");
    }
    void DrawGame(object sender,DrawItemEventArgs e) {
        if (e.Index<0 || e.Index>=list.Items.Count) return;
        Game g=(Game)list.Items[e.Index];
        e.DrawBackground();
        int x=e.Bounds.Left+6,y=e.Bounds.Top+5;
        using(var pic=lib.Picture(g,52)) {
            if (pic==null) e.Graphics.FillRectangle(Brushes.Gainsboro,x,y,52,52);
            else e.Graphics.DrawImageUnscaled(pic,x+(52-pic.Width)/2,y+(52-pic.Height)/2);
        }
        var flags=TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine;
        TextRenderer.DrawText(e.Graphics,g.ToString(),Font,new Rectangle(x+60,y,e.Bounds.Width-70,26),e.ForeColor,flags);
        TextRenderer.DrawText(e.Graphics,(g.Circle??"")+"  "+Library.Id(g.Key),Font,
            new Rectangle(x+68,y+26,e.Bounds.Width-80,25),e.ForeColor,flags);
        e.DrawFocusRectangle();
    }
    void EditInfo() {
        var game=Current;
        using(var dialog=new Form { Text="作品情報を編集",Font=Font,ClientSize=new Size(540,415),
                StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false }) {
            string[] names={"タイトル","サークル・メーカー","発売日","ジャンル","タグ（複数可）"};
            string[] values={game.Title,game.Circle,game.Release,game.Genres,game.Tags};
            var fields=new TextBox[names.Length];
            for(int i=0;i<names.Length;i++) {
                dialog.Controls.Add(new Label { Text=names[i],Left=18,Top=24+i*48,Width=148 });
                fields[i]=new TextBox { Text=values[i],Left=171,Top=20+i*48,Width=350,MaxLength=512 };
                dialog.Controls.Add(fields[i]);
            }
            string image=null;
            var file=new Label { Left=18,Top=306,Width=500,AutoEllipsis=true,Text="現在の画像を維持" };
            var pick=ButtonFor("画像を選択",()=>{
                using(var chooser=new OpenFileDialog { Filter="画像|*.jpg;*.jpeg;*.png;*.bmp" }) {
                    if (chooser.ShowDialog(dialog)==DialogResult.OK) {
                        image=chooser.FileName;
                        file.Text=Path.GetFileName(image);
                    }
                }
            });
            pick.Location=new Point(18,260);
            var clear=ButtonFor("画像を解除",()=>{image="";file.Text="画像なし";});
            clear.Location=new Point(170,260);
            var save=ButtonFor("保存",()=>{
                if (string.IsNullOrWhiteSpace(fields[0].Text)) { fields[0].Focus();return; }
                try {
                    string cached=game.Cover;
                    if (image=="") cached=null;
                    else if (image!=null) using(var src=File.OpenRead(image)) cached=lib.Cache(src);
                    game.Title=fields[0].Text.Trim();
                    game.Circle=fields[1].Text.Trim();
                    game.Release=fields[2].Text.Trim();
                    game.Genres=fields[3].Text.Trim();
                    game.Tags=fields[4].Text.Trim();
                    game.Cover=cached;
                    lib.Save();
                    dialog.DialogResult=DialogResult.OK;
                } catch(Exception e) { MessageBox.Show(dialog,e.Message,"保存エラー"); }
            });
            save.Location=new Point(320,354);
            var cancel=ButtonFor("キャンセル",()=>dialog.Close());
            cancel.Location=new Point(412,354);
            dialog.Controls.AddRange(new Control[]{pick,clear,file,save,cancel});
            dialog.CancelButton=cancel;
            if (dialog.ShowDialog(this)==DialogResult.OK) RefreshList(game);
        }
    }
}
