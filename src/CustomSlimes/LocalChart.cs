using System;
using System.Collections.Generic;
using SlimeCorralSpawn.SaveData;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class WorldMapLayer
    {
        // Virtual tiles are only drawing instructions. The original objects stay
        // in the normal save and network rows, without creating a zone or package.
        static List<AreaZoneSaveEntry> areas;
        static readonly Dictionary<AreaZoneSaveEntry,ModSaveData> localTiles=new();
        static List<AreaZoneSaveEntry> ChartAreas(){
            if(areas!=null)return areas;
            var result=new List<AreaZoneSaveEntry>();
            localTiles.Clear();
            CollectAreas(ModDataManager.GetCurrentData(),result,localTiles);
            return areas=result;
        }
        internal static void CollectAreas(ModSaveData data,List<AreaZoneSaveEntry> result,
            Dictionary<AreaZoneSaveEntry,ModSaveData> tiles){
            const int side=192;
            var grid=new Dictionary<(int,int),ModSaveData>();
            var installed=new HashSet<string>(StringComparer.Ordinal);
            foreach(var z in data.AreaZones){
                if(z?.Origin?.Length!=3 || z.Size?.Length!=3 || z.VanillaMissions)continue;
                installed.Add(z.Id);
                if(!z.CustomWorld && data.AreaZones.Exists(world=>world?.CustomWorld==true &&
                    world.Origin?.Length==3 && OceanWorlds.Contains(world,z.Origin[0],z.Origin[2])))continue;
                result.Add(z);
            }
            int count=result.Count;
            ModSaveData Tile(float[] p,string id,string prefix){
                if(p==null || p.Length<3 || !float.IsFinite(p[0]) || !float.IsFinite(p[2]))return null;
                if(id?.StartsWith(prefix,StringComparison.Ordinal)==true){
                    int end=id.IndexOf('_',prefix.Length);
                    if(end>0 && installed.Contains(id.Substring(prefix.Length,end-prefix.Length)))return null;
                }
                for(int i=0;i<count;i++){
                    var z=result[i];
                    if(z.CustomWorld?OceanWorlds.Contains(z,p[0],p[2]):
                        Math.Abs(p[0]-z.Origin[0])<=z.Size[0]*.5f && Math.Abs(p[2]-z.Origin[2])<=z.Size[2]*.5f)return null;
                }
                int x=(int)Math.Floor(p[0]/side),y=(int)Math.Floor(p[2]/side);
                if(grid.TryGetValue((x,y),out var group))return group;
                var tile=new AreaZoneSaveEntry{
                    Id=FormattableString.Invariant($"@local/{x}/{y}"),Name="Local",
                    Origin=new[]{(x+.5f)*side,0,(y+.5f)*side},Size=new float[]{side+80,512,side+80}
                };
                result.Add(tile);
                return tiles[tile]=grid[(x,y)]=new ModSaveData();
            }
            foreach(var m in data.SceneModels)if(m!=null)Tile(m.Position,m.UniqueId,"area_scene_")?.SceneModels.Add(m);
            foreach(var s in data.Structures)if(s!=null)Tile(s.Position,s.UniqueId,"area_structure_")?.Structures.Add(s);
            foreach(var p in data.Polygons)if(p!=null)Tile(p.Verts,p.UniqueId,"area_polygon_")?.Polygons.Add(p);
        }
    }
}
