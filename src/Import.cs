using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

sealed partial class Library {
    static string EntryPath(string name) {
        string path = name.Replace('/', '\\');
        if (path.EndsWith("\\")) path = path.Substring(0,path.Length-1);
        foreach (var part in path.Split('\\')) {
            if (part.Length == 0 || part.EndsWith(".") || part.EndsWith(" ") ||
                part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                Regex.IsMatch(part, @"^(CON|PRN|AUX|NUL|COM[0-9¹²³]|LPT[0-9¹²³]) *(?:\.|$)", RegexOptions.IgnoreCase))
                throw new InvalidDataException("ZIP内に安全に展開できないパスがあります。");
        }
        return path;
    }
    static readonly uint[] Table = Enumerable.Range(0,256).Select(i => {
        uint v = (uint)i;
        for (int bit=0; bit<8; bit++) v = (v >> 1) ^ ((v & 1)==0 ? 0u : 0xedb88320u);
        return v;
    }).ToArray();

    // .NET FrameworkのZipArchiveはCRCを検証しないため、中央ディレクトリから期待値を読む。
    static uint[] Checksums(Stream stream, int count) {
        var r = new BinaryReader(stream,Encoding.UTF8,true);
        stream.Position = Math.Max(0, stream.Length-65557);
        byte[] tail = r.ReadBytes(65557);
        for (int p=tail.Length-22; p>=0; p--) {
            if (BitConverter.ToUInt32(tail,p)!=0x06054b50 || p+22+BitConverter.ToUInt16(tail,p+20)!=tail.Length) continue;
            long start = BitConverter.ToUInt32(tail,p+16);
            if (start == uint.MaxValue) {
                stream.Position = stream.Length-tail.Length+p-20;
                if (r.ReadUInt32()!=0x07064b50) break;
                r.ReadUInt32();
                stream.Position = checked(r.ReadInt64()+48);
                start = r.ReadInt64();
            }
            stream.Position = start;
            uint[] values = new uint[count];
            for (int n=0; n<count; n++) {
                if (r.ReadUInt32()!=0x02014b50) throw new InvalidDataException("ZIPの管理情報が不正です。");
                stream.Position += 12;
                values[n] = r.ReadUInt32();
                stream.Position += 8;
                int skip = r.ReadUInt16()+r.ReadUInt16()+r.ReadUInt16();
                stream.Position += 12+skip;
            }
            return values;
        }
        throw new InvalidDataException("ZIPの形式を確認してください。");
    }
    internal static void Space(long size, long available) {
        if (size < 0 || size > available) throw new InvalidDataException("展開先の空き容量が足りません。");
    }
    static void Extract(string source, string stage, Action<int> progress) {
        using (var input = File.OpenRead(source))
        using (var zip = new ZipArchive(input, ZipArchiveMode.Read, true, Encoding.GetEncoding(932))) {
            long total = zip.Entries.Sum(e=>e.Length);
            Space(total,new DriveInfo(Path.GetPathRoot(stage)).AvailableFreeSpace);
            var checks = Checksums(input,zip.Entries.Count);
            long done = 0;
            int last = -1;
            byte[] buffer = new byte[81920];
            for (int i=0; i<zip.Entries.Count; i++) {
                var e = zip.Entries[i];
                string path = Path.Combine(stage,EntryPath(e.FullName));
                int attrs = e.ExternalAttributes;
                if ((attrs & 1024)!=0 || ((attrs >> 16) & 0xf000)==0xa000)
                    throw new InvalidDataException("リンクを含むZIPは取り込めません。");
                if (e.FullName.EndsWith("/") || e.FullName.EndsWith("\\")) {
                    Directory.CreateDirectory(path);
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                long remaining = e.Length;
                uint crc = uint.MaxValue;
                using (var src = e.Open())
                using (var dst = new FileStream(path,FileMode.CreateNew,FileAccess.Write)) {
                    int n;
                    while ((n = src.Read(buffer,0,buffer.Length)) > 0) {
                        remaining -= n;
                        if (remaining < 0) throw new InvalidDataException("ZIPのサイズが不正です。");
                        for (int j=0;j<n;j++) crc = Table[(crc ^ buffer[j]) & 255] ^ (crc >> 8);
                        dst.Write(buffer,0,n);
                        done += n;
                        int percent = (int)(done * 100.0 / total);
                        if (percent != last && progress != null) progress(percent);
                        last = percent;
                    }
                }
                if (remaining != 0 || ~crc != checks[i]) throw new InvalidDataException("ZIPの内容が破損しています。");
            }
        }
    }
    // 展開と検証が完了したディレクトリだけを公開する。既存版は上書きしない。
    internal Game Install(string source, string id, Action<int> progress) {
        if (Id(id)=="") throw new InvalidDataException("d_ と半角数字で作品IDを指定してください。");
        Directory.CreateDirectory(root);
        Regular(root);
        string parent = Path.Combine(root,id);
        string stage = Path.Combine(root,".shelf-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try {
            Extract(source,stage,progress);
            var files = Walk(stage).Select(p=>p.Substring(stage.Length+1)).ToArray();
            if (files.Length==0) throw new InvalidDataException("実行ファイルがありません。ゲーム本体のZIPを選んでください。");
            Directory.CreateDirectory(parent);
            Regular(parent);
            string date = Path.Combine(parent,DateTime.Today.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture));
            string dest = date;
            for (int n=2; Directory.Exists(dest) || File.Exists(dest); n++) dest = date+"-"+n;
            Directory.Move(stage,dest);
            state.Hidden.RemoveAll(k=>Names.Equals(k,id));
            var game = Merge(id,files.Select(f=>Path.Combine(dest,f)));
            Save();
            return game;
        } finally {
            if (Directory.Exists(stage)) Directory.Delete(stage,true);
        }
    }
}
