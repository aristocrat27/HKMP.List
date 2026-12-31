using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HKMP.List.UI;
using UnityEngine;
using Object = UnityEngine.Object;

namespace HKMP.List.Client.Skins;

internal sealed class SkinPackService : IDisposable
{
    internal static string SkinRoot(string dataPath) => Path.Combine(dataPath,"Managed","Mods","HKMP","Skins");
    private static string Root => SkinRoot(Application.platform == RuntimePlatform.OSXPlayer
        ? Path.Combine(Application.dataPath,"Resources","Data") : Application.dataPath);
    private SkinPackReader pack;
    private Task worker;
    private CancellationTokenSource cancel;
    private int index;
    private readonly Queue<KeyValuePair<byte,string>> missing = new();
    private bool checkedJournal;
    private bool previewsStarted;
    private float retryPreviews;
    private string failure;
    private enum Phase { Idle, Reading, Review, Installing, Applying, Restoring, Reverting }
    private Phase phase;
    internal bool Busy => phase != Phase.Idle;
    internal bool Review => phase == Phase.Review;
    internal volatile string Status = "";
    internal int Changed;
    internal string Conflicts => pack == null ? "" : string.Join(", ",pack.Changes.Where(c => c.Replace).Select(c => c.Id));

    private static IDictionary Map()
    {
        var manager = HkmpBridge.Get(ListMod.Instance.ClientAddon.Api.ClientManager, "_playerManager");
        var skins = HkmpBridge.Get(HkmpBridge.Get(manager,"_skinManager"),"_playerSkins") as IDictionary;
        if (skins == null || skins.IsReadOnly || skins.GetType().GetGenericArguments()[1].GetMethod("SetKnightTexture") == null)
            throw new NotSupportedException("HKMP skin map unavailable");
        return skins;
    }

    internal static byte[] Catalog() => Map().Keys.Cast<byte>().OrderBy(id => id).Prepend((byte)0).ToArray();

    internal void RefreshPreviews()
    {
        SkinThumbnails.Preload(pack.Work,Catalog(),true);
    }

    internal void Start()
    {
        if (Busy) return;
        Map();
        pack = new SkinPackReader(Root);
        missing.Clear();
        cancel = new CancellationTokenSource();
        var token = cancel.Token;
        Status = "Google Drive…";
        phase = Phase.Reading;
        worker = Task.Run(async () =>
        {
            pack.Init();
            string digest = await DriveArchiveClient.Download(pack.Archive, s => Status = s,token);
            pack.Read(token,s => Status = s);
            File.WriteAllText(pack.Archive + ".sha256",digest);
        },token);
        Changed++;
    }

    internal void Install(bool replace)
    {
        if (!Review) return;
        BeginInstall(replace);
    }

    private void BeginInstall(bool replace)
    {
        Status = "Installing…";
        phase = Phase.Installing;
        worker = Task.Run(() => pack.Install(replace, cancel.Token));
        Changed++;
    }

    internal void Cancel()
    {
        if (phase != Phase.Restoring && phase != Phase.Reverting) cancel?.Cancel();
    }

    private void Finish(string status)
    {
        try
        {
            if (pack != null)
            {
                if (File.Exists(pack.Archive)) File.Delete(pack.Archive);
                pack.Clean();
            }
        }
        catch (Exception e) { status += " · " + e.Message; }
        Status = status;
        worker = null;
        cancel?.Dispose();
        cancel = null;
        phase = Phase.Idle;
        Changed++;
    }

    private void Restore(string error)
    {
        failure = error;
        phase = Phase.Restoring;
        Status = "Rollback…";
        worker = Task.Run(pack.Restore);
    }

    internal void Pump(ListClientAddon addon)
    {
        if (addon?.Api == null) return;
        try
        {
            if (!checkedJournal && !Busy)
            {
                checkedJournal = true;
                pack ??= new SkinPackReader(Root);
                if (File.Exists(pack.Journal)) Restore("Recovered");
            }
            if (!previewsStarted && Time.unscaledTime>=retryPreviews)
            {
                try
                {
                    SkinThumbnails.Preload(pack.Work,Catalog());
                    previewsStarted=true;
                }
                catch (Exception) { retryPreviews=Time.unscaledTime+1f; }
            }
            SkinThumbnails.Pump(addon.Api);
            if (!Busy || worker != null && !worker.IsCompleted) return;
            if (worker != null)
            {
                worker.GetAwaiter().GetResult();
                worker = null;
            }
            cancel?.Token.ThrowIfCancellationRequested();
            if (phase == Phase.Reading)
            {
                var map = Map();
                foreach (var skin in pack.Installed)
                    if (!map.Contains(skin.Key)) missing.Enqueue(skin);
                if (pack.NeedsReview)
                {
                    Status = string.Format(Locale.Get("New {0}   ·   Replace {1}   ·   Installed {2}"),
                        pack.Changes.Count(c => !c.Replace),pack.Changes.Count(c => c.Replace),pack.Installed.Count);
                    phase = Phase.Review;
                    Changed++;
                    return;
                }
                if (pack.Changes.Count > 0) { BeginInstall(false); return; }
                index = 0;
                phase = Phase.Applying;
            }
            if (Review) return;
            if (phase == Phase.Installing || phase == Phase.Restoring)
            {
                index = 0;
                phase = phase == Phase.Restoring ? Phase.Reverting : Phase.Applying;
                ListSkinPreviewProvider.ClearSourceTextures();
            }
            if (phase == Phase.Applying && missing.Count > 0)
            {
                var skin = missing.Dequeue();
                Status = string.Format(Locale.Get("Loading skin #{0}"),skin.Key);
                Reload(skin.Key,skin.Value,addon);
                return;
            }
            if (index < pack.Changes.Count)
            {
                var c = pack.Changes[index++];
                Status = string.Format(Locale.Get("Loading skins   {0} / {1}"),index,pack.Changes.Count);
                Reload(c.Id, pack.Target(c), addon);
                return;
            }
            previewsStarted=false;
            bool unchanged = phase == Phase.Applying && pack.Changes.Count == 0 && !File.Exists(pack.Journal);
            if (!unchanged) File.Delete(pack.Journal);
            Finish(phase == Phase.Reverting ? failure : unchanged
                ? string.Format(Locale.Get("All skins installed ({0})"),pack.Installed.Count)
                : string.Format(Locale.CountFormat("Installed {0}",pack.Changes.Count),pack.Changes.Count));
        }
        catch (Exception e)
        {
            string error = cancel?.IsCancellationRequested == true ? "Cancelled" : e.GetBaseException().Message;
            if (phase == Phase.Restoring || phase == Phase.Reverting) Finish(error + " · " + pack.Work);
            else if ((phase == Phase.Installing || phase == Phase.Applying) && pack != null && File.Exists(pack.Journal))
            {
                cancel?.Dispose();
                cancel = null;
                Restore(error);
            }
            else Finish(error);
        }
    }

    private static Texture2D Load(string path)
    {
        var texture = new Texture2D(2,2,TextureFormat.RGBA32,false);
        try
        {
            if (!texture.LoadImage(File.ReadAllBytes(path), true)) throw new InvalidDataException(Path.GetFileName(path));
            return texture;
        }
        catch { Object.Destroy(texture); throw; }
    }

    private static void Reload(byte id, string folder, ListClientAddon addon)
    {
        var map = Map();
        object old = map[id];
        Texture2D knight = null, sprint = null;
        try
        {
            if (File.Exists(Path.Combine(folder,"Knight.png")))
            {
                var skin = Activator.CreateInstance(map.GetType().GetGenericArguments()[1],true);
                knight = Load(Path.Combine(folder,"Knight.png"));
                HkmpBridge.Call(skin,"SetKnightTexture",knight);
                string path = Path.Combine(folder,"Sprint.png");
                if (File.Exists(path))
                {
                    sprint = Load(path);
                    HkmpBridge.Call(skin,"SetSprintTexture",sprint);
                }
                map[id] = skin;
            }
            else map.Remove(id);
            addon.RefreshSkins();
            if (knight) SkinThumbnails.Prepare(addon.Api,id);
        }
        catch
        {
            if (old == null) map.Remove(id); else map[id] = old;
            if (knight != null) Object.Destroy(knight);
            if (sprint != null) Object.Destroy(sprint);
            throw;
        }
        if (old == null) return;
        foreach (var key in new[] { "KnightTexture","SprintTexture" })
            if (HkmpBridge.Get(old,key) is Texture texture && texture != null &&
                !map.Values.Cast<object>().Any(s => ReferenceEquals(HkmpBridge.Get(s,key), texture))) Object.Destroy(texture);
    }

    public void Dispose() => Cancel();
}
