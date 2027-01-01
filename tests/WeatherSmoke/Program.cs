using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Runtime.CompilerServices;

if(args.Length!=2)throw new ArgumentException("Expected game directory and path to CustomRanchBuilder.dll");
try{
    string game=args[0];
    AppDomain.CurrentDomain.AssemblyResolve+=(_,e)=>{
        foreach(var dir in new[]{"MelonLoader/Il2CppAssemblies","MelonLoader/net6","Mods"}){
            var path=Path.Combine(game,dir,new AssemblyName(e.Name).Name+".dll");
            if(File.Exists(path))return Assembly.LoadFrom(path);
        }
        return null;
    };
    var assembly=Assembly.LoadFrom(Path.GetFullPath(args[1]));
    var all=assembly.GetTypes();
    const BindingFlags flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance|BindingFlags.DeclaredOnly;
    Type Get(string name)=>all.Single(x=>x.Name==name);
    object Call(string type,string method,params object[] args)=>Get(type).GetMethods(flags)
        .Single(m=>m.Name==method&&m.GetParameters().Length==args.Length).Invoke(null,args);
    int count=0;
    foreach(var t in all.Where(t=>new[]{"WeatherColors","WorldWeather","WeatherProfile","CorralRegistrationHelper","RanchScreen","OceanWorlds","AreaMapService",
        "ExpansionDroneRoutes","SceneArtifactCleanup","SceneBuilderManager","WorldChart","WorldMapLayer","ChartStartup","WorldPortals","SpawnerManager","NaturalNodes","SceneCropHarvest","RanchNetwork","PlacedCellStreamer","GamepadHelper","ModKeybinds",
        "RealPlotFactory","PlotData","SurfaceContact","GardenDriver","SceneBuilderTool","RanchActors","RanchSession",
        "SpawnerMarkerLayer","SpawnerPlaceTool","VirtualCursor","InputHelper","SceneLifetime",
        "ToneShift","ToneTextures","BoxSelection","SceneFinish","SceneSelection","SceneThumbnailRenderer","SceneModelLibrary","SurfaceGrass","NativeSceneLoader","VanillaPlotHider","GrassHider"}.Contains(t.Name))){
        foreach(var m in t.GetMethods(flags).Where(m=>!m.ContainsGenericParameters&&!m.IsAbstract)){
            RuntimeHelpers.PrepareMethod(m.MethodHandle);count++;
        }
    }
    var api=new[]{"Assembly-CSharp","UnityEngine.VFXModule","UnityEngine.CoreModule"}.SelectMany(n=>
        Assembly.LoadFrom(Path.Combine(game,"MelonLoader/Il2CppAssemblies",n+".dll")).GetTypes()).ToArray();
    foreach(var (type,methods) in new Dictionary<string,string>{
        ["DroneNavPathfindUtil"]="GeneratePathNodes PathIsBlocked",
        ["VisualEffect"]="HasVector4 HasVector3 GetVector3 GetVector4 SetVector3 SetVector4",
        ["SiloStorage"]="GetRelevantAmmo InitAmmo SetModel InitModel get_Ammo get_AmmoSetReference",
        ["AmmoSlotManager"]="get__ammoModel SetModel",
        ["AmmoModel"]="Reset get_Slots",
        ["LandPlotModel"]="GetAmmoSet",
        ["WeatherSetDressing"]="OnEnable UpdateIntensity",
        ["SpawnActorActivity"]="Spawn set_ActorType",
        ["SpawnTemporaryObjectActivity"]="Spawn",
        ["Material"]="SetColor HasProperty HasColor HasTexture set_shader",
        ["PollenVFXControl"]="SetPollen",
        ["GameObjectActorModelIdentifiableIndex"]="Deregister",
        ["CullingGroupManager"]="UnregisterCullable",
        ["RainVFXControl"]="SetWetnessValues",
        ["ZoneDirector"]="OnDestroy",
        ["Region"]="OnDisable",
        ["SquashWobbleViaShader"]="SetGlobalArrayIndex"
    }){
        var t=api.First(x=>x.Name==type);
        foreach(var name in methods.Split(' ')){
            var found=t.GetMethods(flags).Where(m=>m.Name==name&&!m.ContainsGenericParameters).ToArray();
            if(found.Length==0)throw new Exception(type+"."+name);
            foreach(var m in found.Where(m=>!m.GetParameters().Any(p=>p.ParameterType==typeof(string))||type=="Material")){
                RuntimeHelpers.PrepareMethod(m.MethodHandle);count++;
            }
        }
    }
    Console.WriteLine("JIT / IL2CPP method checks PASS "+count);
    var quitting=Get("ModEntry").GetProperty("Quitting",flags);
    foreach(bool exit in new[]{false,true,false}){
        if(exit)Call("ModEntry","BeginShutdown");
        else quitting.SetValue(null,false);
        if((bool)Call("SceneLifetime","SceneAlive")==exit ||
            (bool)Call("SceneLifetime","HasIdentity",new object[]{null})==exit)
            throw new Exception("Incorrect lifetime guard");
        if(!exit && !(bool)Call("SceneLifetime","HasRegion",new object[]{null}))throw new Exception("Gameplay cleanup blocked");
    }
    Console.WriteLine("Exit guards and ordinary scene transitions PASS");
    string slime="SlimeDefinition.ModdedCrbTest";
    var profile=Get("WeatherProfile");
    string active="Slime Rain State Fields";
    object Read(object source)=>JsonSerializer.Deserialize(JsonSerializer.Serialize(source),profile);
    var old=Read(new{Active=active,Events=new Dictionary<string,object>{{active,new{Slime=slime,Intensity=52}}}});
    var legacy=JsonSerializer.SerializeToNode(old)["Events"][active];
    foreach(var name in new[]{"Rain","Puddle","Bolt","Lens"})
        if(legacy[name].GetValue<int>()!=-1)throw new Exception("Default "+name);
    Console.WriteLine("Legacy weather defaults PASS");
    foreach(var invalid in new[]{new{Rain=-2,Puddle=42,Lens=-1},new{Rain=1,Puddle=0x1000000,Lens=1},new{Rain=1,Puddle=1,Lens=0x1000000}}){
        var bad=Read(new{Events=new Dictionary<string,object>{{active,invalid}}});
        try{profile.GetMethod("Validate").Invoke(bad,null);throw new Exception("Invalid tint accepted");}
        catch(TargetInvocationException ex)when(ex.InnerException is InvalidDataException){}
    }
    var weather=Read(new{Active=active,Events=new Dictionary<string,object>{
        {active,new{Intensity=58,Slime=slime}},
        {"Rain Med State",new{Intensity=42,Rain=0,Puddle=0x55ee44,Lens=0x5abcfe}},
        {"Thunder Heavy State",new{Intensity=99,Rain=0x5522bb,Puddle=0x558811,Bolt=0xffffff}}
    }});
    var copy=profile.GetMethod("Snapshot").Invoke(weather,null);
    profile.GetProperty("Active").SetValue(weather,null);
    ((System.Collections.IDictionary)profile.GetProperty("Events").GetValue(weather)).Clear();
    if(JsonSerializer.SerializeToNode(copy)["Active"].GetValue<string>()!=active)throw new Exception("Snapshot changed");
    var id=Guid.NewGuid().ToString("N");
    var world=new{Version=1,Id=id,Name="Weather test",CustomWorld=true,Size=new[]{512,512,512},Weather=copy,
        Pieces=new{Structures=new[]{new{DefinitionId="free_floor",Scale=1,Position=new[]{0,0,0},Rotation=new[]{0,0,0,1}}}}};
    var package=JsonSerializer.Deserialize(JsonSerializer.Serialize(world),Get("AreaMapPackage"));
    var source=(byte[])Call("AreaMapService","Write",package);
    using var input=new MemoryStream(source);
    var result=((string,byte[],int,int))Call("ExpansionArchive","Build",input,null,null,null,null,null,null);
    var output=Path.Combine(AppContext.BaseDirectory,"fixtures");
    Directory.CreateDirectory(output);
    var path=(string)Call("ExpansionDll","Write",output,id,result.Item2,"WeatherCheck.dll");
    using var payload=(Stream)Call("ExpansionDll","Open",path);
    var restored=Call("AreaMapService","ReadManifest",payload);
    var decoded=Get("AreaMapPackage").GetProperty("Weather").GetValue(restored);
    if(JsonSerializer.Serialize(decoded)!=JsonSerializer.Serialize(copy)||
       JsonSerializer.SerializeToNode(decoded)["Events"].AsObject().Count!=3)throw new Exception("World DLL mismatch");
    Console.WriteLine("Weather DLL round trip PASS (slime, rain, puddle, bolts, black, auto defaults and intensity)");
}catch(Exception ex){Console.Error.WriteLine(ex);Environment.ExitCode=1;}
