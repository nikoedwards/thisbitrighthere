using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace ThisBit {
    internal static class ModifierKey {
        internal static readonly Dictionary<Keys,string> Names = new Dictionary<Keys,string> {
            {Keys.LMenu,"LeftAlt"}, {Keys.RMenu,"RightAlt"}, {Keys.Menu,"Alt"},
            {Keys.LControlKey,"LeftCtrl"}, {Keys.RControlKey,"RightCtrl"}, {Keys.ControlKey,"Ctrl"},
            {Keys.LShiftKey,"LeftShift"}, {Keys.RShiftKey,"RightShift"}, {Keys.ShiftKey,"Shift"},
            {Keys.LWin,"LeftWin"}, {Keys.RWin,"RightWin"}
        };
        internal static Keys FromName(string value) {
            foreach(var pair in Names)
                if(String.Equals(pair.Value,value,StringComparison.OrdinalIgnoreCase)) return pair.Key;
            return Keys.None;
        }
        internal static Keys Physical(Keys key,long data) {
            bool extended=(data & (1L<<24))!=0;
            if(key==Keys.Menu) return extended ? Keys.RMenu : Keys.LMenu;
            if(key==Keys.ControlKey) return extended ? Keys.RControlKey : Keys.LControlKey;
            if(key==Keys.ShiftKey) return ((data>>16)&255)==0x36 ? Keys.RShiftKey : Keys.LShiftKey;
            return key;
        }
        internal static bool Matches(Keys configured,Keys physical) {
            if(configured==Keys.Menu) return physical==Keys.LMenu || physical==Keys.RMenu;
            if(configured==Keys.ControlKey) return physical==Keys.LControlKey || physical==Keys.RControlKey;
            if(configured==Keys.ShiftKey) return physical==Keys.LShiftKey || physical==Keys.RShiftKey;
            return configured==physical;
        }
    }
}
