using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hkmp.Api.Server;
using HKMP.List.Shared;
using UnityEngine;
using C = HKMP.List.Shared.ListClientPacketId;
using S = HKMP.List.Shared.ListServerPacketId;
using Message = HKMP.List.Shared.IntegrationMessage;

namespace HKMP.List.Server;

public sealed partial class ListServerAddon
{
    internal readonly ListIntegrationStore Profile = new(Path.GetDirectoryName(typeof(ListServerAddon).Assembly.Location));
    internal bool Started => _api?.NetServer?.IsStarted == true;
    internal bool LoadedDefaults { get; private set; }
    private readonly Dictionary<ushort, Peer> peers = new();
    private readonly Dictionary<string, (ushort author, Message data)> changes = new();
    private string session;
    private float nextTick;
    private IntegrationRules rollback;
    private float deadline;
    private sealed class Peer
    {
        internal readonly PartBuffer Buffer = new();
        internal readonly Queue<(C kind, IntegrationPart part)> Input = new();
        internal readonly Queue<(S kind, IntegrationPart part)> Output = new();
        internal readonly Dictionary<string,Message> Results = new();
        internal float NextSend;
        internal float NextTrail, NextSpell;
        internal TrailStyle Trail;
        internal int Revision;
        internal bool Monitor;
        internal string Error;
        internal float Joined = Time.realtimeSinceStartup;
    }

    private void QueueFrame(ushort id, C kind, IntegrationPart part)
    {
        if (peers.TryGetValue(id, out var peer) && peer.Input.Count < 256) peer.Input.Enqueue((kind, part));
    }

    private void JoinIntegrations(IServerPlayer player)
    {
        EnsureSession();
        peers[player.Id] = new Peer();
        Snapshot(player.Id);
        if (IsLocalHostPlayer(player))
            foreach (var proposal in changes.Values) Send(player.Id, S.IntegrationProposal, proposal.data);
    }

    private void LeaveIntegrations(IServerPlayer player)
    {
        peers.Remove(player.Id);
        foreach (var id in peers.Keys) Send(id,S.Fun,new Message { Actor=player.Id });
        foreach (var key in changes.Where(c => c.Value.author == player.Id).Select(c => c.Key).ToArray())
        {
            changes.Remove(key);
            foreach (var host in Players.Where(IsLocalHostPlayer))
                Send(host.Id, S.IntegrationProposal, new Message { Id = key });
        }
    }

    private void EnsureSession()
    {
        if (session != null || !Started) return;
        session = Guid.NewGuid().ToString("N");
        if (ListMod.GlobalSettings?.SavedAdminSettings != null)
        {
            ApplyServerSettings(ListMod.GlobalSettings.SavedAdminSettings.Clone());
            LoadedDefaults = true;
        }
    }

    private void Send(ushort id, S kind, Message data)
    {
        if (!peers.TryGetValue(id, out var peer)) return;
        data.Session = session;
        if (data.Revision == 0) data.Revision = Profile.Revision;
        if (peer.Output.Count > 256) return;
        foreach (var part in IntegrationPart.Split(data)) peer.Output.Enqueue((kind, part));
    }

    private void Snapshot(ushort id)
    {
        Send(id, S.IntegrationSnapshot, new Message { Rules = Profile.Current, Fun=Fun, Text = Short(Profile.Error) });
    }

    private IServerPlayer[] Players => _api.ServerManager.Players.Where(p => p != null && peers.ContainsKey(p.Id)).ToArray();
    private static string Short(string text) => text?.Length > 180 ? text.Substring(0,180) : text;

    private void Broadcast(string text)
    {
        foreach (var id in peers.Keys)
            Send(id, S.IntegrationResult, new Message { Text = Short(text) });
    }

    internal void EditLocal(IntegrationRules rules, int revision)
    {
        if (Started) EnsureSession();
        if (Started && rollback != null) throw new InvalidOperationException("Wait for synchronization");
        var earlier = Profile.Current;
        if (Started && !rules.Protection.AllowPersonal && peers.Values.Any(p => !p.Monitor || p.Revision != Profile.Revision))
            throw new InvalidOperationException("InvincibilityMonitor is not ready on all clients");
        Profile.Save(rules, revision);
        if (!Started) return;
        if (!rules.Protection.AllowPersonal && peers.Count > 0)
        {
            rollback = earlier;
            deadline = Time.realtimeSinceStartup + 30;
        }
        changes.Clear();
        foreach (ushort id in peers.Keys) Snapshot(id);
    }

    private void PumpIntegrations()
    {
        try
        {
            if (!Started)
            {
                if (session != null)
                {
                    peers.Clear();
                    changes.Clear();
                    session = null;
                    if (rollback != null) Profile.Save(rollback, Profile.Revision);
                    rollback = null;
                    LoadedDefaults = false;
                }
                return;
            }
            EnsureSession();
            float now = Time.realtimeSinceStartup;
            foreach (var item in peers.ToArray())
            {
                var peer = item.Value;
                ushort id = item.Key;
                if (now >= nextTick) peer.Buffer.Expire();
                if (peer.Input.Count > 0)
                {
                    var frame = peer.Input.Dequeue();
                    try
                    {
                        var message = peer.Buffer.Add((int)frame.kind, frame.part);
                        if (message != null) Handle(id, frame.kind, message);
                    }
                    catch (Exception e) { Send(id, S.IntegrationResult, new Message { Text = Short(e.Message) }); }
                }
                if (peer.Output.Count > 0 && now >= peer.NextSend)
                {
                    var frame = peer.Output.Dequeue();
                    _sender.SendCollectionData(frame.kind, frame.part, id);
                    peer.NextSend = now + .045f;
                }
            }
            if (now < nextTick) return;
            nextTick = now + .5f;
            if (rollback != null)
            {
                if (peers.Values.All(p => p.Monitor && p.Revision == Profile.Revision)) rollback = null;
                else if (now > deadline || peers.Values.Any(p => p.Revision == Profile.Revision && !p.Monitor))
                {
                    Profile.Save(rollback, Profile.Revision);
                    rollback = null;
                    foreach (var id in peers.Keys) Snapshot(id);
                    Broadcast("Protection update failed. Previous profile restored");
                }
            }
            else if (!Profile.Current.Protection.AllowPersonal)
                foreach (var p in Players)
                    if (!peers[p.Id].Monitor && now - peers[p.Id].Joined > 30)
                    {
                        _api.ServerManager.SendMessage(p.Id, "InvincibilityMonitor required");
                        _api.ServerManager.DisconnectPlayer(p.Id, Hkmp.Networking.Packet.Data.DisconnectReason.Kicked);
                    }
        }
        catch (Exception e) { Debug.LogWarning("List server: " + e.Message); }
    }

    private void Handle(ushort id, C kind, Message m)
    {
        var player = _api.ServerManager.GetPlayer(id);
        var peer = peers[id];
        if (player == null) return;
        if (kind == C.IntegrationStatus && m.Request)
        {
            Snapshot(id);
            foreach (var entry in peers)
                if (entry.Key != id && entry.Value.Trail != null)
                    Send(id,S.Fun,new Message { Actor=entry.Key, Trail=entry.Value.Trail });
            return;
        }
        if (m.Session != session) return;
        if (kind == C.Fun) { HandleFun(player,peer,m); return; }
        if (kind == C.IntegrationStatus)
        {
            if (m.Revision != Profile.Revision) return;

            peer.Monitor = m.Monitor;
            peer.Revision = m.Revision;

            if (peer.Error != m.Text && !string.IsNullOrEmpty(m.Text))
                foreach (var host in Players.Where(IsLocalHostPlayer))
                    Send(host.Id, S.IntegrationResult, new Message { Text = Short(player.Username + " · " + m.Text) });
            peer.Error = m.Text;
            return;
        }

        if (string.IsNullOrWhiteSpace(m.Id)) return;
        if (peer.Results.TryGetValue(m.Id, out var previous))
        {
            Send(id, S.IntegrationResult, previous);
            return;
        }
        string request = m.Id;
        string result;
        bool accepted = false;
        try
        {
            if (m.Revision != Profile.Revision) { Snapshot(id); throw new InvalidOperationException("Profile changed. Reload"); }
            bool host = IsLocalHostPlayer(player);
            var rights = GetPermissionsForPlayer(player);
            bool direct = ListIntegrationStore.DirectAccess(host, IsAdminViewer(player), rights);
            result = "OK";
            if (kind == C.IntegrationChange && m.Rules != null)
            {
                if (direct) EditLocal(m.Rules, m.Revision);
                else
                {
                    if (changes.Count + _settingsProposals.Count >= ListProtocol.MaxSettingsProposals) throw new InvalidOperationException("Proposal limit");
                    var owner = Players.FirstOrDefault(IsLocalHostPlayer) ?? throw new InvalidOperationException("Host offline");
                    m.Id = Guid.NewGuid().ToString("N");
                    m.Text = player.Username;
                    changes[m.Id] = (id, m);
                    Send(owner.Id, S.IntegrationProposal, m);
                    result = "Sent to host";
                }
            }
            else if (kind == C.IntegrationDecision && host)
            {
                if (!changes.TryGetValue(m.Text ?? "", out var pending)) throw new InvalidOperationException("Expired");
                var author = _api.ServerManager.GetPlayer(pending.author);
                if (author == null || !IsAdminViewer(author) || !GetPermissionsForPlayer(author).CanChangeServerSettings) throw new UnauthorizedAccessException();
                if (m.Approve) EditLocal(pending.data.Rules, pending.data.Revision);
                changes.Remove(m.Text);
                Send(pending.author, S.IntegrationResult, new Message { Text = m.Approve ? "Approved" : "Rejected" });
                Send(id, S.IntegrationProposal, new Message { Id = m.Text });
            }
            else throw new UnauthorizedAccessException();
            accepted = true;
        }
        catch (Exception e) { result = Short(e.Message); }
        if (peer.Results.Count >= 128) peer.Results.Remove(peer.Results.Keys.First());
        var reply = new Message { Id = request, Text = result, Accepted = accepted };
        peer.Results[request] = reply;
        Send(id, S.IntegrationResult, reply);
    }

    internal void Shutdown()
    {
        if (_api == null) return;
        if (receiver != null)
        {
            foreach (ListClientPacketId kind in Enum.GetValues(typeof(ListClientPacketId)))
                receiver.DeregisterPacketHandler(kind);
            receiver = null;
        }
        _api.ServerManager.PlayerConnectEvent -= OnPlayerConnect;
        _api.ServerManager.PlayerDisconnectEvent -= OnPlayerDisconnect;
        _api.ServerManager.PlayerEnterSceneEvent -= OnPlayerEnterScene;
        _api.ServerManager.PlayerChatEvent -= OnPlayerChatEvent;
        if (_updateRunner != null) UnityEngine.Object.Destroy(_updateRunner.gameObject);
    }
}
