using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SlimeCorralSpawn.SaveData;
using SlimeCorralSpawn.SceneBuilder;

namespace SlimeCorralSpawn.AreaMaps
{
    internal static partial class AreaMapService
    {
        internal sealed class ExpansionParts
        {
            internal const int Columns=6, Rows=5, Cells=Columns*Rows;
            private readonly AreaMapPackage source;
            private readonly int[,] counts=new int[4,Cells];
            private readonly string[,] examples=new string[4,Cells];
            private readonly List<(int group,int cell,Action<ModSaveData> copy)> items=new();
            private readonly float left,top,width,depth;

            internal ExpansionParts(AreaMapPackage package)
            {
                ValidateManifest(package);
                if(package.CustomWorld || !package.ManifestOnly)
                    throw new InvalidDataException("Choose a standalone expansion with native game references.");
                source=package;
                var p=package.Pieces;
                var bounds=Extent(p);
                left=bounds.minX;
                top=bounds.maxZ;
                width=Math.Max(1,bounds.maxX-left);
                depth=Math.Max(1,top-bounds.minZ);
                void Add(float[] position,int group,string name,Action<ModSaveData> copy)
                {
                    int col=Math.Clamp((int)((position[0]-left)/width*Columns),0,Columns-1);
                    int row=Math.Clamp((int)((top-position[2])/depth*Rows),0,Rows-1);
                    int cell=row*Columns+col;
                    items.Add((group,cell,copy));
                    counts[0,cell]++;
                    counts[group,cell]++;
                    examples[0,cell]??=name;
                    examples[group,cell]??=name;
                }
                foreach(var m in p.SceneModels)
                    Add(m.Position,SceneModelLibrary.IsWalkableTerrain(null,m.Key)?1:2,m.Key,d=>d.SceneModels.Add(m));
                foreach(var s in p.Structures)
                    Add(s.Position,s.DefinitionId=="free_floor"?1:2,s.DefinitionId,d=>d.Structures.Add(s));
                // Lines and polygons belong to their first vertex and are never cut in half.
                foreach(var s in p.Strokes)Add(s.Points,2,"Stroke",d=>d.Strokes.Add(s));
                foreach(var s in p.Polygons)Add(s.Verts,2,"Polygon",d=>d.Polygons.Add(s));
                foreach(var s in p.Plots)Add(s.Position,3,s.PlotType,d=>d.Plots.Add(s));
                foreach(var s in p.Spawners)Add(s.Position,3,"Spawner",d=>d.Spawners.Add(s));
                foreach(var s in p.Encounters)
                    if(s.MissionId==null)Add(s.Position,3,"Encounter",d=>d.Encounters.Add(s));
            }

            internal int Count(int group,int cell)=>counts[group,cell];
            internal string Example(int group,int cell)=>examples[group,cell];
            internal int Mask(int group)
            {
                int mask=0;
                for(int i=0;i<Cells;i++)if(counts[group,i]>0)mask|=1<<i;
                return mask;
            }

            private static (float minX,float maxX,float minZ,float maxZ) Extent(ModSaveData p,float dx=0,float dz=0)
            {
                float minX=float.PositiveInfinity,maxX=float.NegativeInfinity,minZ=minX,maxZ=maxX;
                void Include(float[] point)
                {
                    for(int i=0;i+2<point.Length;i+=3){
                        if(dx!=0)point[i]-=dx;
                        if(dz!=0)point[i+2]-=dz;
                        minX=Math.Min(minX,point[i]);maxX=Math.Max(maxX,point[i]);
                        minZ=Math.Min(minZ,point[i+2]);maxZ=Math.Max(maxZ,point[i+2]);
                    }
                }
                foreach(var x in p.SceneModels)Include(x.Position);
                foreach(var x in p.Structures)Include(x.Position);
                foreach(var x in p.Strokes)Include(x.Points);
                foreach(var x in p.Polygons)Include(x.Verts);
                foreach(var x in p.Plots)Include(x.Position);
                foreach(var x in p.Spawners)Include(x.Position);
                foreach(var x in p.Encounters)Include(x.Position);
                return (minX,maxX,minZ,maxZ);
            }

            internal AreaMapPackage Create(int group,int mask)
            {
                if(group<0 || group>3 || mask==0 || (mask & ~Mask(group))!=0)
                    throw new InvalidDataException("Select at least one occupied cell.");
                var selected=new ModSaveData();
                foreach(var item in items)
                    if((group==0 || item.group==group) && (mask & (1<<item.cell))!=0)item.copy(selected);
                var pieces=Clone(selected);
                var b=Extent(pieces);
                float x=(b.minX+b.maxX)*.5f,z=(b.minZ+b.maxZ)*.5f;
                Extent(pieces,x,z);
                // Manual placement uses the nearest ground piece, not the full expansion's capture height.
                var floors=pieces.SceneModels.Where(m=>SceneModelLibrary.IsWalkableTerrain(null,m.Key)).Select(m=>m.Position)
                    .Concat(pieces.Structures.Where(s=>s.DefinitionId=="free_floor").Select(s=>s.Position));
                var anchors=pieces.SceneModels.Select(m=>m.Position).Concat(pieces.Structures.Select(s=>s.Position))
                    .Concat(pieces.Plots.Select(s=>s.Position)).Concat(pieces.Spawners.Select(s=>s.Position))
                    .Concat(pieces.Encounters.Select(e=>e.Position)).Concat(pieces.Strokes.Select(s=>s.Points))
                    .Concat(pieces.Polygons.Select(p=>p.Verts));
                static float Distance(float[] p)=>p[0]*p[0]+p[2]*p[2];
                float y=(floors.MinBy(Distance)??anchors.MinBy(Distance))[1];
                string name=source.Name.Length>82?source.Name.Substring(0,82):source.Name;
                var part=new AreaMapPackage{
                    Id=source.Id,SectionOffset=new[]{x,0f,z},SectionAnchorY=y,SectionKey=$"{group}-{mask:x8}",Name=name+" (section)",
                    Author=source.Author,Description=source.Description,
                    DllPath=source.DllPath,EmbeddedResource=source.EmbeddedResource,Archive=source.Archive,
                    Species=source.Species,LargoPages=source.LargoPages,ManifestOnly=true,
                    Pieces=pieces,Size=new[]{Math.Max(1,b.maxX-b.minX),source.Size[1],Math.Max(1,b.maxZ-b.minZ)},
                    WorldOrigin=source.HasWorldOrigin?new[]{source.WorldOrigin[0]+x,source.WorldOrigin[1],source.WorldOrigin[2]+z}:null
                };
                ValidateManifest(part);
                return part;
            }
        }
    }
}
