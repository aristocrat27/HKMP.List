using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HKMP.List.Shared;
using Modding;
using MonoMod.RuntimeDetour;

namespace HKMP.List.Client;

internal sealed class InvincibilityBridge : IDisposable
{
    private FieldInfo settings, delay;
    private object personal;
    private Hook save;
    private string policy;
    internal string Error { get; private set; }
    internal bool Forced => personal != null;
    private object Local => personal ?? settings.GetValue(null);
    private static Dictionary<string,bool> Flags(object value) => (Dictionary<string,bool>)HkmpBridge.Get(value, "EnabledConditions");

    internal bool Available()
    {
        if (settings != null) return true;
        try
        {
            var type = ModHooks.GetMod("InvincibilityMonitor", onlyEnabled: true)?.GetType();
            if (type == null) throw new InvalidOperationException("Install InvincibilityMonitor + Vasi");
            var condition = type.Assembly.GetType("InvincibilityMonitor.InvincibilityCondition", true);
            var active = (IEnumerable)condition.GetField("ActiveConditions").GetValue(null);
            if (!Protection.Keys.OrderBy(k => k).SequenceEqual(active.Cast<object>().Select(o => o.GetType().Name).OrderBy(k => k)))
                throw new InvalidOperationException("InvincibilityMonitor · incompatible / disabled");
            var field = type.GetField("GS");
            delay = condition.GetField("InvincibilityDelay");
            var flags = Flags(field.GetValue(null));
            if (flags == null || delay == null) throw new InvalidOperationException("Invalid InvincibilityMonitor GS");
            if (!flags.ContainsKey(Protection.Keys[0])) flags[Protection.Keys[0]] = false;
            settings = field;
            Error = null;
            return true;
        }
        catch (Exception e) { Error = e.Message; return false; }
    }

    internal Protection Read()
    {
        var value = Local;
        var flags = Flags(value);
        int mask = 0;
        for (int i = 0; i < Protection.Keys.Length; i++)
            if (flags.TryGetValue(Protection.Keys[i], out var on) ? on : (Protection.DefaultMask & (1 << i)) != 0)
                mask |= 1 << i;
        return new Protection { Mask = mask, LeniencyMs = (int)Math.Round((float)HkmpBridge.Get(value, "LeniencyTime") * 1000) };
    }

    private void Set(object value, Protection p)
    {
        var flags = Flags(value);
        for (int i = 0; i < Protection.Keys.Length; i++) flags[Protection.Keys[i]] = (p.Mask & (1 << i)) != 0;
        if (!ReferenceEquals(value, Local) || Read().LeniencyMs != p.LeniencyMs)
            value.GetType().GetField("LeniencyTime").SetValue(value, p.LeniencyMs / 1000f);
        delay.SetValue(null, float.MaxValue);
    }

    internal void Edit(Protection p)
    {
        if (Forced) throw new InvalidOperationException("Server policy");
        Set(Local, p);
    }

    private T SaveLocal<TMod,T>(Func<TMod,T> orig, TMod mod) => personal == null ? orig(mod) : (T)personal;

    internal bool Apply(Protection p)
    {
        if (!Available()) return false;
        if (p == null || p.AllowPersonal) { Dispose(); return true; }
        var key = p.Mask + "/" + p.LeniencyMs;
        if (key == policy) return true;
        try
        {
            if (save == null)
            {
                var type = settings.DeclaringType;
                var method = GetType().GetMethod(nameof(SaveLocal), HkmpBridge.Flags).MakeGenericMethod(type, settings.FieldType);
                save = new Hook(type.GetMethod("OnSaveGlobal"), method, this);
                personal = settings.GetValue(null);
            }
            object working = Activator.CreateInstance(settings.FieldType);
            Set(working, p);
            settings.SetValue(null, working);
            policy = key;
            Error = null;
            return true;
        }
        catch (Exception e) { Dispose(); Error = e.GetBaseException().Message; return false; }
    }

    public void Dispose()
    {
        if (personal != null)
        {
            settings.SetValue(null, personal);
            delay.SetValue(null, float.MaxValue);
            personal = null;
        }
        save?.Dispose();
        save = null;
        policy = null;
    }
}
