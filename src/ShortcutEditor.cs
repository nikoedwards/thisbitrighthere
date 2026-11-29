using System;
using System.Windows.Forms;

namespace ThisBit {
    // Keyboard capture is explicit so the editable field also supports typing and paste.
    internal sealed class ShortcutEditor : TableLayoutPanel, IMessageFilter {
        readonly ComboBox entry = new ComboBox { Name="ShortcutValue", Anchor=AnchorStyles.Left|AnchorStyles.Right, FlatStyle=FlatStyle.Flat,BackColor=Ui.Surface };
        readonly Button listen;
        bool listening;
        Keys pendingModifier, capturedKey;

        public ShortcutEditor(string current) {
            AutoSize=true; ColumnCount=2; RowCount=1;
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            entry.AccessibleName="录制快捷键";
            entry.Items.AddRange(new[]{"RightAlt","RightCtrl","RightShift","Space","F8","F9","Ctrl+Shift+F8","Ctrl+Alt+Space"});
            entry.Text=current;
            listen=Ui.Button("按键录入",BeginCapture);
            listen.Name="RecordShortcut";
            listen.Leave+=delegate { EndCapture(); };
            Controls.Add(entry,0,0); Controls.Add(listen,1,0);
        }
        public string Value { get { return Normalize(entry.Text); } }
        internal static string Normalize(string text) {
            text=text.Trim();
            Keys standalone=ModifierKey.FromName(text);
            if(standalone!=Keys.None) return ModifierKey.Names[standalone];
            Keys mods=Keys.None, key=Keys.None;
            var converter=new KeysConverter();
            foreach(string part in text.Split('+')) {
                string token=part.Trim();
                switch(token.ToUpperInvariant()) {
                    case "CTRL": case "CONTROL": mods|=Keys.Control; continue;
                    case "SHIFT": mods|=Keys.Shift; continue;
                    case "ALT": mods|=Keys.Alt; continue;
                }
                Keys parsed;
                if(token.Length==1 && token[0]>='0' && token[0]<='9')
                    parsed=Keys.D0+(token[0]-'0');
                else if(!Enum.TryParse<Keys>(token,true,out parsed)) {
                    try { parsed=(Keys)converter.ConvertFromInvariantString(token); }
                    catch (Exception) { throw Invalid(); }
                }
                if(key!=Keys.None ||
                    !Enum.IsDefined(typeof(Keys),parsed) || parsed<Keys.Back || parsed>Keys.OemClear ||
                    IsModifier(parsed) || parsed==Keys.LWin || parsed==Keys.RWin) throw Invalid();
                key=parsed;
            }
            if(key==Keys.None) throw Invalid();
            return converter.ConvertToInvariantString(mods|key);
        }
        static ArgumentException Invalid() {
            return new ArgumentException("请输入一个键（例如 X、Space、RightCtrl），或组合键（例如 Ctrl+Shift+F8）。");
        }
        static bool IsModifier(Keys key) {
            return key==Keys.ShiftKey || key==Keys.ControlKey || key==Keys.Menu ||
                (key>=Keys.LShiftKey && key<=Keys.RMenu);
        }
        void BeginCapture() {
            if(listening) { EndCapture(); return; }
            listen.Focus(); listening=true; pendingModifier=Keys.None; capturedKey=Keys.None;
            listen.Text="请按一个键或组合键…";
            Application.AddMessageFilter(this);
        }
        void EndCapture() {
            if(!listening) return;
            Application.RemoveMessageFilter(this);
            listening=false; listen.Text="按键录入";
        }
        public bool PreFilterMessage(ref Message message) {
            if(!listening || !listen.Focused) return false;
            bool down=message.Msg==0x100 || message.Msg==0x104;
            bool up=message.Msg==0x101 || message.Msg==0x105;
            if(!down && !up) return false;
            var key=(Keys)message.WParam.ToInt32();
            key=ModifierKey.Physical(key,message.LParam.ToInt64());
            if(capturedKey!=Keys.None) {
                if(up && key==capturedKey) EndCapture();
                return true;
            }
            if(ModifierKey.Names.ContainsKey(key)) {
                if(down) pendingModifier=key;
                else if(key==pendingModifier) { entry.Text=ModifierKey.Names[key]; EndCapture(); }
                return true;
            }
            if(!down) return true;
            try {
                entry.Text=Normalize(new KeysConverter().ConvertToInvariantString(Control.ModifierKeys|key));
                capturedKey=key;
            } catch(ArgumentException) { listen.Text="请再按一次"; }
            return true;
        }
        protected override void Dispose(bool disposing) {
            if(disposing) EndCapture();
            base.Dispose(disposing);
        }
    }
}
