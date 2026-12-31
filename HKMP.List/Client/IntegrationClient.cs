using System;
using System.Collections.Generic;
using HKMP.List.Client.Hunt;
using HKMP.List.Shared;
using UnityEngine;
using C = HKMP.List.Shared.ListClientPacketId;
using S = HKMP.List.Shared.ListServerPacketId;
using M = HKMP.List.Shared.IntegrationMessage;

namespace HKMP.List.Client;

public sealed partial class ListClientAddon
{
    internal readonly InvincibilityBridge Monitor = new();
    internal readonly HkmpBridge Hosting = new();
    internal readonly HuntRuntime Hunt = new();
    internal readonly FunRuntime Fun = new();
    private bool publishTrail;
    private float trailAt;
    internal void TrailChanged()
    {
        publishTrail = true;
        trailAt = Time.realtimeSinceStartup + .18f;
    }
    internal readonly Dictionary<string,M> Proposals = new();
    internal M Snapshot { get; private set; }
    internal string Notice = "";
    internal int Changed;
    internal string ProfileResultId;
    internal bool ProfileAccepted;
    private string profileRequest;
    private PartBuffer buffer = new();
    private readonly Queue<(S kind, IntegrationPart part)> incoming = new();
    private readonly Queue<(C kind, IntegrationPart part)> outgoing = new();
    private bool _needSnapshot = true;
    private float nextSend, requested, check;
    private float nextMonitorInit;

    private void QueueFrame(S kind, IntegrationPart frame)
    {
        if (incoming.Count < 256) incoming.Enqueue((kind, frame));
    }

    private void ClearIntegrations()
    {
        incoming.Clear();
        outgoing.Clear();
        buffer = new PartBuffer();
        Snapshot = null;
        ProfileResultId = profileRequest = null;
        _needSnapshot = true;
        Proposals.Clear();
        Fun.Dispose();
        publishTrail = false;
        Hunt.Dispose();
        Monitor.Dispose();
        Changed++;
        Notice = "";
    }

    internal void Send(C kind, M m)
    {
        EnsureConnected();
        m.Session = Snapshot?.Session;
        if (m.Revision == 0) m.Revision = Snapshot?.Revision ?? 0;
        if (kind == C.IntegrationDecision || kind == C.IntegrationChange) m.Id = Guid.NewGuid().ToString("N");
        if (outgoing.Count > 256) throw new InvalidOperationException("Queue full");
        foreach (var part in IntegrationPart.Split(m)) outgoing.Enqueue((kind, part));
        if (kind == C.IntegrationChange) profileRequest = m.Id;
    }

    internal void PumpIntegrations(bool menuOpen)
    {
        try
        {
            Hosting.Pump();
            if (Time.realtimeSinceStartup >= nextMonitorInit)
                nextMonitorInit = Monitor.Available() ? float.PositiveInfinity : Time.realtimeSinceStartup + 5;
            if (!IsConnected) return;
            float now = Time.realtimeSinceStartup;
            if (incoming.Count != 0)
            {
                var frame = incoming.Dequeue();
                var m = buffer.Add((int)frame.kind, frame.part);
                if (m != null) Receive(frame.kind, m);
            }
            if (now > check)
            {
                check = now + 1;
                if (buffer.Expire() || Snapshot == null && now > requested + 8) _needSnapshot = true;
            }
            if (_needSnapshot)
            {
                _needSnapshot = false;
                requested = now;
                Send(C.IntegrationStatus, new M { Request = true });
            }
            if (outgoing.Count > 0 && now >= nextSend)
            {
                var part = outgoing.Dequeue();
                _sender.SendCollectionData(part.kind, part.part);
                nextSend = now + .045f;
            }
            Hunt.Pump();
            if (Snapshot != null)
            {
                if (publishTrail && now >= trailAt)
                {
                    Send(C.Fun,new M { Trail=ListMod.GlobalSettings.Trail });
                    publishTrail = false;
                }
                Fun.Pump(this,menuOpen);
            }
        }
        catch (Exception e) { Notice = e.GetBaseException().Message; Changed++; }
    }

    private void Receive(S kind, M m)
    {
        if (Snapshot != null && Snapshot.Session != m.Session) return;
        if (kind == S.IntegrationSnapshot && m.Rules != null)
        {
            if (Snapshot != null && Snapshot.Revision > m.Revision) return;
            if (Snapshot?.Revision != m.Revision) Proposals.Clear();
            if (Snapshot == null) TrailChanged();
            Snapshot = m;
            if (!string.IsNullOrEmpty(m.Text)) Notice = m.Text;
            Changed++;
            Apply();
            Fun.Sync(m.Fun ?? new FunRules());
        }
        else if (kind == S.Fun && Snapshot != null)
        {
            if (m.Fun != null)
            {
                Snapshot.Fun = m.Fun;
                Fun.Sync(m.Fun);
                Changed++;
            }
            else if (m.Spell != null) Fun.RemoteSpell(this,m.Actor,m.Spell);
            else if (Fun.Style(m.Actor,m.Trail)) Changed++;
        }
        else if (kind == S.IntegrationResult)
        {
            if (m.Id != null && m.Id == profileRequest)
            {
                ProfileResultId = m.Id;
                ProfileAccepted = m.Accepted;
                profileRequest = null;
            }
            Notice = m.Text;
            Changed++;
        }
        else if (kind == S.IntegrationProposal)
        {
            if (m.Id == null || m.Revision != Snapshot?.Revision) return;
            if (m.Rules == null) Proposals.Remove(m.Id);
            else Proposals[m.Id] = m;
            Changed++;
        }
    }

    private void Apply()
    {
        bool monitor = Monitor.Apply(Snapshot.Rules.Protection);
        string error = monitor ? null : Monitor.Error;
        try { Hunt.Sync(Snapshot.Rules.Hunt); }
        catch (Exception e) { Hunt.Dispose(); error = e.GetBaseException().Message; }
        if (error != null) Notice = error;
        Send(C.IntegrationStatus, new M { Monitor = monitor, Text = error?.Length > 175 ? error.Substring(0,175) : error });
    }

    internal void RefreshSkins()
    {
        _skinPersistence?.RefreshVisuals();
        PumpSkinPersistence();
    }

    internal void Shutdown()
    {
        ClearIntegrations();
        if (_api == null) return;
        if (receiver != null)
        {
            foreach (ListServerPacketId kind in Enum.GetValues(typeof(ListServerPacketId)))
                receiver.DeregisterPacketHandler(kind);
            receiver = null;
        }
        _api.ClientManager.ConnectEvent -= OnConnected;
        _api.ClientManager.DisconnectEvent -= OnDisconnected;
        if (_skinPersistence == null) return;
        _skinPersistence.SkinPreferenceChanged -= OnSkinPreferenceChanged;
        _skinPersistence.Dispose();
    }
}
