using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text.RegularExpressions;

sealed partial class Library {
    string Images { get { return Path.Combine(Path.GetDirectoryName(store),"covers"); } }
    static Bitmap Resize(Stream stream,int size) {
        using(var original=Image.FromStream(stream,false,true)) {
            if ((long)original.Width*original.Height>32000000)
                throw new InvalidDataException("画像の解像度が大きすぎます。");
            double ratio=Math.Min(1.0,(double)size/Math.Max(original.Width,original.Height));
            return new Bitmap(original,Math.Max(1,(int)(original.Width*ratio)),Math.Max(1,(int)(original.Height*ratio)));
        }
    }
    internal string Cache(Stream stream) {
        Directory.CreateDirectory(Images);
        string file=Guid.NewGuid().ToString("N")+".jpg";
        using(var bitmap=Resize(stream,1200)) bitmap.Save(Path.Combine(Images,file),ImageFormat.Jpeg);
        return file;
    }
    internal Bitmap Picture(Game g,int size) {
        if (g==null || !Regex.IsMatch(g.Cover??"",@"\A[a-f0-9]{32}\.jpg\z")) return null;
        try {
            using(var stream=File.OpenRead(Path.Combine(Images,g.Cover))) return Resize(stream,size);
        } catch (Exception e) {
            if (e is IOException || e is ArgumentException || e is UnauthorizedAccessException ||
                e is OutOfMemoryException || e is InvalidDataException) return null;
            throw;
        }
    }
}
