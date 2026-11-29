using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Forms;

namespace ThisBit {
    public static class Desktop {
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window,int mode);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr window,int id,uint modifiers,uint key);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr window,int id);
        [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id,Hook callback,IntPtr module,uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr message,IntPtr data);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        delegate IntPtr Hook(int code,IntPtr message,IntPtr data);
        static Hook handler;
        static IntPtr hook;
        static Keys held;
        static bool chord;
        public static void Unbind(IntPtr window) {
            UnregisterHotKey(window,1);
            if(hook!=IntPtr.Zero) { UnhookWindowsHookEx(hook); hook=IntPtr.Zero; }
            held=Keys.None; chord=false;
        }
        public static bool Bind(IntPtr window,string key,Action toggle) {
            Unbind(window);
            Keys modifier=ModifierKey.FromName(key);
            if (modifier!=Keys.None) {
                int lastControlDown=-1;
                handler=delegate(int code,IntPtr message,IntPtr data) {
                    if (code>=0) {
                        var vk=(Keys)Marshal.ReadInt32(data);
                        bool down=message.ToInt32()==0x100 || message.ToInt32()==0x104;
                        int timestamp=Marshal.ReadInt32(data,12);
                        if(vk==Keys.LControlKey) lastControlDown=down ? timestamp : -1;
                        if(down && held==Keys.None && ModifierKey.Matches(modifier,vk)) {
                            held=vk;
                            // On AltGr layouts Windows prefixes right Alt with a synthetic left Ctrl.
                            bool altGr=vk==Keys.RMenu && lastControlDown==timestamp;
                            chord=ModifierKey.Names.Keys.Any(k=>k!=vk && k!=Keys.Menu && k!=Keys.ControlKey &&
                                k!=Keys.ShiftKey && !(altGr && k==Keys.LControlKey) && (GetAsyncKeyState((int)k)&0x8000)!=0);
                        } else if(down && held!=Keys.None && vk!=held) chord=true;
                        else if(!down && vk==held) { held=Keys.None; if(!chord) toggle(); }
                    }
                    return CallNextHookEx(hook,code,message,data);
                };
                hook=SetWindowsHookEx(13,handler,GetModuleHandle(null),0);
                return hook!=IntPtr.Zero;
            }
            var keys=(Keys)new KeysConverter().ConvertFromInvariantString(key);
            uint mods=0x4000;
            if((keys&Keys.Control)!=0) mods|=2;
            if((keys&Keys.Alt)!=0) mods|=1;
            if((keys&Keys.Shift)!=0) mods|=4;
            return RegisterHotKey(window,1,mods,(uint)(keys & Keys.KeyCode));
        }
        public static bool MouseDown() { return (GetAsyncKeyState(1)&0x8000)!=0 || (GetAsyncKeyState(2)&0x8000)!=0; }
        public static bool IsCodex(IntPtr window) {
            if(window==IntPtr.Zero) return false;
            try {
                uint id; GetWindowThreadProcessId(window,out id);
                using(var p=Process.GetProcessById((int)id)) {
                    if(p.ProcessName.Equals("Codex",StringComparison.OrdinalIgnoreCase)) return true;
                    return p.ProcessName.Equals("ChatGPT",StringComparison.OrdinalIgnoreCase) &&
                        String.Equals(p.MainModule.FileVersionInfo.ProductName,"Codex",StringComparison.OrdinalIgnoreCase);
                }
            } catch {return false;}
        }
        public static IntPtr CurrentCodex() {
            var w=GetForegroundWindow(); return IsCodex(w) ? w : IntPtr.Zero;
        }
        public static void FocusTarget(IntPtr w) {
            if(!IsCodex(w)) return;
            if(IsIconic(w)) ShowWindowAsync(w,9);
            SetForegroundWindow(w);
        }
        public static bool PasteIfEditor(IntPtr w) {
            if(!IsCodex(w) || GetForegroundWindow()!=w) return false;
            try {
                var elem=AutomationElement.FocusedElement;
                uint pid; GetWindowThreadProcessId(w,out pid);
                if(elem==null || elem.Current.ProcessId!=(int)pid || elem.Current.ControlType!=ControlType.Edit || elem.Current.IsPassword)
                    return false;
                // A search box is editable too. Only paste into a recognizable composer.
                string hint=(elem.Current.Name+" "+elem.Current.AutomationId+" "+elem.Current.HelpText).ToLowerInvariant();
                bool codexEditor=elem.Current.ClassName.Contains("ProseMirror") && hint.Contains("codex");
                if(!codexEditor && !new[]{"prompt","composer","message","follow-up","follow up","ask codex","消息","追问","输入指令","告诉 codex"}.Any(hint.Contains))
                    return false;
                if(GetForegroundWindow()!=w) return false;
                SendKeys.SendWait("^v"); return true;
            } catch { return false; }
        }
    }
}
