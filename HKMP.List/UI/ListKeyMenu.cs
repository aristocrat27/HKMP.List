using System;
using HKMP.List.Client;
using HKMP.List.UI;
using InControl;
using Modding;
using Satchel.BetterMenus;
using UnityEngine;

namespace HKMP.List;

public sealed partial class ListMod
{
    private sealed class MenuActions : PlayerActionSet
    {
        internal readonly PlayerAction Toggle;
        internal bool Changed;

        internal MenuActions()
        {
            Toggle=CreatePlayerAction("Toggle HKMP.List");
            Toggle.AddDefaultBinding(Key.F7);
            Restore();
            Toggle.OnBindingsChanged+=MarkChanged;
        }

        private void MarkChanged() => Changed=true;

        internal void Release()
        {
            Toggle.OnBindingsChanged-=MarkChanged;
            Destroy();
        }

        private static readonly Mouse[] MouseButtons =
        {
            Mouse.LeftButton,Mouse.RightButton,Mouse.MiddleButton,
            Mouse.Button4,Mouse.Button5,Mouse.Button6,Mouse.Button7
        };

        internal void Restore()
        {
            var code=GlobalSettings.ToggleKey;
            Toggle.ClearBindings();
            int button=(int)code-(int)KeyCode.Mouse0;
            if (button>=0 && button<MouseButtons.Length)
                Toggle.AddBinding(new MouseBindingSource(MouseButtons[button]));
            else
            {
                var name=code.ToString().Replace("Alpha","Key").Replace("Keypad","Pad");
                Toggle.AddBinding(new KeyBindingSource(Enum.TryParse<Key>(name,true,out var key) ? key : Key.F7));
            }
            Changed=false;
        }

        internal KeyCode Read()
        {
            var binding=Toggle.GetKeyOrMouseBinding();
            int button=Array.IndexOf(MouseButtons,binding.Mouse);
            if (button>=0) return (KeyCode)((int)KeyCode.Mouse0+button);
            string name=binding.Key.ToString();
            if (name.StartsWith("Key",StringComparison.Ordinal)) name="Alpha"+name.Substring(3);
            if (name.StartsWith("Pad",StringComparison.Ordinal)) name="Keypad"+name.Substring(3);
            return Enum.TryParse<KeyCode>(name,true,out var code) ? code : KeyCode.None;
        }
    }

    private MenuActions menuActions;
    private Menu keyMenu;
    public bool ToggleButtonInsideMenu => false;

    public MenuScreen GetMenuScreen(MenuScreen modListMenu,ModToggleDelegates? toggleDelegates)
    {
        menuActions ??= new MenuActions();
        keyMenu ??= new Menu("HKMP.List",new Element[] {
            new KeyBind(Locale.Get("Open player list"),menuActions.Toggle)
        });
        return keyMenu.GetMenuScreen(modListMenu);
    }

    internal bool UpdatingMenuKey()
    {
        if (menuActions==null) return false;
        if (menuActions.Toggle.IsListeningForBinding) return true;
        if (!menuActions.Changed) return false;
        menuActions.Changed=false;
        var key=menuActions.Read();
        if (key is KeyCode.None or KeyCode.Escape or KeyCode.Return or KeyCode.KeypadEnter ||
            key==GlobalSettings.SwapKey || key==HkmpBridge.ChatKey || Equals(key,HkmpBridge.Get(HkmpBridge.Settings,"HideUiKey")))
            menuActions.Restore();
        else GlobalSettings.ToggleKey=key;
        return true;
    }

    internal void ReleaseKeyMenu()
    {
        menuActions?.Release();
        menuActions=null;
        keyMenu=null;
    }
}
