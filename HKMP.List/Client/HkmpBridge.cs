using System;
using System.Linq;
using System.Net;
using System.Reflection;
using Hkmp.Api.Server;
using InControl;
using UnityEngine;

namespace HKMP.List.Client;

internal sealed class HkmpBridge
{
    internal const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    internal static object Get(object obj, string name) => obj?.GetType().GetProperty(name, Flags)?.GetValue(obj)
        ?? obj?.GetType().GetField(name, Flags)?.GetValue(obj);
    internal static object Call(object obj, string method, params object[] args) =>
        (obj?.GetType().GetMethods(Flags).FirstOrDefault(m => m.Name == method && m.GetParameters().Length == args.Length &&
            m.GetParameters().Select((p,i) => p.ParameterType.IsInstanceOfType(args[i])).All(x => x))
            ?? throw new MissingMethodException(method)).Invoke(obj, args);

    private static ListClientAddon Client => ListMod.Instance?.ClientAddon;
    private static object Ui => Client?.Api?.UiManager;
    internal static object Settings => Get(Ui, "_modSettings") ?? Get(Client?.Api?.ClientManager, "_modSettings");
    private static object Interface => Get(Ui, "ConnectInterface");
    internal static bool ChatOpen => Get(Client?.Api?.UiManager?.ChatBox, "_isOpen") is true;
    internal static bool IsLocalPlayer(IServerPlayer player)
    {
        if (player == null || string.IsNullOrEmpty(player.AuthKey) || !IPAddress.TryParse(player.IpAddressString, out var ip)) return false;
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        return IPAddress.IsLoopback(ip) && string.Equals(player.AuthKey, Get(Settings, "AuthKey") as string, StringComparison.Ordinal);
    }

    internal static bool AutoJoin
    {
        get => Get(Settings, "AutoConnectWhenHosting") is true;
        set => Settings.GetType().GetProperty("AutoConnectWhenHosting", Flags).SetValue(Settings, value);
    }

    private static object OpenChat => Get(Get(Settings, "Keybinds"), "OpenChat");
    internal static KeyBindingSource Keyboard(PlayerAction action) =>
        action?.Bindings.OfType<KeyBindingSource>().FirstOrDefault();

    internal static void Replace(PlayerAction action, KeyCode key)
    {
        if (action == null || key == KeyCode.Escape || key == KeyCode.None || key >= KeyCode.Mouse0 ||
            key == ListMod.GlobalSettings.ToggleKey || Equals(key, Get(Settings,"HideUiKey")) ||
            action != OpenChat && key == ChatKey) throw new InvalidOperationException("Reserved key");
        var name = key.ToString().Replace("Alpha","Key").Replace("Keypad","Pad");
        if (!Enum.TryParse<Key>(name, out var mapped) || !Enum.IsDefined(typeof(Key),mapped))
            throw new InvalidOperationException("Unsupported key");
        var binding = Keyboard(action);
        var next = new KeyBindingSource(mapped);
        if (binding != null && binding.Equals(next)) return;
        if (!(binding == null ? action.AddBinding(next) : action.ReplaceBinding(binding,next)))
            throw new InvalidOperationException("Binding rejected");
    }

    internal static KeyCode ChatKey
    {
        get
        {
            if (Get(Settings, "OpenChatKey") is KeyCode code) return code;
            var key = Keyboard(OpenChat as PlayerAction)?.Name;
            return Enum.TryParse(key, out code) ? code : KeyCode.None;
        }
    }

    internal static void Bind(KeyCode key, bool chat)
    {
        var settings = Settings ?? throw new InvalidOperationException("HKMP unavailable");
        Bind(settings, key, chat, ListMod.GlobalSettings, ChatKey);
    }

    internal static void Bind(object settings, KeyCode key, bool chat, ListGlobalSettings prefs, KeyCode currentChat)
    {
        if (key == KeyCode.None || key == KeyCode.Escape || key == KeyCode.Return || key == KeyCode.KeypadEnter ||
            key >= KeyCode.Mouse0 || key == (chat ? prefs.ToggleKey : currentChat) ||
            Equals(key, Get(settings, "HideUiKey"))) throw new InvalidOperationException("Reserved key");
        if (!chat) { prefs.ToggleKey = key; return; }
        var prop = settings.GetType().GetProperty("OpenChatKey", Flags);
        if (prop?.CanWrite == true) { prop.SetValue(settings, key); return; }
        Replace(OpenChat as PlayerAction, key);
    }

    internal static ushort ValidateHost(string port, string name, bool join)
    {
        if (!ushort.TryParse(port, out var number) || number == 0) throw new InvalidOperationException("Invalid HKMP port");
        if (join && (string.IsNullOrWhiteSpace(name) || name.Length > Shared.ListProtocol.MaxUsernameLength))
            throw new InvalidOperationException("Invalid HKMP username");
        return number;
    }

    private bool entered, tried, waiting;
    private float start;
    internal string Status = "";
    internal void Retry() { tried = false; start = Time.realtimeSinceStartup; }
    internal void Pump()
    {
        var mod = ListMod.Instance;
        float now = Time.realtimeSinceStartup;
        if (GameManager.instance == null || GameManager.instance.IsTitleScreenScene())
        {
            entered = tried = waiting = false;
            Status = "";
            return;
        }
        if (!entered && HeroController.instance != null && GameManager.instance.IsGameplayScene())
        {
            entered = true;
            tried = !ListMod.GlobalSettings.AutoHost;
            start = now;
        }
        if (waiting)
        {
            if (Client?.IsConnected == true && Client.State.IsHost) { waiting = false; Status = "Host connected"; }
            else if (now > start + 18) { waiting = false; Status = mod.Host.Started ? "Server active · join failed" : "Host failed"; }
        }
        if (!entered || tried || !ListMod.GlobalSettings.AutoHost || now < start + 1) return;
        if (Client?.Api == null || Interface == null || mod.Host == null)
        {
            if (now - start > 15) { tried = true; Status = "HKMP unavailable"; }
            return;
        }
        tried = true;
        try
        {
            if (mod.Host.Started || Client.IsConnected || Get(Client.Api.NetClient, "IsConnecting") is true)
            { Status = "Already connected / hosting"; return; }
            string port = Call(Get(Interface, "_portInput"), "GetInput") as string;
            string name = Call(Get(Interface, "_usernameInput"), "GetInput") as string;
            ushort number = ValidateHost(port, name, AutoJoin);
            using (var probe = new System.Net.Sockets.UdpClient())
            {
                probe.ExclusiveAddressUse = true;
                probe.Client.Bind(new IPEndPoint(IPAddress.Any, number));
            }
            Call(Interface, "OnStartButtonPressed");
            if (!mod.Host.Started) throw new InvalidOperationException("Host failed");
            start = now;
            waiting = AutoJoin;
            Status = waiting ? "Joining localhost…" : "Hosting · " + port;
        }
        catch (Exception e) { Status = e.GetBaseException().Message; }
    }
}
