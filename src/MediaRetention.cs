using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ThisBit {
    internal static class MediaRetention {
        static readonly Regex sessionName=new Regex(@"^\d{8}-\d{6}-[0-9a-f]{6}$",RegexOptions.IgnoreCase);
        static readonly Regex batchName=new Regex(@"^frames-[0-9a-f]{10}$",RegexOptions.IgnoreCase);
        static readonly Regex frameName=new Regex(@"^frame-[0-9]{3,}\.png$",RegexOptions.IgnoreCase);
        static readonly Regex editName=new Regex(@"^edit-[0-9a-f]{32}\.png$",RegexOptions.IgnoreCase);

        static bool Plain(string path){
            return (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;
        }
        static bool OwnedSession(string dir){
            string manifest=Path.Combine(dir,"session.json");
            return sessionName.IsMatch(Path.GetFileName(dir)) && Directory.Exists(dir) && Plain(dir)
                && File.Exists(manifest) && Plain(manifest);
        }
        static bool Expired(string file,int days,DateTime now){
            return days>0 && File.Exists(file) && Plain(file) && (now-File.GetLastWriteTimeUtc(file)).TotalDays>=days;
        }
        static void Scan(string dir,Settings settings,DateTime now,List<string> due){
            if(!OwnedSession(dir))return;
            if(settings.VideoRetentionDays>0){
                foreach(var name in new[]{"recording.mp4","speech.tmp.wav"}){
                    string path=Path.Combine(dir,name);
                    if(Expired(path,settings.VideoRetentionDays,now))due.Add(path);
                }
            }
            if(settings.ScreenshotRetentionDays<=0)return;
            foreach(var file in Directory.EnumerateFiles(dir,"edit-*.png"))
                if(editName.IsMatch(Path.GetFileName(file)) && Expired(file,settings.ScreenshotRetentionDays,now))due.Add(file);
            foreach(var batch in Directory.EnumerateDirectories(dir,"frames-*")){
                if(!batchName.IsMatch(Path.GetFileName(batch)) || !Plain(batch))continue;
                foreach(var file in Directory.EnumerateFiles(batch,"frame-*.png"))
                    if(frameName.IsMatch(Path.GetFileName(file)) && Expired(file,settings.ScreenshotRetentionDays,now))due.Add(file);
            }
        }
        internal static Queue<string> FindDue(Settings settings,DateTime now){
            var due=new List<string>();
            if(settings.VideoRetentionDays>0 || settings.ScreenshotRetentionDays>0){
                try{
                    string root=Path.GetFullPath(settings.Root);
                    if(Directory.Exists(root) && Plain(root))
                        foreach(var dir in Directory.EnumerateDirectories(root)){
                            try{Scan(dir,settings,now,due);}catch(IOException){}catch(UnauthorizedAccessException){}
                        }
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
            return new Queue<string>(due);
        }
        // Recheck ownership, age and filesystem links after the background scan, just before deletion.
        internal static bool RemoveExpired(Settings settings,string path,DateTime now){
            try{
                string root=new DirectoryInfo(settings.Root).FullName.TrimEnd(Path.DirectorySeparatorChar);
                string file=Path.GetFullPath(path),name=Path.GetFileName(file),parent=Path.GetDirectoryName(file);
                if(parent==null)return false;
                bool frame=frameName.IsMatch(name);
                bool video=name=="recording.mp4" || name=="speech.tmp.wav";
                if(!frame && !video && !editName.IsMatch(name))return false;
                string session=frame?Path.GetDirectoryName(parent):parent;
                string owner=session==null?null:Path.GetDirectoryName(session);
                if(owner==null || !String.Equals(owner.TrimEnd(Path.DirectorySeparatorChar),root,StringComparison.OrdinalIgnoreCase)
                    || !Plain(settings.Root) || !OwnedSession(session))return false;
                if(frame && (!batchName.IsMatch(Path.GetFileName(parent)) || !Plain(parent)))return false;
                if(!Expired(file,video?settings.VideoRetentionDays:settings.ScreenshotRetentionDays,now))return false;
                File.Delete(file);
                if(frame && !Directory.EnumerateFileSystemEntries(parent).Any())Directory.Delete(parent);
                return true;
            }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
        }
    }
}
