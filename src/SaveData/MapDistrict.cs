using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SlimeCorralSpawn.SaveData
{
    public sealed record MapDistrict
    {
        public string Name {get;init;}
        public float[][] Points {get;init;}
        public string Icon {get;init;}="";
        public int Tint {get;init;}=0xffffff;
        public bool Hidden {get;init;}
        public bool HideLabel {get;init;}
        internal bool ShowLabel(float x,float z){
            if(HideLabel || Hidden && !Revealed || Inside(x,z))return false;
            double twiceArea=0;
            for(int i=0,j=Points.Length-1;i<Points.Length;j=i++)
                twiceArea+=(double)Points[j][0]*Points[i][1]-(double)Points[j][1]*Points[i][0];
            return Math.Abs(twiceArea)>=800;
        }
        public float[] Node {get;init;}
        public bool Revealed {get;set;}
        internal bool Inside(float x,float z){
            bool inside=false;
            for(int i=0,j=Points.Length-1;i<Points.Length;j=i++){
                var a=Points[j];var b=Points[i];
                if((a[1]>z)!=(b[1]>z) && x<a[0]+(z-a[1])*(b[0]-a[0])/(b[1]-a[1]))inside=!inside;
            }
            return inside;
        }
        internal bool Valid(){
            if(!WorldStory.Valid(Name,48) || Icon==null || Icon.Length>200 || (uint)Tint>0xffffff ||
                Points is not {Length:>=3 and <=64} || Points.Any(p=>p?.Length!=2 || !p.All(v=>Math.Abs(v)<360)) ||
                Hidden && Node==null || Node!=null && (Node.Length!=3 || !Node.All(v=>Math.Abs(v)<360)))return false;
            double area=0;
            for(int i=0;i<Points.Length;i++){
                var a=Points[i];var b=Points[(i+1)%Points.Length];
                area+=a[0]*b[1]-a[1]*b[0];
            }
            return Math.Abs(area)>1;
        }
        internal static bool Same(List<MapDistrict> a,List<MapDistrict> b){
            if(ReferenceEquals(a,b))return true;
            if(a==null || b==null || a.Count!=b.Count)return false;
            for(int i=0;i<a.Count;i++){
                var x=a[i];var y=b[i];
                if(x.Name!=y.Name || x.Icon!=y.Icon || x.Tint!=y.Tint || x.Hidden!=y.Hidden ||
                    x.HideLabel!=y.HideLabel || x.Revealed!=y.Revealed || !x.Node.AsSpan().SequenceEqual(y.Node) ||
                    x.Points.Length!=y.Points.Length)return false;
                for(int j=0;j<x.Points.Length;j++)if(!x.Points[j].AsSpan().SequenceEqual(y.Points[j]))return false;
            }
            return true;
        }
        internal static void Validate(List<MapDistrict> districts){
            if(districts==null || districts.Count>32 || districts.Any(d=>d?.Valid()!=true))
                throw new InvalidDataException("Invalid map zones.");
        }
        internal static List<MapDistrict> Fresh(List<MapDistrict> districts)=>
            districts?.ConvertAll(d=>d with{Revealed=false})??new();
    }
    public sealed partial class AreaZoneSaveEntry
    {
        public List<MapDistrict> Districts {get;set;}=new();
    }
}
