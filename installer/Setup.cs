using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

class Setup {
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
    static extern void SHChangeNotify(int action,uint flags,string path,IntPtr unused);
    const string Product="OneGo";
    static void InstallResource(string name,string path) {
        string temp=Path.Combine(Path.GetDirectoryName(path),Guid.NewGuid().ToString("N")+".tmp");
        try {
            using(var src=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using(var dst=File.Create(temp))src.CopyTo(dst);
            if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
        } finally {File.Delete(temp);}
    }
    [STAThread] static int Main(string[] args) {
        Application.EnableVisualStyles();
        string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string directory=Path.Combine(local,"Programs","ThisBitRightHere"), app=Path.Combine(directory,"ThisBit.exe");
        string link=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),Product+".lnk");
        string icon=Path.Combine(directory,"OneGo-Sloth.ico");
        const string reg=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\ThisBitRightHere";
        bool silent=Array.IndexOf(args,"/quiet")>=0;
        try {
            if(Array.IndexOf(args,"/uninstall")>=0) {
                if(!silent && MessageBox.Show("卸载桌面应用？个人录像和设置会保留。",Product,MessageBoxButtons.OKCancel)!=DialogResult.OK)return 0;
                File.Delete(link); File.Delete(app); File.Delete(icon); Registry.CurrentUser.DeleteSubKeyTree(reg,false);
                // Windows locks a running setup executable. Remove it on the next install,
                // or allow the user to remove the small setup file after exiting.
                if(!silent)MessageBox.Show("应用已卸载。",Product);return 0;
            }
            if(!silent && MessageBox.Show("将应用安装到当前用户的开始菜单？\n\n"+directory,Product,MessageBoxButtons.OKCancel)!=DialogResult.OK)return 0;
            Directory.CreateDirectory(directory);
            InstallResource("ThisBit.exe",app);
            InstallResource("OneGo.ico",icon);
            string setup=Path.Combine(directory,"Setup.exe"),current=Assembly.GetExecutingAssembly().Location;
            if(!String.Equals(setup,current,StringComparison.OrdinalIgnoreCase))File.Copy(current,setup,true);
            Type shellType=Type.GetTypeFromProgID("WScript.Shell");
            dynamic shell=Activator.CreateInstance(shellType);dynamic shortcut=shell.CreateShortcut(link);
            shortcut.TargetPath=app;shortcut.IconLocation=icon+",0";shortcut.WorkingDirectory=directory;shortcut.Description=Product;shortcut.Save();
            ThisBit.ShellIdentity.RegisterShortcut(link);
            // Notify Explorer that the existing executable and shortcut now carry a new icon.
            SHChangeNotify(0x2000,5,app,IntPtr.Zero);SHChangeNotify(0x2000,5,link,IntPtr.Zero);
            string oldLink=Path.Combine(Path.GetDirectoryName(link),"This Bit Right Here.lnk");
            if(File.Exists(oldLink)){
                dynamic oldShortcut=shell.CreateShortcut(oldLink);
                if(String.Equals((string)oldShortcut.TargetPath,app,StringComparison.OrdinalIgnoreCase))File.Delete(oldLink);
            }
            using(var k=Registry.CurrentUser.CreateSubKey(reg)){k.SetValue("DisplayName",Product);k.SetValue("DisplayVersion","0.5.3");
                k.SetValue("DisplayIcon",icon);k.SetValue("UninstallString","\""+setup+"\" /uninstall");}
            if(!silent)Process.Start(link);return 0;
        }catch(Exception e){if(!silent)MessageBox.Show(e.Message,Product,MessageBoxButtons.OK,MessageBoxIcon.Error);return 1;}
    }
}
