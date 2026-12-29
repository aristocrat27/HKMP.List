using System;
using System.IO;
using HKMP.List.Shared;
using Hkmp.Api.Server;
using Newtonsoft.Json;
using UnityEngine;
using S = HKMP.List.Shared.ListServerPacketId;
using Message = HKMP.List.Shared.IntegrationMessage;

namespace HKMP.List.Server;

public sealed partial class ListServerAddon
{
    private static string FunPath => Path.Combine(Path.GetDirectoryName(typeof(ListServerAddon).Assembly.Location),
        "HKMP.List","Fun","settings.json");
    internal FunRules Fun { get; private set; } = ReadFun();

    private static FunRules ReadFun()
    {
        if (File.Exists(FunPath))
        {
            try
            {
                var rules = JsonConvert.DeserializeObject<FunRules>(File.ReadAllText(FunPath));
                rules.Validate();
                return rules;
            }
            catch (Exception e) { Debug.LogWarning("List Fun: "+e.Message); }
        }
        return new FunRules();
    }

    internal void SaveFun(FunRules rules)
    {
        rules.Validate();
        Directory.CreateDirectory(Path.GetDirectoryName(FunPath));
        var temp = FunPath + ".tmp";
        File.WriteAllText(temp,JsonConvert.SerializeObject(rules,Formatting.Indented));
        if (File.Exists(FunPath)) File.Replace(temp,FunPath,FunPath+".bak");
        else File.Move(temp,FunPath);
        Fun = rules;
        if (!Started) return;
        foreach (var id in peers.Keys)
            Send(id,S.Fun,new Message { Fun=Fun });
    }

    private void HandleFun(IServerPlayer player,Peer peer,Message message)
    {
        float now = Time.realtimeSinceStartup;
        if (message.Trail is { Valid:true } style && now >= peer.NextTrail)
        {
            peer.NextTrail = now + .1f;
            peer.Trail = style;
            foreach (var id in peers.Keys)
                if (id != player.Id) Send(id,S.Fun,new Message { Actor=player.Id, Trail=style });
        }
        if (message.Spell is not { Valid:true } spell || now < peer.NextSpell ||
            !(spell.Impact ? Fun.Split : Fun.Swap) || string.IsNullOrEmpty(player.CurrentScene)) return;
        float dx = spell.X - player.Position.X, dy = spell.Y - player.Position.Y;
        if (!(dx*dx + dy*dy < 125*125)) return;
        peer.NextSpell = now + .04f;
        foreach (var other in Players)
            if (other.Id != player.Id && other.CurrentScene == player.CurrentScene)
                Send(other.Id,S.Fun,new Message { Actor=player.Id, Spell=spell });
    }
}
