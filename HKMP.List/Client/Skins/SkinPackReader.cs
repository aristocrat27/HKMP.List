using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Newtonsoft.Json;

namespace HKMP.List.Client.Skins;

internal sealed class SkinChange
{
    public byte Id;
    public string Folder;
    public bool Replace;
    public string Before, After;
    public string[] Extra = Array.Empty<string>();
}

internal sealed class SkinPackReader
{
    internal readonly string Root, Work;
    internal string Archive => Path.Combine(Work,"download.part");
    internal string Journal => Path.Combine(Work,"pending.json");
    internal readonly List<SkinChange> Changes = new();
    internal static readonly string[] Files = { "id.txt", "Knight.png", "Sprint.png" };
    internal readonly Dictionary<byte,string> Installed = new();
    internal bool NeedsReview => Changes.Any(c => c.Replace);
    internal SkinPackReader(string root)
    {
        Root = Path.GetFullPath(root);
        Work = Path.Combine(Path.GetDirectoryName(Root), "ListSkinPack");
    }

    private static string Safe(string segment)
    {
        if (string.IsNullOrWhiteSpace(segment) || segment.TrimEnd(' ','.') != segment ||
            segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            System.Text.RegularExpressions.Regex.IsMatch(segment, @"^(con|aux|prn|nul|com\d|lpt\d)(\.|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            throw new InvalidDataException("Unsafe ZIP path");
        return segment;
    }

    private static void Local(string path)
    {
        if ((Directory.Exists(path) || File.Exists(path)) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Linked file or directory: " + path);
    }

    internal static byte ReadId(string folder)
    {
        Local(folder);
        string path = Path.Combine(folder, Files[0]);
        Local(path);
        if (!File.Exists(path) || new FileInfo(path).Length > 32 ||
            !byte.TryParse(File.ReadAllText(path).Trim(), out byte id) || id == 0)
            throw new InvalidDataException("Invalid id.txt · " + Path.GetFileName(folder));
        return id;
    }

    private static string[] Names(SkinChange change)
    {
        foreach (string name in change.Extra)
            if (!Safe(name).EndsWith(".png",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Unsafe ZIP path");
        return Files.Concat(change.Extra).ToArray();
    }

    private static string Digest(string folder,string[] names)
    {
        Local(folder);
        using var hash = SHA256.Create();
        return string.Join(":", names.Select(name =>
        {
            string path = Path.Combine(folder,name);
            Local(path);
            if (!File.Exists(path)) return "-";
            using var stream = File.OpenRead(path);
            return Convert.ToBase64String(hash.ComputeHash(stream));
        }));
    }

    internal string Stage(byte id) => Path.Combine(Work,"new",id.ToString());
    internal string Old(byte id) => Path.Combine(Work,"old",id.ToString());
    internal string Target(SkinChange change) => Path.Combine(Root,Safe(change.Folder));

    internal void Init()
    {
        Local(Root);
        Local(Work);
        Directory.CreateDirectory(Work);
        Directory.CreateDirectory(Root);
        foreach (var path in new[] { Archive, Archive + ".sha256", Journal, Path.Combine(Work,"old"), Path.Combine(Work,"new") }) Local(path);
        if (File.Exists(Journal)) throw new IOException("Recover pending installation first");
        if (new DriveInfo(Path.GetPathRoot(Work)).AvailableFreeSpace < 3500L * 1048576) throw new IOException("Need 3.5 GiB free");
    }

    internal void Read(CancellationToken token, Action<string> progress)
    {
        Installed.Clear();
        Changes.Clear();
        var local = new Dictionary<byte,string>();
        foreach (var dir in Directory.GetDirectories(Root))
        {
            Local(dir);
            if (!File.Exists(Path.Combine(dir,"id.txt"))) continue;
            byte id = ReadId(dir);
            if (local.ContainsKey(id)) throw new IOException("Duplicate local ID " + id);
            local[id] = dir;
        }
        using var stream = File.OpenRead(Archive);
        if (stream.Length > DriveArchiveClient.MaxBytes || stream.ReadByte() != 80 || stream.ReadByte() != 75)
            throw new InvalidDataException("Not a ZIP file");
        stream.Position = 0;
        using var zip = new ZipArchive(stream,ZipArchiveMode.Read,false,Encoding.UTF8);
        if (zip.Entries.Count > 4096) throw new InvalidDataException("Too many files");
        var groups = new Dictionary<string,Dictionary<string,ZipArchiveEntry>>(StringComparer.OrdinalIgnoreCase);
        string prefix = null;
        long total = 0;
        foreach (var entry in zip.Entries)
        {
            token.ThrowIfCancellationRequested();
            string path = entry.FullName.Replace('\\','/');
            var parts = path.TrimEnd('/').Split('/').Select(Safe).ToArray();
            if (parts.Length > 3 || ((entry.ExternalAttributes >> 16) & 0xf000) == 0xa000 || (entry.ExternalAttributes & 1024) != 0 ||
                entry.Length < 0 || entry.Length > 64L << 20 || (total += entry.Length) > 3L << 30)
                throw new InvalidDataException("Invalid ZIP entry");
            if (path.EndsWith("/")) continue;
            var file = Files.FirstOrDefault(f => string.Equals(f,parts.Last(),StringComparison.OrdinalIgnoreCase));
            if (file == null && parts.Last().EndsWith(".png",StringComparison.OrdinalIgnoreCase)) file = parts.Last();
            if (file == null) continue;
            if (parts.Length < 2) throw new InvalidDataException("Missing skin folder");
            string wrapper = parts.Length == 3 ? parts[0] : "";
            if (prefix != null && prefix != wrapper) throw new InvalidDataException("Mixed roots");
            prefix = wrapper;
            string name = parts[parts.Length - 2];
            if (!groups.TryGetValue(name, out var entries)) groups[name] = entries = new(StringComparer.OrdinalIgnoreCase);
            if (entries.ContainsKey(file)) throw new InvalidDataException("Duplicate file · " + name);
            entries[file] = entry;
        }
        if (groups.Count == 0 || groups.Count > 255) throw new InvalidDataException("Skin count");
        var ids = new HashSet<byte>();
        var buffer = new byte[131072];
        foreach (var group in groups)
        {
            var entries = group.Value;
            if (!entries.ContainsKey("Knight.png")) throw new InvalidDataException("Missing ID or atlas · " + group.Key);
            string rawId;
            if (entries.TryGetValue("id.txt",out var number))
            {
                if (number.Length > 32) throw new InvalidDataException("Invalid id.txt · " + group.Key);
                using var reader = new StreamReader(number.Open());
                var chars = new char[33];
                int length = reader.ReadBlock(chars,0,chars.Length);
                if (length > 32) throw new InvalidDataException("Invalid id.txt · " + group.Key);
                rawId = new string(chars,0,length).Trim();
            }
            else rawId = group.Key.Split('.')[0];
            if (!byte.TryParse(rawId,out var id) || id == 0 || !ids.Add(id))
                throw new InvalidDataException("Invalid or duplicate ID · " + group.Key);
            progress(string.Format(UI.Locale.Get("Checking skins   {0} / {1}"),ids.Count,groups.Count));
            string stage = Stage(id);
            Local(stage);
            Directory.CreateDirectory(stage);
            var change = new SkinChange { Id = id, Extra = entries.Keys.Except(Files).ToArray() };
            var names = Names(change);
            foreach (var file in names)
            {
                string output = Path.Combine(stage,file);
                Local(output);
                if (File.Exists(output)) File.Delete(output);
                if (!entries.TryGetValue(file,out var entry))
                {
                    if (file == "id.txt") File.WriteAllText(output,id.ToString());
                    continue;
                }
                using var source = entry.Open();
                using var dest = File.Create(output);
                int count;
                while ((count = source.Read(buffer,0,buffer.Length)) > 0)
                {
                    token.ThrowIfCancellationRequested();
                    if (dest.Length + count > entry.Length) throw new InvalidDataException("ZIP overflow");
                    dest.Write(buffer,0,count);
                }
                if (dest.Length != entry.Length) throw new InvalidDataException("Truncated ZIP");
                if (file == "id.txt") continue;
                dest.Position = 0;
                using var png = new BinaryReader(dest,Encoding.UTF8,true);
                if (dest.Length < 45 || png.ReadUInt64() != 0x0a1a0a0d474e5089UL || BigEndian(png) != 13 ||
                    png.ReadUInt32() != 0x52444849)
                    throw new InvalidDataException("Invalid atlas · " + group.Key);
                uint width = BigEndian(png), height = BigEndian(png);
                if (width == 0 || height == 0 || width > 16384 || height > 16384 ||
                    file == "Knight.png" && (width != 4096 || height != 4096) ||
                    file == "Sprint.png" && (width != 512 || height != 1024))
                    throw new InvalidDataException("Invalid atlas · " + group.Key);
                VerifyChunks(png, buffer, token);
            }
            if (ReadId(stage) != id) throw new InvalidDataException("ID mismatch");
            bool replace = local.TryGetValue(id,out string target);
            target ??= Path.Combine(Root,group.Key);
            if (!replace && Directory.Exists(target)) target = Path.Combine(Root,"List-" + id);
            if (!replace && Directory.Exists(target)) throw new IOException("Folder occupied · " + id);
            change.Folder = Path.GetFileName(target);
            change.Replace = replace;
            change.Before = Digest(target,names);
            change.After = Digest(stage,names);
            if (change.Before == change.After) Installed[id] = target;
            else Changes.Add(change);
        }
    }

    private static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(i =>
    {
        uint value = (uint)i;
        for (int j = 0; j < 8; ++j)
            value = (value >> 1) ^ ((value & 1) != 0 ? 0xedb88320U : 0);
        return value;
    }).ToArray();

    private static uint BigEndian(BinaryReader reader) =>
        (uint)System.Net.IPAddress.NetworkToHostOrder(reader.ReadInt32());

    private static void VerifyChunks(BinaryReader reader, byte[] buffer, CancellationToken token)
    {
        var stream = reader.BaseStream;
        stream.Position = 8;
        bool hasData = false;
        while (stream.Position + 12 <= stream.Length)
        {
            long length = BigEndian(reader);
            if (length + 8 > stream.Length - stream.Position) throw new InvalidDataException("Truncated PNG");
            var type = reader.ReadUInt32();
            if (type == 0x54414449 && length > 0) hasData = true;
            stream.Position -= 4;
            uint crc = uint.MaxValue;
            for (long left = length + 4; left > 0;)
            {
                token.ThrowIfCancellationRequested();
                int n = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, left));
                if (n == 0) throw new EndOfStreamException();
                for (int i = 0; i < n; i++) crc = (crc >> 8) ^ CrcTable[(crc ^ buffer[i]) & 255];
                left -= n;
            }
            if (~crc != BigEndian(reader)) throw new InvalidDataException("PNG checksum failed");
            if (type == 0x444e4549 && length == 0 && hasData && stream.Position == stream.Length) return;
        }
        throw new InvalidDataException("Incomplete PNG");
    }

    internal void Clean()
    {
        if (File.Exists(Journal)) return;
        Local(Work);
        if (!Directory.Exists(Path.Combine(Work,"new"))) return;
        Local(Path.Combine(Work,"new"));
        foreach (var change in Directory.EnumerateDirectories(Path.Combine(Work,"new")))
        {
            if (!byte.TryParse(Path.GetFileName(change), out var id) || change != Stage(id)) continue;
            Local(change);
            foreach (string path in Directory.EnumerateFiles(change))
            {
                if (!path.EndsWith(".png",StringComparison.OrdinalIgnoreCase) && Path.GetFileName(path) != "id.txt") continue;
                Local(path);
                File.Delete(path);
            }
            if (!Directory.EnumerateFileSystemEntries(change).Any()) Directory.Delete(change);
        }
    }

    internal void Install(bool replace, CancellationToken token)
    {
        Changes.RemoveAll(c => c.Replace && !replace);
        if (Changes.Select(c => c.Folder).Distinct(StringComparer.OrdinalIgnoreCase).Count() != Changes.Count)
            throw new IOException("Duplicate destination");
        foreach (var c in Changes)
        {
            token.ThrowIfCancellationRequested();
            string dst = Target(c);
            var names = Names(c);
            if (Digest(dst,names) != c.Before || Digest(Stage(c.Id),names) != c.After) throw new IOException("Skin changed");
            Local(Old(c.Id));
            Directory.CreateDirectory(Old(c.Id));
            Copy(dst,Old(c.Id),names);
        }
        string temp = Journal + ".tmp";
        Local(temp);
        var journal = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(Changes));
        if (journal.Length > 262144) throw new InvalidDataException("Journal size");
        File.WriteAllBytes(temp,journal);
        File.Move(temp,Journal);
        foreach (var c in Changes)
        {
            token.ThrowIfCancellationRequested();
            Copy(Stage(c.Id),Target(c),Names(c));
        }
    }

    private static void Copy(string from,string to,string[] names)
    {
        Local(from);
        Local(to);
        Directory.CreateDirectory(to);
        foreach (var name in names)
        {
            string src = Path.Combine(from,name), dst = Path.Combine(to,name);
            Local(src);
            Local(dst);
            if (!File.Exists(src))
            {
                if (File.Exists(dst)) File.Delete(dst);
                continue;
            }
            string temp = dst + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.Copy(src,temp);
                if (File.Exists(dst)) File.Replace(temp,dst,null);
                else File.Move(temp,dst);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }

    internal void Restore()
    {
        if (!File.Exists(Journal)) return;
        Local(Root);
        Local(Work);
        Local(Path.Combine(Work,"old"));
        Local(Journal);
        if (new FileInfo(Journal).Length > 262144) throw new InvalidDataException("Journal size");
        var list = JsonConvert.DeserializeObject<SkinChange[]>(File.ReadAllText(Journal));
        foreach (var c in list)
        {
            string dst = Target(c);
            var names = Names(c);
            if (c.Id == 0 || Digest(Old(c.Id),names) != c.Before) throw new IOException("Check backup · " + Old(c.Id));
            string current = Digest(dst,names);
            if (current != c.Before)
            {
                var before = c.Before.Split(':');
                var after = c.After.Split(':');
                var files = current.Split(':');
                if (before.Length != names.Length || after.Length != names.Length ||
                    files.Where((value,i) => value != before[i] && value != after[i]).Any())
                    throw new IOException("Check modified skin · " + dst);
                Copy(Old(c.Id),dst,names);
            }
            if (!c.Replace && Directory.Exists(dst) && !Directory.EnumerateFileSystemEntries(dst).Any()) Directory.Delete(dst);
        }
        Changes.Clear();
        Changes.AddRange(list);
    }
}
