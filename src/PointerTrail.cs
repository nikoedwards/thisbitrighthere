using System;
using System.Collections.Generic;
using System.Linq;

namespace ThisBit {
    // Work in normalized virtual-desktop coordinates, the same space as marked frames.
    internal static class PointerTrail {
        static double Distance(Pointer a,Pointer b){
            double x=a.X-b.X,y=a.Y-b.Y;return Math.Sqrt(x*x+y*y);
        }
        static double Score(List<Pointer> stroke){
            if(stroke.Count<5)return 0;
            var first=stroke[0];var last=stroke[stroke.Count-1];
            double seconds=last.T-first.T;
            double span=Math.Max(stroke.Max(p=>p.X)-stroke.Min(p=>p.X),stroke.Max(p=>p.Y)-stroke.Min(p=>p.Y));
            if(seconds<.22 || span<.018)return 0;
            double length=0;
            for(int i=1;i<stroke.Count;i++)length+=Distance(stroke[i-1],stroke[i]);
            bool curved=length>1.28*Math.Max(span,Distance(first,last));
            // A deliberate sweep can be straight. A quick trip to the next control usually is too.
            if(!first.Down && !curved && (seconds<.55 || length/seconds>.30))return 0;
            return (first.Down?3:curved?2:1)+Math.Min(1,length)*.65+Math.Min(3,seconds)*.1;
        }
        internal static List<Pointer> Find(List<Pointer> samples,Segment segment,List<double> scenes,double duration){
            var stroke=new List<Pointer>();List<Pointer> best=null;double bestScore=0;
            Action finish=()=>{
                double score=Score(stroke);
                if(score>bestScore){bestScore=score;best=new List<Pointer>(stroke);}
                stroke.Clear();
            };
            Pointer previous=null;
            foreach(var p in samples){
                if(p.T<segment.Start || p.T>Math.Min(segment.End,duration-.15))continue;
                if(previous!=null){
                    double dt=p.T-previous.T;
                    if(dt<=0 || dt>.20 || Distance(previous,p)>.09 || p.Down!=previous.Down || p.Click ||
                        scenes.Any(t=>t>previous.T && t<=p.T) ||
                        (stroke.Count>0 && p.T-stroke[0].T>4))finish();
                }
                if(stroke.Count==0)stroke.Add(p);
                else {
                    var last=stroke[stroke.Count-1];
                    if(Distance(last,p)>=.002)stroke.Add(p);
                    else if(p.T-last.T>.18){finish();stroke.Add(p);}
                }
                previous=p;
            }
            finish();return best;
        }
    }
}
