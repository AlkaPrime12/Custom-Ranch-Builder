using System;
using System.Collections.Generic;
using UnityEngine;
using SlimeCorralSpawn.SceneBuilder;
using SlimeCorralSpawn.SaveData;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class WorldMapLayer
    {
        static int RGB(float[] tint){
            int Byte(float f)=>Mathf.RoundToInt(Mathf.Clamp01(f)*255);
            return Byte(tint[0])<<16 | Byte(tint[1])<<8 | Byte(tint[2]);
        }
        static void TracePolygon(PolygonSaveEntry poly,Vector2 center,List<WorldChart.Footprint> result){
            var points=(float[])poly.Verts.Clone();
            var order=new List<int>();
            var outline=new List<Vector2>();
            float lowX=float.MaxValue,highX=float.MinValue,lowZ=float.MaxValue,highZ=float.MinValue;
            for(int i=0;i+2<points.Length;i+=3){
                float x=points[i]-=center.x,z=points[i+2]-=center.y;
                points[i+1]+=poly.Height*.5f;
                lowX=Math.Min(lowX,x);highX=Math.Max(highX,x);
                lowZ=Math.Min(lowZ,z);highZ=Math.Max(highZ,z);
                outline.Add(new(x,z));order.Add(i/3);
            }
            float area=0;
            for(int i=0;i<outline.Count;i++){
                var a=outline[i];var b=outline[(i+1)%outline.Count];
                area+=a.x*b.y-a.y*b.x;
            }
            if(area<0)order.Reverse();
            var indices=Placement.PlacementManager.EarClip(outline,order);
            bool turf=poly.Mat==(int)Themes.MatKind.Grass;
            if(indices.Count>0)result.Add(new WorldChart.Footprint((lowX+highX)*.5f,(lowZ+highZ)*.5f,highX-lowX,highZ-lowZ,
                0,turf?0x47b09a:0xeeba85,false,2){Floor=true,Cap=turf?0x47b09a:0,Points=points,Indices=indices.ToArray()});
        }

        // Keep Unity reads on the main thread. Reuse the surveyed outline until the placed object changes.
        static readonly Dictionary<string,(object key,List<WorldChart.Footprint> parts)> surveys=new();
        static int surveyedVertices;
        internal static void RefreshSurface(string id){
            if(id!=null)surveys.Remove(id);
            Dirty();
        }
        // Survey a few objects per frame so a large expansion never monopolizes map opening.
        sealed class SurveyQueue
        {
            readonly Queue<Action> work=new();
            internal void Add(Action task)=>work.Enqueue(task);
            internal Action Completed;
            internal bool Pending=>work.Count>0;
            internal int Remaining=>work.Count;
            internal bool FinishSlice(int divisor=300){
                long end=System.Diagnostics.Stopwatch.GetTimestamp()+System.Diagnostics.Stopwatch.Frequency/divisor;
                int count=work.Count;
                while(count-->0 && work.TryDequeue(out var task)){
                    retrySurvey=false;
                    try{task();}catch(Exception ex){ModEntry.LogErrorOnce("WorldMap.Survey",ex);}
                    if(retrySurvey){work.Enqueue(task);if(transfers.Count>=12)break;}
                    if(System.Diagnostics.Stopwatch.GetTimestamp()>=end)break;
                }
                if(Pending)return false;
                var done=Completed;Completed=null;done?.Invoke();
                return true;
            }
        }
        static int FoliageColor(string key,bool pine)=>
            WorldChart.IceCrown(key)?key.Contains("aurora")?0x3784ce:0x328abb:
            key.Contains("orange")?0xe49257:key.Contains("pink")?0xc678a1:key.Contains("blue")?0x5984bc:
            key.Contains("aurora")?0x646ac2:pine?0x468ba6:key.Contains("palm")?0x5fa989:
            key.Contains("bonsai")?0x478b80:key.Contains("bush")?0x69ad85:0x3a9484;
        static readonly string[] surfaceColors={"_LeafColor","_LeavesColor","_FoliageColor","_RockColor","_StoneColor","_CrystalColor","_BaseColor","_Color","_TintColor","_MainColor","_ColorA"};
        static readonly string[] topColors={"_TopColor","_ColorTop","_TopTint","_TopBaseColor","_TopOverlayColor","_GrassColor","_GrassTint","_GroundColor","_MossColor","_TopRampUpperColor","_TopRampLowerColor"};
        static readonly string[] topMaps={"_TopBaseColorMap","_TopAlbedo","_TopAlbedoMap","_TopTex","_TopTexture","_TopDiffuse","_TopBaseMap","_TopOverlay","_GrassMap","_GrassTex"};
        static int SurfaceColor(Material mat,int fallback,int[] samples,bool cap=false,bool iceTree=false){
            if(!mat)return fallback;
            foreach(var field in cap?topColors:surfaceColors){
                if(!mat.HasColor(field))continue;
                var c=mat.GetColor(field);
                float hi=Math.Max(c.r,Math.Max(c.b,c.g)),lo=Math.Min(c.r,Math.Min(c.b,c.g));
                if(!float.IsFinite(hi-lo)||hi<.08f||hi-lo<.08f)continue;
                float scale=1/Math.Max(1,hi);
                if(iceTree && c.b<=c.r)continue;
                return RGB(new[]{c.r*scale,c.g*scale,c.b*scale});
            }
            if(samples!=null){
                int r=0,g=0,b=0,count=0;
                foreach(int c in samples){
                    int red=c>>16,green=c>>8&255,blue=c&255;
                    if(iceTree&&blue<=red+12 || Math.Max(red,Math.Max(green,blue))<32)continue;
                    r+=red;g+=green;b+=blue;count++;
                }
                if(count<3)return fallback;
                r/=count;g/=count;b/=count;
                int hi=Math.Max(r,Math.Max(g,b)),lo=Math.Min(r,Math.Min(g,b));
                if(cap && lo>=148 && hi-lo<=32)return r<<16|g<<8|b;
                if(hi>40 && hi-lo>16 && (!cap || g>r || b>r+20 || r>130 && g>b+30))
                    return WorldChart.Blend(fallback,r<<16|g<<8|b,.78f);
            }
            return fallback;
        }
        // Many placements share one native mesh. Read only positions and indices once per mesh.
        static readonly Dictionary<int,SceneMeshCpuRead.Data> meshCopies=new();
        static int copiedVertices;
        static readonly Dictionary<int,int[]> patterns=new();
        static WorldChart.Surface MaterialKind(Texture albedo,string name,string mesh){
            var type=WorldChart.Identify(name);
            if(albedo){
                var texture=WorldChart.Identify((albedo.name??"").ToLowerInvariant());
                if(WorldChart.Sandy(texture)||type==WorldChart.Surface.Normal&&texture!=WorldChart.Surface.Normal)
                    return texture;
            }
            return type!=WorldChart.Surface.Normal?type:WorldChart.Identify((mesh??"").ToLowerInvariant());
        }
        static int[] ChartPattern(Material m,bool top=false,Texture albedo=null){
            if(!m)return null;
            try{
                Texture2D tex=null;
                if(top){
                    foreach(var field in topMaps){
                        if(!m.HasTexture(field))continue;
                        tex=m.GetTexture(field)?.TryCast<Texture2D>();
                        if(tex)break;
                    }
                }else tex=(albedo??SceneModelStore.FindAlbedo(m))?.TryCast<Texture2D>();
                if(!tex)return null;
                int id=tex.GetInstanceID();
                if(patterns.TryGetValue(id,out var cached))return cached;
                if(!tex.isReadable){QueueColor(tex,id);return null;}
                patterns[id]=null;
                var samples=new int[256];
                for(int k=0;k<256;k++){
                    var color=tex.GetPixelBilinear((k%16+.5f)/16,(k/16+.5f)/16);
                    samples[k]=Mathf.RoundToInt(Mathf.Clamp01(color.r)*255)<<16 |
                        Mathf.RoundToInt(Mathf.Clamp01(color.g)*255)<<8 | Mathf.RoundToInt(Mathf.Clamp01(color.b)*255);
                }
                return patterns[id]=samples;
            }catch(Exception ex){ModEntry.LogErrorOnce("Chart.Pattern",ex);return null;}
        }
        static SceneMeshCpuRead.Data ReadGeometry(Mesh mesh){
            int id=mesh.GetInstanceID();
            if(meshCopies.TryGetValue(id,out var cached))return cached;
            if(copiedVertices+mesh.vertexCount>1600000){meshCopies.Clear();copiedVertices=0;}
            QueueMesh(mesh,id);
            return null;
        }
        static bool Survey(PlacedSceneModel live,Vector2 center,WorldChart.Footprint stamp,List<WorldChart.Footprint> pieces,SurveyQueue jobs){
            var id=live.UniqueId;
            object key=(live.BuiltFromDisk,live.Key,live.Position,live.Rotation,live.Scale,live.ScaleMul,live.Finish,center,stamp);
            if(id!=null && surveys.TryGetValue(id,out var cached) && cached.key.Equals(key)){
                live.SurveyedFromDisk=live.BuiltFromDisk;
                pieces.AddRange(cached.parts);return true;
            }
            if(jobs!=null){
                int offset=pieces.Count;
                pieces.Add(stamp);
                int instance=live.LiveInstanceId;
                jobs.Add(()=>{
                    if(!live.LinkedObject || live.LiveInstanceId!=instance)return;
                    var parts=new List<WorldChart.Footprint>();
                    if(!Survey(live,center,stamp,parts,null)){
                        if(stamp.Style==WorldChart.Surface.Flower)pieces[offset]=stamp with{Source=null,Crown=5};
                        return;
                    }
                    pieces[offset]=parts[0];
                    for(int i=1;i<parts.Count;i++)pieces.Add(parts[i]);
                });
                return true;
            }
            int vertices=620000,casts=2304;
            var parts=new List<WorldChart.Footprint>();
            if(!TraceGeometry(live,live.LinkedObject,center,stamp,parts,ref vertices,ref casts)||retrySurvey)return false;
            if(surveyedVertices>4200000){surveys.Clear();surveyedVertices=0;}
            float[] last=null;
            foreach(var part in parts)if(last!=part.Points){last=part.Points;surveyedVertices+=last.Length/3;}
            if(id!=null)surveys[id]=(key,parts);
            live.SurveyedFromDisk=live.BuiltFromDisk;
            pieces.AddRange(parts);
            return true;
        }
        static bool TraceGeometry(PlacedSceneModel live,GameObject root,Vector2 center,WorldChart.Footprint stamp,
            List<WorldChart.Footprint> result,ref int vertices,ref int casts){
            int start=result.Count;
            int r=-1;
            string model=(live.Key??"").ToLowerInvariant();
            var grading=SceneFinish.ToneOf(live.Finish);
            bool iceTree=stamp.Tree&&WorldChart.IceCrown(model)&&string.IsNullOrEmpty(live.Finish);
            foreach(var renderer in root.GetComponentsInChildren<Renderer>(true)){
                var skin=renderer.TryCast<SkinnedMeshRenderer>();
                if(!skin && !renderer.TryCast<MeshRenderer>())continue;
                if(!skin)r++;
                var mesh=skin?skin.sharedMesh:renderer.GetComponent<MeshFilter>()?.sharedMesh;
                var lod=renderer.GetComponentInParent<LODGroup>();
                if(lod!=null){
                    var levels=lod.GetLODs();
                    bool lower=false,high=false;
                    for(int level=0;level<levels.Length;level++)
                        foreach(var candidate in levels[level].renderers)
                            if(candidate==renderer){if(level==0)high=true;else lower=true;}
                    if(lower&&!high)continue;
                }
                if(mesh==null || mesh.vertexCount>vertices || mesh.vertexCount<3)continue;
                var copy=mesh.isReadable?null:ReadGeometry(mesh);
                if(retrySurvey)return false;
                if(!mesh.isReadable && copy==null){
                    var proxy=renderer.GetComponent<MeshCollider>()?.sharedMesh;
                    if(proxy==null || !proxy.isReadable || proxy.vertexCount>vertices)continue;
                    mesh=proxy;
                }
                Vector3[] local=copy?.Positions;
                if(local==null)local=mesh.vertices;
                var matrix=renderer.transform.localToWorldMatrix;
                var points=new float[local.Length*3];
                Vector2[] uv=copy?.UV;
                if(uv==null && mesh.isReadable)uv=mesh.uv;
                var mapping=uv?.Length==local.Length?new float[local.Length*2]:null;
                vertices-=local.Length;
                for(int i=0;i<local.Length;i++){
                    var p=matrix.MultiplyPoint3x4(local[i]);
                    if(mapping!=null){mapping[i*2]=uv[i].x;mapping[i*2+1]=uv[i].y;}
                    points[i*3]=p.x-center.x;points[i*3+1]=p.y;points[i*3+2]=p.z-center.y;
                }
                var materials=renderer.sharedMaterials;
                for(int slot=0;slot<mesh.subMeshCount;slot++){
                    int[] indices=copy?.Triangles[slot];
                    if(indices==null)indices=mesh.GetTriangles(slot);
                    if(indices.Length<3 || indices.Length>3600000)continue;
                    var original=slot<materials.Length?materials[slot]:null;
                    var material=skin?original:SceneFinish.MapSurface(live,SceneFinish.Slot(r,slot),original);
                    var name=(material?.name??"").ToLowerInvariant();
                    int tint=skin?live.TintRgb:SceneFinish.Tint(live,SceneFinish.Slot(r,slot));
                    var style=stamp.Style;
                    if(style==WorldChart.Surface.Carousel)tint=0;
                    var albedo=SceneModelStore.FindAlbedo(material);
                    if(!stamp.Tree && (style==WorldChart.Surface.Normal || WorldChart.Sandy(style))){
                        var candidate=MaterialKind(albedo,name,mesh.name);
                        if(WorldChart.Sandy(style)&&!WorldChart.Sandy(candidate))candidate=style;
                        if(WorldChart.Sandy(candidate)||tint==0 && candidate!=WorldChart.Surface.Slab)style=candidate;
                    }
                    bool sand=WorldChart.Sandy(style);
                    if(sand && model.Contains("rocklayered"))tint=0;
                    bool turf=SurfaceGrass.GrassName(name) && style==WorldChart.Surface.Normal;
                    bool bark=name.Contains("bark")||name.Contains("wood")||name.Contains("trunk");
                    bool leaves=!bark && (stamp.Tree||stamp.Bush||name.Contains("leaves")||name.Contains("foliage"));
                    bool crystal=style!=WorldChart.Surface.Carousel && !stamp.Tree &&
                        (stamp.Crystal || WorldChart.IsCrystal(name) || WorldChart.IsCrystal((mesh.name??"").ToLowerInvariant()));
                    var pattern=tint>0?null:ChartPattern(material,false,albedo);
                    bool grassyTop=style==WorldChart.Surface.Normal&&!bark&&!leaves&&!crystal&&!name.Contains("snow") &&
                        (turf || stamp.Cap!=0 && original==material || live.Key?.StartsWith("cliffBase",StringComparison.OrdinalIgnoreCase)==true && tint>0);
                    int meadow=WorldChart.BiomeColor(live.Zone,name,true);
                    int basis=iceTree?stamp.Color:crystal?WorldChart.MineralColor(model+" "+name):bark?0xa58272:
                        name.Contains("snow")?0xd5e0f3:turf?meadow:stamp.Stone?WorldChart.BiomeColor(live.Zone,name,false):stamp.Color;
                    int color=tint>0?tint-1:WorldChart.NaturalColor(basis,SurfaceColor(material,basis,pattern,false,iceTree),iceTree,crystal,turf);
                    if(stamp.Stone && tint==0 && !turf)color=WorldChart.RockAlbedo(color,pattern);
                    if(!sand || tint==0)color=WorldChart.SurfaceTint(style,color);
                    if(style==WorldChart.Surface.Flower && tint==0)
                        color=name.Contains("stem")||name.Contains("leaves")?0x419872:WorldChart.Bloom(model+" "+name,pattern);
                    int cap=0;
                    int[] topPattern=null;
                    bool snowTop=tint==0 && style==WorldChart.Surface.Normal && !leaves && !bark && !crystal &&
                        material && ((material.HasFloat("_SnowAmount") && material.GetFloat("_SnowAmount")>.15f) ||
                            (material.HasFloat("_SnowCoverage") && material.GetFloat("_SnowCoverage")>.15f));
                    if(style==WorldChart.Surface.Moss){
                        cap=color;
                        if(stamp.Stone)color=WorldChart.BiomeColor(live.Zone,name,false);
                    }else if(snowTop){
                        cap=WorldChart.SurfaceTint(WorldChart.Surface.Snow,color);
                    }else if(grassyTop){
                        if(tint>0)cap=Math.Max(1,tint-1);
                        else{
                            topPattern=ChartPattern(material,true);
                            int fallback=turf?WorldChart.MeadowTone(meadow,color):meadow;
                            int sample=SurfaceColor(material,fallback,topPattern,true);
                            cap=WorldChart.MeadowTone(meadow,sample);
                        }
                    }
                    // An exposed summit can have a separate albedo without any vegetation.
                    if(stamp.Stone && !sand && tint==0 && !grassyTop && !snowTop && !crystal &&
                       (style==WorldChart.Surface.Normal||style==WorldChart.Surface.CoolRock)){
                        topPattern??=ChartPattern(material,true);
                        if(topPattern!=null)cap=SurfaceColor(material,cap!=0?cap:color,topPattern,true);
                        if(material && topPattern==null){
                            foreach(var prop in topColors){
                                if(!prop.StartsWith("_Top",StringComparison.Ordinal) && prop!="_ColorTop" || !material.HasColor(prop))continue;
                                var c=material.GetColor(prop);
                                if(c.maxColorComponent<.15f || c.a<.05f)continue;
                                cap=RGB(new[]{c.r,c.g,c.b});break;
                            }
                        }
                    }
                    if(stamp.Glow==2)color=0xff692e;
                    if(grading!=default && stamp.Stone && tint==0 && !grassyTop && !snowTop && !crystal &&
                       !bark && !leaves && (style==WorldChart.Surface.Normal || style==WorldChart.Surface.CoolRock)){
                        int pigment=WorldChart.RockAlbedo(basis,pattern);
                        int upper=cap!=0?cap:color;
                        color=WorldChart.MineralTone(color,pigment,grading,false);
                        cap=WorldChart.MineralTone(upper,pigment,grading,true);
                        topPattern=WorldChart.MineralPattern(topPattern??pattern,pigment,grading,true);
                        pattern=WorldChart.MineralPattern(pattern,pigment,grading,false);
                    }else if(grading!=default){
                        color=grading.Rgb(color);
                        if(cap!=0)cap=Math.Max(1,grading.Rgb(cap));
                    }
                    result.Add(stamp with{Points=points,Indices=indices,Color=color,Cap=cap,Crystal=crystal,Fine=true,Native=!live.BuiltFromDisk,
                        Style=style,Pattern=pattern,TopPattern=topPattern,UV=mapping,SnowTop=snowTop,Meadow=grassyTop&&!snowTop&&tint==0,
                        Tree=stamp.Tree||leaves&&!stamp.Bush,Bush=stamp.Bush,Stone=stamp.Stone&&!leaves&&!crystal&&!bark&&!turf&&!sand,
                        Floor=stamp.Floor||sand,Hill=stamp.Hill&&!sand});
                }
            }
            if(retrySurvey)return false;
            if(result.Count!=start)return true;
            // Unreadable meshes can still be surveyed through their individual solid colliders.
            if(casts<64)return false;
            int sideTint=0,grassTint=0,index=-1;
            foreach(var renderer in root.GetComponentsInChildren<MeshRenderer>(true)){
                index++;
                int slot=0;
                foreach(var mat in renderer.sharedMaterials){
                    int tint=SceneFinish.Tint(live,SceneFinish.Slot(index,slot++));
                    if(mat==null)continue;
                    var sand=MaterialKind(SceneModelStore.FindAlbedo(mat),mat.name.ToLowerInvariant(),model);
                    if(!stamp.Tree && !stamp.Crystal && stamp.Style==WorldChart.Surface.Normal && WorldChart.Sandy(sand))
                        stamp=stamp with{Style=sand,Cap=0,Stone=false,Hill=false,Floor=true};
                    bool turf=SurfaceGrass.GrassName(mat.name) && !mat.HasProperty("_TopOverlay");
                    if(tint>0){
                        if(turf)grassTint=tint;else sideTint=tint;
                        continue;
                    }
                    if(turf && grassTint==0){
                        int basis=WorldChart.BiomeColor(live.Zone,mat.name,true);
                        grassTint=WorldChart.MeadowTone(basis,SurfaceColor(mat,basis,ChartPattern(mat)))+1;
                    }else if(!turf && sideTint==0 && (stamp.Stone || stamp.Crystal || iceTree)){
                        int basis=stamp.Stone?WorldChart.BiomeColor(live.Zone,mat.name,false):stamp.Color;
                        sideTint=WorldChart.NaturalColor(basis,SurfaceColor(mat,basis,ChartPattern(mat),false,iceTree),iceTree,stamp.Crystal,false)+1;
                    }
                }
            }
            stamp=stamp with{Color=WorldChart.Sandy(stamp.Style)&&live.TintRgb>0&&!model.Contains("rocklayered")?live.TintRgb-1:WorldChart.SurfaceTint(stamp.Style,sideTint>0?sideTint-1:stamp.Color),
                Cap=stamp.Style!=WorldChart.Surface.Normal?0:grassTint>0?grassTint-1:stamp.Cap};
            if(grading!=default && stamp.Stone && live.TintRgb==0 && stamp.Cap==0 &&
                (stamp.Style==WorldChart.Surface.Normal || stamp.Style==WorldChart.Surface.CoolRock)){
                int pigment=WorldChart.BiomeColor(live.Zone,model,false);
                stamp=stamp with{Color=WorldChart.MineralTone(stamp.Color,pigment,grading,false),
                    Cap=WorldChart.MineralTone(stamp.Color,pigment,grading,true)};
            }
            if(retrySurvey)return false;
            foreach(var c in root.GetComponentsInChildren<Collider>()){
                if(!c.enabled || c.isTrigger || casts<64)continue;
                var b=c.bounds;
                if(b.size.x<.25f || b.size.z<.25f || b.size.sqrMagnitude>512*512)continue;
                int side=Math.Min((int)Math.Sqrt(casts),Math.Clamp((int)Math.Max(b.size.x,b.size.z)*3,12,96));
                casts-=side*side;
                float dx=b.size.x/(side-1),dz=b.size.z/(side-1);
                var points=new float[side*side*3];
                var idx=new List<int>();
                var hitMask=new bool[side*side];
                var corner=b.min;float y=b.max.y+.25f,dist=b.size.y+.5f;
                for(int j=0;j<side;j++)for(int i=0;i<side;i++){
                    int k=j*side+i;
                    var ray=new Ray(new Vector3(corner.x+i*dx,y,corner.z+j*dz),Vector3.down);
                    if(c.Raycast(ray,out var hit,dist)){
                        hitMask[k]=true;
                        points[3*k]=hit.point.x-center.x;points[3*k+1]=hit.point.y;points[3*k+2]=hit.point.z-center.y;
                    }
                    if(i==0 || j==0)continue;
                    int a=k-side-1,b1=k-side,c1=k-1;
                    if(hitMask[b1] && hitMask[c1]){
                        if(hitMask[a]){idx.Add(a);idx.Add(b1);idx.Add(c1);}
                        if(hitMask[k]){idx.Add(k);idx.Add(b1);idx.Add(c1);}
                    }else if(hitMask[a] && hitMask[k] && (hitMask[b1] || hitMask[c1])){
                        idx.Add(a);idx.Add(k);idx.Add(hitMask[b1]?b1:c1);
                    }
                }
                if(idx.Count!=0)result.Add(stamp with{Points=points,Indices=idx.ToArray()});
            }
            return result.Count>start;
        }
    }
}
