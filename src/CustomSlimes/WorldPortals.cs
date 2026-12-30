using SlimeCorralSpawn.AreaMaps;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class WorldPortals
    {
        private const float Width = 2.35f;
        private const float Height = 3.25f;
        private const float Cool = 1.2f;
        private static Door _ranch, _world;
        private static float _cool;
        private static Vector3 _was;
        private static bool _hasWas;
        private static AreaMapPackage _target;
        internal record Connection(string Id,float[] Ranch,float[] World,float[] Direction);
        internal static Connection Link {get;private set;}

        internal static bool Ready => _ranch?.Root != null && _world?.Root != null;
        internal static bool Previewing(Vector3 pos)
        {
            var door = OceanWorlds.InWorld ? _ranch : _world;
            return door != null && (pos - door.Anchor).sqrMagnitude < 55f * 55f;
        }
        internal static void UpdateSky(int rgb) { if (_target != null) _target.WorldSky = rgb; }
        internal static void Arm() => _cool = Time.realtimeSinceStartup + Cool;
        internal static bool TryRanchExit(out Vector3 pos)
        {
            pos = _ranch != null ? _ranch.Exit : default;
            return _ranch?.Root != null;
        }
        internal static bool TryWorldExit(out Vector3 pos)
        {
            pos = _world != null ? _world.Exit : default;
            return _world?.Root != null;
        }
        internal static bool TryWorldAnchor(out Vector3 pos)
        {
            pos = _world?.Root != null ? _world.Root.transform.position : default;
            return _world?.Root != null;
        }

        private sealed class Door
        {
            internal GameObject Root;
            internal Transform Face;
            internal Vector3 Exit;
            internal Vector3 Anchor;
            internal Renderer Screen;
            internal Transform Sparks;
            internal Material Glow;
            internal Mesh Aperture, Rim, Trail;
            internal Material Shell, Trim;
            internal Mesh Outer, Inner, Studs;
        }

        internal static void Bind(AreaMapPackage map, Vector3 ranch, Vector3 ranchDir, Vector3 world, Vector3 worldDir)
        {
            if(map==null||string.IsNullOrEmpty(map.Id))return;
            Clear();
            _target = map;
            ranchDir.y = 0f;
            worldDir.y = 0f;
            if (ranchDir.sqrMagnitude < 0.01f) ranchDir = Vector3.forward;
            if (worldDir.sqrMagnitude < 0.01f) worldDir = Vector3.back;
            _ranch = Make("CRB.Portal.Ranch", ranch, ranchDir.normalized);
            _world = Make("CRB.Portal.World", world, worldDir.normalized);
            _cool = Time.realtimeSinceStartup + 0.45f;
            _hasWas = false;
            Link=new Connection(map.Id,new[]{ranch.x,ranch.y,ranch.z},new[]{world.x,world.y,world.z},new[]{worldDir.x,worldDir.z});
            if(Starlight.Networking.Multiplayer.IsHost)SaveData.RanchNetwork.Changed();
        }

        internal static void Clear(bool keepTextures = false)
        {
            if(Link!=null && Starlight.Networking.Multiplayer.IsHost)SaveData.RanchNetwork.Changed();
            Link=null;
            ReleaseView();
            Drop(ref _ranch);
            Drop(ref _world);
            _hasWas = false;
            _target = null;
        }

        internal static void Tick(Vector3 player)
        {
            if (!Ready) return;
            float now = Time.realtimeSinceStartup;
            if (RanchNavigation.Active){_hasWas=false;return;}
            if (!_hasWas) { _was = player; _hasWas = true; }
            if (now >= _cool)
            {
                if (!OceanWorlds.InWorld && _target!=null && Crossed(_ranch, _was, player))
                {
                    Arm();
                    OceanWorlds.Go(_target, Passage(_ranch, _world, player));
                    _hasWas=false;
                    return;
                }
                if (OceanWorlds.InWorld && _target?.Id==OceanWorlds.Environment?.PackageId && Crossed(_world, _was, player))
                {
                    Arm();
                    OceanWorlds.Go(null, Passage(_world, _ranch, player));
                    _hasWas=false;
                    return;
                }
            }
            _was = player;
            var active=OceanWorlds.InWorld?_world:_ranch;
            if((active.Anchor-player).sqrMagnitude<900f)
            {
                active.Sparks.localRotation=Quaternion.Euler(0,0,now*19f);
                active.Sparks.localScale=Vector3.one*(1.055f+.017f*Mathf.Sin(now*5));
            }
            if (OceanWorlds.InWorld) View(_world,_ranch,now);
            else View(_ranch,_world,now);
        }

        private static Door Make(string name, Vector3 pos, Vector3 forward)
        {
            var root = new GameObject(name);
            root.transform.position = pos;
            root.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
            var pivot=new GameObject("Aperture").transform;
            pivot.SetParent(root.transform,false);
            pivot.localPosition=Vector3.up*(Height*.5f);
            pivot.localScale=new Vector3(Width*.5f,Height*.5f,1);
            var glow=new Material(Shader.Find("HDRP/Unlit") ?? Shader.Find("Unlit/Color"));
            var color=name.EndsWith("World")?new Color(1,.25f,.025f):new Color(.02f,.58f,1);
            glow.color=color*3;
            if(glow.HasProperty("_UnlitColor"))glow.SetColor("_UnlitColor",color*3);
            if(glow.HasProperty("_EmissiveColor"))glow.SetColor("_EmissiveColor",color*9);
            var aperture=Ring(0,1,0);
            var rim=Ring(.962f,1.035f,1);
            // Rounded enamel housing, two brass lips and a rotating trail of glints.
            var trail=Beads(9,1.034f,.034f,.145f);
            var shell=new Material(glow);
            var trim=new Material(glow);
            Coat(shell,new Color(.042f,.116f,.177f));
            Coat(trim,new Color(1f,.68f,.24f));
            var outer=Tube(1.053f,.094f,.109f);
            var inner=Tube(1.123f,.022f,.082f);
            var studs=Beads(12,1.073f,.049f,.121f);
            Part(pivot,outer,shell);
            Part(pivot,inner,trim);
            Part(pivot,studs,trim);
            var screen=Part(pivot,aperture,glow);
            Part(pivot,rim,glow);
            var sparks=Part(pivot,trail,glow).transform;
            return new Door
            {
                Root=root, Anchor=pos, Screen=screen, Face=root.transform, Glow=glow,
                Shell=shell,Trim=trim,Outer=outer,Inner=inner,Studs=studs,
                Aperture=aperture,Rim=rim,Trail=trail,Sparks=sparks,
                Exit = pos + forward * 1.8f + Vector3.up * 1.15f
            };
        }

        private static Renderer Part(Transform parent, Mesh mesh, Material material)
        {
            var part=new GameObject("Portal");
            part.transform.SetParent(parent,false);
            part.AddComponent<MeshFilter>().sharedMesh=mesh;
            var r=part.AddComponent<MeshRenderer>();
            r.sharedMaterial=material;
            r.shadowCastingMode=ShadowCastingMode.Off;
            r.receiveShadows=false;
            return r;
        }

        private static void Coat(Material m, Color c)
        {
            if(m.HasProperty("_UnlitColor"))m.SetColor("_UnlitColor",c);
            if(m.HasProperty("_Color"))m.SetColor("_Color",c);
            if(m.HasProperty("_EmissiveColor"))m.SetColor("_EmissiveColor",c*.3f);
        }

        private static Mesh Tube(float radius,float width,float depth)
        {
            const int n=96,sides=12;
            var vertices=new Vector3[n*sides];
            var indices=new int[n*sides*6];
            for(int i=0;i<n;i++)for(int j=0;j<sides;j++){
                float a=i*2*Mathf.PI/n,b=j*2*Mathf.PI/sides;
                int k=i*sides+j,next=i*sides+(j+1)%sides;
                int u=(k+sides)%vertices.Length,v=(next+sides)%vertices.Length;
                float r=radius+width*Mathf.Cos(b);
                vertices[k]=new Vector3(r*Mathf.Cos(a),r*Mathf.Sin(a),depth*Mathf.Sin(b));
                int t=k*6;
                indices[t]=k;indices[t+1]=u;indices[t+2]=next;
                indices[t+3]=next;indices[t+4]=u;indices[t+5]=v;
            }
            var m=new Mesh{vertices=vertices,triangles=indices};m.RecalculateNormals();m.RecalculateBounds();return m;
        }

        private static Mesh Beads(int count,float radius,float size,float depth)
        {
            var vertices=new Vector3[count*2*9];
            var indices=new int[count*2*24];
            for(int i=0;i<count*2;i++){
                float a=(i%count)*2*Mathf.PI/count;
                float sign=i<count?1:-1;
                var axis=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0);
                var side=new Vector3(-axis.y,axis.x,0);
                var center=axis*radius+Vector3.forward*(depth*sign);
                float w=size*(i%count%3==0?1.26f:.73f);
                int k=i*9;
                vertices[k]=center+Vector3.forward*(sign*w*.55f);
                for(int j=0;j<8;j++){
                    float b=j*Mathf.PI*.25f;
                    vertices[k+j+1]=center+(axis*Mathf.Cos(b)+side*Mathf.Sin(b))*(w*(j%2==0?1:.47f));
                    int t=i*24+j*3;
                    indices[t]=k;indices[t+1]=k+1+j;indices[t+2]=k+1+(j+(sign>0?1:7))%8;
                }
            }
            var m=new Mesh{vertices=vertices,triangles=indices};m.RecalculateNormals();m.RecalculateBounds();return m;
        }

        private static Mesh Ring(float inside,float outside,int mode)
        {
            const int n=128;
            var v=new Vector3[n*4];
            var uv=new Vector2[v.Length];
            var tris=new System.Collections.Generic.List<int>();
            for(int i=0;i<n;i++)
            {
                float angle=i*2*Mathf.PI/n;
                int k=i*4;
                for(int j=0;j<4;j++)
                {
                    float r=(j==0||j==3)?inside:outside;
                    float z=mode==0?0:(j<2?.09f:-.09f);
                    var p=new Vector3(Mathf.Cos(angle)*r,Mathf.Sin(angle)*r,z);
                    v[k+j]=p;
                    uv[k+j]=new Vector2(.5f-.5f*p.x,.5f+.5f*p.y);
                }
                if(mode==2 && (i*7%43)>20)continue;
                int b=(k+4)%v.Length;
                for(int j=0;j<(mode==0?1:4);j++)
                {
                    int l=(j+1)%4;
                    tris.AddRange(new[]{k+j,k+l,b+l,k+j,b+l,b+j});
                }
            }
            var mesh=new Mesh {vertices=v,uv=uv,triangles=tris.ToArray()};
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Vector3 Passage(Door entry, Door exit, Vector3 player)
        {
            float x = Mathf.Clamp(entry.Face.InverseTransformPoint(player).x, -Width*.5f, Width*.5f);
            return exit.Exit - exit.Face.right * x;
        }

        private static bool Crossed(Door door, Vector3 from, Vector3 to)
        {
            if (door?.Face == null) return false;
            var t = door.Face;
            Vector3 a = t.InverseTransformPoint(from);
            Vector3 b = t.InverseTransformPoint(to);
            if (a.z <= 0f || b.z > 0f || (a-b).sqrMagnitude > 36f) return false;
            var contact = Vector3.Lerp(a,b,a.z/(a.z-b.z));
            float u=2f*contact.x/Width, v=2f*Mathf.Clamp(contact.y+.8f,.65f,Height)/Height-1f;
            return contact.y>=-.45f && u*u+v*v<=1;
        }

        private static void Drop(ref Door door)
        {
            if(door!=null)
            {
                Object.Destroy(door.Root);
                Object.Destroy(door.Glow);
                Object.Destroy(door.Aperture);
                Object.Destroy(door.Rim);
                Object.Destroy(door.Trail);
                Object.Destroy(door.Outer);Object.Destroy(door.Inner);Object.Destroy(door.Studs);
                Object.Destroy(door.Shell);Object.Destroy(door.Trim);
            }
            door = null;
        }
    }
}
