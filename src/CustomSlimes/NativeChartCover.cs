using System;
using System.Collections.Generic;
using SlimeCorralSpawn.SaveData;
using SlimeCorralSpawn.SceneBuilder;
using UnityEngine;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class WorldMapLayer
    {
        // Static native landscape is only a depth test. It never becomes a map layer.
        static void QueueNativeCover(AreaZoneSaveEntry z,Vector2 center,List<WorldChart.Footprint> pieces,SurveyQueue jobs,float sea){
            jobs.Add(()=>{
                var origin=new Vector3(center.x,z.Origin[1],center.y);
                var half=new Vector3(z.Size[0]*.5f+24,z.Size[1]*.5f+24,z.Size[2]*.5f+24);
                var hits=Physics.OverlapBox(origin,half,Quaternion.identity,~0,QueryTriggerInteraction.Ignore);
                string own="area_scene_"+z.Id+"_";
                for(int start=0;start<hits.Length;start+=16){
                    int first=start;
                    jobs.Add(()=>{
                        for(int i=first;i<Math.Min(first+16,hits.Length);i++){
                            var c=hits[i];
                            if(!c)continue;
                            var mc=c.TryCast<MeshCollider>();
                            if(!mc || mc.attachedRigidbody || mc.convex)continue;
                            var size=mc.bounds.size;
                            if(size.x<1 || size.z<1 || size.x>650 || size.z>650)continue;
                            var mesh=mc.sharedMesh;
                            if(!mesh || mesh.vertexCount<3 || mesh.vertexCount>180000)continue;
                            bool terrain=SceneModelLibrary.IsWalkableTerrain(null,mesh.name);
                            bool custom=false,adjacent=false;
                            for(var t=c.transform;t!=null;t=t.parent){
                                if(PlacedSceneRenderBudget.FindByRoot(t.gameObject) is {} placed){
                                    custom=true;
                                    adjacent=placed.WalkableTerrain==true && placed.UniqueId?.StartsWith("area_scene_",StringComparison.Ordinal)==true
                                        && !placed.UniqueId.StartsWith(own,StringComparison.Ordinal);
                                    break;
                                }
                                if(t.name.StartsWith("CRB",StringComparison.OrdinalIgnoreCase) ||
                                    t.name.StartsWith("SCS_",StringComparison.OrdinalIgnoreCase))custom=true;
                                if(!terrain && !t.name.StartsWith("zone",StringComparison.OrdinalIgnoreCase))
                                    terrain=SceneModelLibrary.IsWalkableTerrain(null,t.name);
                            }
                            if(adjacent || terrain && !custom && c.gameObject.scene.name.StartsWith("zone",StringComparison.OrdinalIgnoreCase))
                                jobs.Add(()=>AddNativeCover(mc,center,pieces,sea,adjacent));
                        }
                    });
                }
            });
        }

        static void AddNativeCover(MeshCollider c,Vector2 center,List<WorldChart.Footprint> pieces,float sea,bool adjacent){
            if(!c || !c.enabled || !c.gameObject.activeInHierarchy)return;
            var m=c.sharedMesh;
            if(!m)return;
            var copy=m.isReadable?null:ReadGeometry(m);
            if(!m.isReadable && copy==null)return;
            Vector3[] verts=copy?.Positions;
            if(verts==null)verts=m.vertices;
            var matrix=c.transform.localToWorldMatrix;
            var points=new float[verts.Length*3];
            for(int i=0;i<verts.Length;i++){
                var v=matrix.MultiplyPoint3x4(verts[i]);
                points[i*3]=v.x-center.x;points[i*3+1]=v.y;points[i*3+2]=v.z-center.y;
            }
            for(int s=0;s<m.subMeshCount;s++){
                int[] indices=copy?.Triangles[s];
                if(indices==null)indices=m.GetTriangles(s);
                if(indices.Length<3)continue;
                pieces.Add(new WorldChart.Footprint(0,0,0,0,0,0,false,0){
                    Cover=true,Adjacent=adjacent,Sea=sea,Points=points,Indices=indices
                });
            }
        }
    }
}
