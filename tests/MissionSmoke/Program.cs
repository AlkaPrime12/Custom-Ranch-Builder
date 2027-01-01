using System.Reflection;
using Point = System.Numerics.Vector3;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;

try{
string game=args[0];
AppDomain.CurrentDomain.AssemblyResolve+=(_,e)=>{
    if(new AssemblyName(e.Name).Name=="SR2MP")throw new InvalidOperationException("Unexpected RT dependency");
    foreach(var dir in new[]{"MelonLoader/Il2CppAssemblies","MelonLoader/net6","Mods"}){
        var path=Path.Combine(game,dir,new AssemblyName(e.Name).Name+".dll");
        if(File.Exists(path))return Assembly.LoadFrom(path);
    }
    return null;
};
var asm=Assembly.LoadFrom(Path.GetFullPath(args[1]));
var types=asm.GetTypes();
const BindingFlags flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance|BindingFlags.DeclaredOnly;
Type Get(string name)=>types.Single(x=>x.Name==name);
object Call(object target,string method,params object[] args){
    var t=target is string type?Get(type):target.GetType();
    return t.GetMethods(flags).Single(m=>m.Name==method&&m.GetParameters().Length==args.Length)
        .Invoke(target is string?null:target,args);
}
object Load(string type,object value)=>JsonSerializer.Deserialize(JsonSerializer.Serialize(value),Get(type));
void Check(bool ok){if(!ok)throw new InvalidDataException("Mission invariant failed");}
void Reject(Action a){
    try{a();}catch(TargetInvocationException ex) when(ex.InnerException is InvalidDataException or InvalidOperationException){return;}
    throw new Exception("Invalid operation allowed");
}
Check(asm.GetReferencedAssemblies().Any(r=>r.Name=="Starlight"));
var locale=Get("Loc");
var current=locale.GetField("_cur",flags);
locale.GetField("_loaded",flags).SetValue(null,true);
using(var table=new StreamReader(asm.GetManifestResourceStream("CRB.Menu"))){
    int count=0;
    while(table.ReadLine() is string line){
        var values=line.Replace("\\n","\n").Split('\t');
        Check(values.Length==5&&values.All(s=>!string.IsNullOrWhiteSpace(s)));
        for(int lang=0;lang<6;lang++){
            current.SetValue(null,Enum.ToObject(current.FieldType,lang));
            string actual=(string)Call("Loc","Native","es",values[0]);
            if(actual!=(lang==0?"es":values[lang-1]))throw new Exception($"Locale {lang} mismatch for '{values[0]}' => '{actual}'");
        }
        count++;
    }
    Check(count>=607);
    Console.WriteLine($"PASS {count} menu entries in all 6 language modes");
}
current.SetValue(null,Enum.ToObject(current.FieldType,1));
Check((string)Call("BuilderLog","Text","[Inicio]")=="[Startup]");
current.SetValue(null,Enum.ToObject(current.FieldType,3));
Check((string)Call("BuilderLog","Text","[Inicio]")=="[Запуск]");
current.SetValue(null,Enum.ToObject(current.FieldType,1));
Console.WriteLine("PASS embedded CSV log translations in English and Russian");
var legacyText=(Dictionary<string,string[]>)locale.GetField("_t",flags).GetValue(null);
string Slots(string s)=>string.Join(",",System.Text.RegularExpressions.Regex.Matches(s,@"\{(\d+)[^{}]*\}").Select(m=>m.Groups[1].Value).Distinct().OrderBy(x=>x));
var gaps=legacyText.Where(kv=>kv.Value.Length!=6||kv.Value.Any(string.IsNullOrWhiteSpace)||kv.Value.Select(Slots).Distinct().Count()!=1).Select(kv=>kv.Key).ToList();
if(gaps.Count>0)throw new Exception("Missing locales or format arguments "+string.Join(", ",gaps));
Console.WriteLine($"PASS {legacyText.Count} legacy keys with 6 translations and matching format arguments");
foreach(var (device,family) in new[]{("DualSenseGamepadHID","PlayStation"),("DualShock4","PlayStation"),
    ("SwitchProControllerHID","Nintendo"),("XInputControllerWindows","Xbox"),("Steam Deck","Xbox"),("USB Gamepad","Generic")})
    Check(Call("GamepadHelper","Identify",device).ToString()==family);
var sections=new[]{0,1,2,3,5};
for(int idx=0;idx<sections.Length;idx++)
    foreach(int direction in new[]{-1,1})
        Check((int)Call("RanchScreen","NextSection",sections[idx],direction)==sections[(idx+direction+5)%5]);
Console.WriteLine("PASS controller families and settings navigation");
int ShiftRgb(int rgb,int h,int s,int l)=>(int)Call("ToneShift","Transform",rgb,h,s,l);
Check(ShiftRgb(0xff0000,120,0,0)==0x00ff00 && ShiftRgb(0x00ff00,120,0,0)==0x0000ff);
Check(ShiftRgb(0xff0000,-120,0,0)==0x0000ff && ShiftRgb(0x808080,55,87,0)==0x808080);
Check(ShiftRgb(0xff0000,0,-100,0)==0x808080 && ShiftRgb(0x2a79b0,0,0,100)==0xffffff);
Check(ShiftRgb(0xffffff,0,0,-100)==0 && ShiftRgb(0x3705a2,0,0,0)==0x3705a2);
var grade=Activator.CreateInstance(Get("ToneShift"),120,-13,17);
{
    const string multi = "CRB.parts.1:{\"-1\":{\"Source\":\"stone\",\"Tint\":0},\"1000000\":{\"Source\":\"grass\",\"Tint\":12}}";
    var partialFinish=(string)Call("SceneFinish","Recolored","CRB.parts.1:{\"2\":null,\"3\":{\"Source\":\"stone\"}}",91);
    using var partialDoc=JsonDocument.Parse(partialFinish.Substring("CRB.parts.1:".Length));
    Check(partialDoc.RootElement.GetProperty("3").GetProperty("Tint").GetInt32()==91);
    Check(partialDoc.RootElement.TryGetProperty("-1",out _) && !partialDoc.RootElement.TryGetProperty("2",out _));
    var multiPaint = (string)Call("SceneFinish","Recolored",multi,13579);
    using var doc = JsonDocument.Parse(multiPaint.Substring("CRB.parts.1:".Length));
    Check(doc.RootElement.GetProperty("1000000").GetProperty("Tint").GetInt32()==13579);
    Check(doc.RootElement.GetProperty("1000000").GetProperty("Source").GetString()=="grass");
    Check(doc.RootElement.GetProperty("-1").GetProperty("Source").GetString()=="stone");
    var indexRows = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(Get("SceneModelSaveEntry")));
    for(int i=0;i<5000;i++)indexRows.Add(Load("SceneModelSaveEntry",new{UniqueId="rock"+i}));
    int Index(string id)=>(int)Call("ModDataManager","SceneIndex",indexRows,id);
    Check(Index("rock0")==0);
    (indexRows[0],indexRows[4999])=(indexRows[4999],indexRows[0]);
    Check(Index("rock0")==4999 && Index("rock4999")==0 && Index("missing")==-1);
    var seenSlots = new HashSet<int>();
    for(int i=0;i<5000;i++)Check(seenSlots.Add(Index("rock"+i)));
    Check(indexRows.Count==5000 && !seenSlots.Contains(-1));
    // Exercise the actual paint path on unloaded models without constructing Unity renderers.
    var manager=Get("ModDataManager");
    var slot=manager.GetField("currentData",flags);
    var oldSlot=slot.GetValue(null);
    var scene=(System.Collections.IDictionary)Get("SceneBuilderManager").GetField("_placed",flags).GetValue(null);
    var modelType=Get("PlacedSceneModel");
    var recordType=Get("SceneModelSaveEntry");
    var fixture=Activator.CreateInstance(Get("ModSaveData"));
    Get("ModSaveData").GetProperty("SceneModels",flags).SetValue(fixture,indexRows);
    var paintIds=new List<string>{"structure"};
    Check(scene.Count==0);
    slot.SetValue(null,fixture);
    var edit=(IDisposable)Call("ModDataManager","BeginSceneEdit");
    try{
        for(int i=0;i<5000;i++){
            var id="rock"+i;
            var model=System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(modelType);
            modelType.GetField("UniqueId",flags).SetValue(model,id);
            scene.Add(id,model);
            paintIds.Add(id);
        }
        Call("SceneSelection","SetGroup",paintIds,false);
        var structures=(System.Collections.IList)Get("ModSaveData").GetProperty("Structures",flags).GetValue(fixture);
        var pieceType=Get("StructureSaveEntry");
        var saveStructure=manager.GetMethod("SaveStructure",flags);
        var surface=pieceType.GetProperty("Surface");
        var pieceId=pieceType.GetProperty("UniqueId");
        for (int i=0;i<5000;i++) {
            var savedFloor=Activator.CreateInstance(pieceType);
            pieceId.SetValue(savedFloor,"floor"+i);
            surface.SetValue(savedFloor,"CRB.mat/Grass");
            saveStructure.Invoke(null,new[]{savedFloor,(object)true});
        }
        Check(structures.Count==5000 && (string)surface.GetValue(structures[17])=="CRB.mat/Grass");
        (structures[17],structures[32])=(structures[32],structures[17]);
        var changedFloor=Activator.CreateInstance(pieceType);
        pieceId.SetValue(changedFloor,"floor17");
        surface.SetValue(changedFloor,"CRB.mat/Stone");
        saveStructure.Invoke(null,new[]{changedFloor,(object)true});
        Check(structures.Count==5000 && (string)surface.GetValue(structures[32])=="CRB.mat/Stone");
        Check((string)surface.GetValue(structures[17])=="CRB.mat/Grass");
        var reloadedFloor=JsonSerializer.Deserialize(JsonSerializer.Serialize(structures[32],pieceType),pieceType);
        Check((string)surface.GetValue(reloadedFloor)=="CRB.mat/Stone");
        Console.WriteLine("5000 structures, reordering and grass surface persistence PASS");
        var targets=(string[])Call("SceneSelection","PaintTargets");
        Check(targets.Length==5000 && targets[0]=="rock0" && targets[^1]=="rock4999");
        foreach(string id in targets)Call("SceneFinish","PaintPlaced",scene[id],-1,false,null,13579);
        Check(indexRows.Count==5000 && scene.Count==5000);
        foreach(var row in indexRows)Check((int)recordType.GetProperty("TintRgb",flags).GetValue(row)==13579);
        Check(!(bool)Call("SceneFinish","Commit",System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(modelType),null,1));
        Console.WriteLine("Mixed selection and 5000 unloaded models painted in place PASS");
        var batchIds = new HashSet<string>();
        for(int i=0;i<5000;i+=2){batchIds.Add("floor"+i);batchIds.Add("rock"+i);}
        var batchDelta = Call("ModDataManager","TakeSelection",batchIds);
        var batchModels = (System.Collections.IList)Get("ModSaveData").GetProperty("SceneModels").GetValue(batchDelta);
        var batchFloors = (System.Collections.IList)Get("ModSaveData").GetProperty("Structures").GetValue(batchDelta);
        Check(batchModels.Count==2500 && batchFloors.Count==2500 && indexRows.Count==2500 && structures.Count==2500);
        Check(Index("rock0")==-1 && Index("rock4999")>=0);
        foreach(var row in batchModels)Call("ModDataManager","SaveSceneModel",Call(row,"Copy"));
        foreach(var row in batchFloors)saveStructure.Invoke(null,new[]{row,(object)true});
        Check(indexRows.Count==5000 && structures.Count==5000);
        var batchRestored = Call("ModDataManager","FinishTarget","rock0");
        Check((int)recordType.GetProperty("TintRgb").GetValue(batchRestored)==13579);
        Check((string)surface.GetValue(Call("ModDataManager","FindStructure",structures,"floor32"))=="CRB.mat/Grass");
        Check((string)surface.GetValue(Call("ModDataManager","FindStructure",structures,"floor17"))=="CRB.mat/Stone");
        for(int i=0;i<256;i++){
            var single=Call("ModDataManager","TakeSelection",new HashSet<string>{"rock"+i});
            Check(Index("rock"+i)==-1 && Index("rock4999")>=0);
            Check(((System.Collections.IList)Call(single,"get_SceneModels")).Count==1);
        }
        Check(indexRows.Count==4744 && structures.Count==5000);
        Console.WriteLine("Mixed batch delete and restore across 10000 entries and repeated indexed deletes PASS");
    }finally{
        Call("SceneSelection","Clear");
        scene.Clear();
        manager.GetField("pendingEdit",flags).SetValue(null,false);
        edit.Dispose();
        slot.SetValue(null,oldSlot);
    }
    var springType=Get("PortalViewModel").GetMethod("Stabilize",flags).GetParameters()[0].ParameterType;
    Check(springType.GetMethod("LateUpdate",flags)?.ReturnType==typeof(void));
    Check(springType.GetMethod("UpdateCameraLag",flags)?.ReturnType==typeof(void));
    float Weight(float dt)=>(float)Call("PortalViewModel","Blend",dt);
    Check(Weight(0)==0 && Weight(.02f)>0 && Weight(.02f)<1);
    Check(Math.Abs(1-Weight(.02f)-Math.Pow(1-Weight(.01f),2))<.00001);
    Console.WriteLine("Multi-material tint, reordered 5000-model index and viewmodel damping PASS");
}
{
    var copies=Enumerable.Range(0,24).Select(i=>"copy"+i).ToList();
    Call("SceneSelection","SelectCopies",copies);
    for(int i=24;i<5000;i++)Call("SceneSelection","AddFromDuplicate",copies,"copy"+i);
    Call("SceneSelection","AddFromDuplicate",copies,"copy150");
    Check((int)Call("SceneSelection","get_Count")==5000);
    Call("SceneSelection","Clear");
    Call("SceneSelection","AddFromDuplicate",copies,"copy5000");
    Check((int)Call("SceneSelection","get_Count")==0);
}
{
    object Selector(object source)=>Activator.CreateInstance(Get("ExpansionParts"),flags,null,new[]{source},null);
    var areaSource=Load("AreaMapPackage",new{Id=Guid.NewGuid().ToString("N"),Name="Coast",Size=new[]{100,50,100},
        WorldOrigin=new[]{10,20,30},Pieces=new{SceneModels=new[]{
            new{Key="CustomSnowRamp",Zone="zoneBluffs_Area4",Position=new[]{-20,2,10},Rotation=new[]{0,0,0,1}},
            new{Key="treeMoonflower01",Zone="zoneFields",Position=new[]{20,3,-10},Rotation=new[]{0,0,0,1}}
        }}});
    Get("AreaMapPackage").GetProperty("ManifestOnly",flags).SetValue(areaSource,true);
    var picker=Selector(areaSource);
    int Mask(int group)=>(int)Call(picker,"Mask",group);
    Check(Mask(1)==1 && Mask(2)==1<<29 && Mask(0)==(Mask(1)|Mask(2)));
    Reject(()=>Call(picker,"Create",0,0));
    Reject(()=>Call(picker,"Create",1,Mask(2)));
    var cut=Call(picker,"Create",1,Mask(1));
    Check((float)Get("AreaMapPackage").GetField("SectionAnchorY",flags).GetValue(cut)==2f);
    var view=JsonSerializer.SerializeToElement(cut,Get("AreaMapPackage"));
    Check(view.GetProperty("WorldOrigin")[0].GetSingle()==-10 && view.GetProperty("WorldOrigin")[2].GetSingle()==40);
    var cutModels=view.GetProperty("Pieces").GetProperty("SceneModels");
    Check(cutModels.GetArrayLength()==1 && cutModels[0].GetProperty("Position")[0].GetSingle()==0);
    Check(cutModels[0].GetProperty("Position")[1].GetSingle()==2);
    Check(JsonSerializer.SerializeToElement(areaSource,Get("AreaMapPackage")).GetProperty("Pieces")
        .GetProperty("SceneModels")[0].GetProperty("Position")[0].GetSingle()==-20);
    if(Environment.GetEnvironmentVariable("CRB_TEST_EXPANSION") is string file){
        using var payload=(Stream)Call("ExpansionDll","Open",file);
        var sampleMap=Call("AreaMapService","ReadManifest",payload);
        var samplePicker=Selector(sampleMap);
        int sum=0;
        for(int group=1;group<=3;group++){
            int mask=(int)Call(samplePicker,"Mask",group);
            if(mask==0)continue;
            var fragment=Call(samplePicker,"Create",group,mask);
            int n=(int)Call(fragment,"get_PieceCount");
            sum+=n;
            Console.WriteLine($"Expansion category {group}: {n} pieces");
        }
        Check(sum==(int)Call(sampleMap,"get_PieceCount"));
    }
    bool Flight(Point start,Point end,float max,Func<Point,Point,bool> clear,out Point[] path)
    {
        object[] inputs={start,end,max,clear,null};
        bool ok=(bool)Call("ExpansionDroneRoutes","TryFlight",inputs);
        path=(Point[])inputs[4];
        return ok;
    }
    Point dock=new(-15,1,0), feeder=new(11,2,0);
    bool Ice(Point a,Point b)=>a.X==b.X || Math.Min(a.Y,b.Y)>5;
    Check(Flight(dock,feeder,64,Ice,out var path));
    var previous=dock;
    foreach(var waypoint in path.Append(feeder)){
        Check(Ice(previous,waypoint) && Point.DistanceSquared(previous,waypoint)<=64.01f);
        previous=waypoint;
    }
    Check(Flight(dock,feeder,100,(a,b)=>a.X==b.X || Math.Abs(a.Z)>4,out var around));
    Check(around.All(p=>Math.Abs(p.Z)>4));
    var upper=new Point(11,19,0);
    foreach (var (from,to) in new[]{(dock,upper),(upper,dock)}) {
        Check(Flight(from,to,64,Ice,out var steep));
        previous=from;
        foreach (var step in steep.Append(to)) {
            Check(Ice(previous,step) && Point.DistanceSquared(previous,step)<=64.01f);
            previous=step;
        }
    }
    Check(!Flight(dock,upper,float.Epsilon,Ice,out _));
    Check(!Flight(dock,upper,float.NaN,Ice,out _));
    int probes=0;
    Check(!Flight(dock,feeder,400,(a,b)=>{probes++;return false;},out _) && probes<=5);
    Check(!Flight(dock,feeder,1,(a,b)=>true,out _));
    Check(!Flight(dock,dock,100,(a,b)=>true,out _));
    Check((bool)Call("ExpansionDroneRoutes","Intersects",30f,-30f,0f,12f));
    Check(!(bool)Call("ExpansionDroneRoutes","Intersects",30f,80f,0f,12f));
    uint GrassMask(float min,float max)=>(uint)Call("SurfaceGrass","SampleMask",min,max);
    Check(GrassMask(-40,40)==65535 && GrassMask(-10,-1)==0 && GrassMask(19,28)==0);
    Check(GrassMask(-.08f,.08f)==1 && GrassMask(17.4f,18)==32768 && GrassMask(.4f,.7f)==0);
    for(int i=0;i<16;i++){
        float point=i*1.16f;
        Check(GrassMask(point-.09f,point+.09f)==1u<<i);
    }
    int samples=System.Numerics.BitOperations.PopCount(GrassMask(5,10));
    Check(samples*samples==16);
    Console.WriteLine($"Grass grid, isolated 5x5 floor: {samples*samples} candidate rays out of 256 PASS");
    Check(!(bool)Call("GrassHider","Overlap",-10f,-1f,0f,2f));
    Check((bool)Call("GrassHider","Overlap",-10f,1f,0f,2f));
    Check((bool)Call("SurfaceGrass","NearGrid",-11,3,-8,4,-5,0));
    Check(!(bool)Call("SurfaceGrass","NearGrid",60,80,62,81,0,0));
    Check((bool)Call("SurfaceGrass","NearGrid",-400,-400,400,400,10,10));
    Console.WriteLine("Drone clearance, lateral bypass, blocked routes, and local grass updates PASS");
    Console.WriteLine("Expansion sections, terrain filters, original location and source isolation PASS");
}
var savedFinish=(string)Call("SceneFinish","Shifted","CRB.mat/Stone",grade);
Check(Call("SceneFinish","ToneOf",savedFinish).Equals(grade));
Check((string)Call("SceneFinish","Shifted",savedFinish,Activator.CreateInstance(Get("ToneShift")))=="CRB.mat/Stone");
Call("SceneSelection","SetGroup",new List<string>{"a","b","b"},false);
Call("SceneSelection","SetGroup",new List<string>{"b","c"},true);
Check((int)Get("SceneSelection").GetProperty("Count",flags).GetValue(null)==3);
Call("SceneSelection","Clear");
var many=Enumerable.Range(0,10000).Select(i=>"stress-"+i).ToList();
var timer=System.Diagnostics.Stopwatch.StartNew();
Call("SceneSelection","SetGroup",many,false);
Call("SceneSelection","SetGroup",many,true);
timer.Stop();
Check((int)Call("SceneSelection","get_Count")==many.Count && (bool)Call("SceneSelection","Contains",many[^1]));
Call("SceneSelection","Clear");
Check((int)Call("SceneSelection","get_Count")==0 && !(bool)Call("SceneSelection","Contains",many[0]));
Console.WriteLine($"PASS 10000 selection IDs plus duplicate batch in {timer.Elapsed.TotalMilliseconds:F2} ms, then clear");
Console.WriteLine("PASS relative hue, saturation, lightness, finish roundtrip and additive box selection");
Check((int)Call("SceneThumbnailRenderer","Side","plotv7/garden")==384);
Check((int)Call("SceneThumbnailRenderer","Side","zone/rock")==110);
var samplePath=Path.GetTempFileName();
try{
    foreach(int thumbSide in new[]{110,384}){
        var raw=new byte[thumbSide*thumbSide*4];
        new Random(thumbSide).NextBytes(raw);
        using(var file=File.Create(samplePath)){
            using var bw=new BinaryWriter(file);
            bw.Write(0x53435431u);bw.Write(thumbSide);bw.Write(thumbSide);bw.Flush();
            using var gz=new System.IO.Compression.GZipStream(file,System.IO.Compression.CompressionLevel.Fastest,true);
            gz.Write(raw);
        }
        Check(raw.SequenceEqual((byte[])Call("SceneThumbnailRenderer","ReadThumbnail",samplePath,thumbSide)));
        Check(Call("SceneThumbnailRenderer","ReadThumbnail",samplePath,thumbSide==384?110:384)==null);
        using(var stream=File.OpenWrite(samplePath))stream.SetLength(28);
        Check(Call("SceneThumbnailRenderer","ReadThumbnail",samplePath,thumbSide)==null);
    }
}finally{File.Delete(samplePath);}
Console.WriteLine("PASS thumbnail size, RGBA roundtrip and truncated data");
Check(Get("ModEntry").BaseType.FullName=="MelonLoader.MelonMod");
{
    // A fresh process has no Unity world, actors or loaded save.
    var boot = RuntimeHelpers.GetUninitializedObject(Get("ModEntry"));
    Call(boot,"OnFixedUpdate");
    Call(boot,"OnGUI");
    Call(boot,"OnLateUpdate");
    Call(boot,"OnSceneWasUnloaded",0,"StandaloneStart");
    Check(!(bool)Get("ModEntry").GetField("_startedGameplay",flags).GetValue(boot));
    Check(!(bool)Get("GamePatches").GetField("dronePatchAttempted",flags).GetValue(null));
    Console.WriteLine("Title screen callbacks leave gameplay and drone routing idle PASS");
}
Check(asm.CustomAttributes.Count(a=>a.AttributeType.Name=="MelonInfoAttribute")==1);
Check(!types.Any(t=>t.CustomAttributes.Any(a=>a.AttributeType.Name=="StarlightLoadExpansionAttribute")));
foreach(var type in new[]{"Encounter","WorldEncounters","ModEntry","PrismCallbacks"})
    foreach(var m in Get(type).GetMethods(flags))if(!m.ContainsGenericParameters)RuntimeHelpers.PrepareMethod(m.MethodHandle);
Console.WriteLine("MelonMod entry point, no duplicate expansion attribute, encounter bindings PASS");
Check(!asm.GetReferencedAssemblies().Any(r=>r.Name=="SR2MP"));
var multiplayer=Assembly.LoadFrom(Path.Combine(game,"Mods","Starlight.dll")).GetType("Starlight.Networking.Multiplayer");
Check(!(bool)multiplayer.GetProperty("IsInstalled").GetValue(null) && !(bool)multiplayer.GetProperty("IsClient").GetValue(null));
Call("RanchNetwork","Tick");
Check(!(bool)Get("RanchNetwork").GetField("subscribed",flags).GetValue(null));
Console.WriteLine("Starlight present, no RT assembly or network subscription in offline mode PASS");
Check((string)Call("ModDataManager","SlotKey","20261216144818_4")=="game_20261216144818_4");
Check(Call("ModDataManager","SlotKey"," ")==null && Call("ModDataManager","SlotKey",new object[]{null})==null);
Check((string)Call("ModDataManager","SlotKey","a/b")=="game_a_b");
foreach(var type in new[]{"StartupTrace","ModDataManager"})
    foreach(var m in Get(type).GetMethods(flags))if(!m.ContainsGenericParameters)RuntimeHelpers.PrepareMethod(m.MethodHandle);
Call("StartupTrace","Reset");
Call("StartupTrace","Mark","inactive");
Check(!(bool)Get("StartupTrace").GetProperty("Warming",flags).GetValue(null));
Console.WriteLine("Live save directory identity, empty slot and startup trace reset PASS");
foreach(var type in new[]{"WorldMapLayer","OceanWorlds","WorldChart"})
    foreach(var m in Get(type).GetMethods(flags))if(!m.ContainsGenericParameters)RuntimeHelpers.PrepareMethod(m.MethodHandle);
var ocean=Load("AreaZoneSaveEntry",new {Name="Ocean Studio",CustomWorld=true,Origin=new[]{2600f,64f,2600f}});
Check((bool)Call("OceanWorlds","Contains",ocean,2596.914f,2603.772f));
Check(!(bool)Call("OceanWorlds","Contains",ocean,545.5612f,363.811f));
Check(!(bool)Call("OceanWorlds","Contains",ocean,3624f,2600f));
Check(!(bool)Call("OceanWorlds","Contains",Load("AreaZoneSaveEntry",new{CustomWorld=false,Origin=new[]{2600f,64f,2600f}}),2596.914f,2603.772f));
Console.WriteLine("Ocean Studio restored coordinates, ranch, adjacent world and vanilla exclusion PASS");
var guard=Get("SanctuaryLoad");
var prefix=guard.GetMethod("BeforeSetModel",flags)!;
var room=prefix.GetParameters()[0].ParameterType;
var roomData=prefix.GetParameters()[1].ParameterType;
var theme=roomData.GetMethod("GetTheme")!.ReturnType;
Check(room.GetMethod("SetModel",new[]{roomData})?.ReturnType==typeof(void));
Check(room.GetProperty("_model")?.SetMethod!=null);
var handle=room.GetMethod("InstantiateTheme",new[]{theme,typeof(bool)})!.ReturnType;
Check(handle.GetMethod("IsValid")?.ReturnType==typeof(bool));
Check(room.GetMethod("OnThemeInstantiated",new[]{handle,typeof(bool)})!=null);
foreach(var m in guard.GetMethods(flags))RuntimeHelpers.PrepareMethod(m.MethodHandle);
foreach(bool world in new[]{false,true})
    foreach(bool queued in new[]{false,true})
        foreach(bool resolved in new[]{false,true})
            Check((bool)Call("SanctuaryLoad","NeedsAsync",world,queued,resolved)==(world && resolved && !queued));
Console.WriteLine("Sanctuary room native bindings, world-only asynchronous path and scene queue exclusion PASS");
foreach(var type in new[]{"WorldStory","WorldMission","AreaZoneSaveEntry","MissionLog","WorldStation","MissionItems","MissionStations","WorldDemand"})
    foreach(var m in Get(type).GetMethods(flags))if(!m.ContainsGenericParameters)RuntimeHelpers.PrepareMethod(m.MethodHandle);
var name="Puerto de cristal";
var original=Guid.NewGuid().ToString("N");
var next=Guid.NewGuid().ToString("N");
var link=Guid.NewGuid().ToString("N");
var podId=Guid.NewGuid().ToString("N");
var district=new{Name="Harbor",Points=new[]{new[]{-18,30},new[]{12,30},new[]{12,54},new[]{-18,54}},
    Hidden=true,Node=new[]{-11,2,26},Icon="Fields",Tint=0x42bb92};
var districtValue=Load("MapDistrict",district);
Check((bool)Call(districtValue,"Valid"));
Check(!(bool)Call(districtValue,"ShowLabel",20f,20f));
Call(districtValue,"set_Revealed",true);
var districtList=(System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(Get("MapDistrict")));
districtList.Add(districtValue);
var freshDistricts=(System.Collections.IList)Call("MapDistrict","Fresh",districtList);
Check(!(bool)Call(freshDistricts[0],"get_Revealed") && (bool)Call(districtValue,"get_Revealed"));
Check(!(bool)Call(districtValue,"ShowLabel",0f,40f));
Check((bool)Call(districtValue,"ShowLabel",20f,40f));
Check(!(bool)Call("MapDistrict","Same",districtList,freshDistricts));
Check(!(bool)Call(Load("MapDistrict",new{district.Name,district.Points,HideLabel=true}),"ShowLabel",20f,40f));
Check(!(bool)Call(Load("MapDistrict",new{district.Name,Points=new[]{new[]{0,0},new[]{0,12},new[]{12,0}}}),"ShowLabel",20f,40f));
{
    var floor=new{UniqueId="area_structure_demo_1",DefinitionId="free_floor",Position=new[]{2,5,10}};
    object Rock(string id,float y=5f,string model="rock")=>new{UniqueId=id,Key=model,Zone="Fields",Position=new[]{2f,y,10f}};
    var repairSave=Load("ModSaveData",new{SceneModels=new[]{Rock("area_scene_demo_2",MathF.BitIncrement(5f)),
        Rock("area_scene_demo_3"),Rock("mine",5f,"tree"),Rock("same"),Rock("area_scene_other_4")},
        Structures=new[]{floor},Plots=new[]{new{UniqueId="area_plot_demo_0"}}});
    var incoming=Load("ModSaveData",new{SceneModels=new[]{Rock("area_scene_demo_2")},Structures=new[]{floor},
        Plots=new[]{new{UniqueId="area_plot_demo_0"}}});
    var cut=Call("AreaSelection","Repair",repairSave,incoming,"demo");
    HashSet<string> RemovedSet(string field)=>(HashSet<string>)Get("AreaSelection").GetField(field,flags).GetValue(cut);
    Check(RemovedSet("Models").SetEquals(new[]{"area_scene_demo_3","same"}));
    Check(RemovedSet("Structures").SetEquals(new[]{floor.UniqueId}));
    Check(RemovedSet("Zones").SetEquals(new[]{"demo"}) && RemovedSet("Plots").Count==0);
    var rockId=(string)Call(((System.Collections.IList)Call(incoming,"get_SceneModels"))[0],"get_UniqueId");
    Check(rockId!="area_scene_demo_2" && (string)Call("AreaSelection","Owner",rockId)=="demo");
    Check(((System.Collections.IList)Call(incoming,"get_Plots")).Count==0);
    Console.WriteLine("Repair preserves moved pieces, neighbouring installations, plots and other models PASS");
}
Check((bool)Call(districtValue,"Inside",1f,45f) && !(bool)Call(districtValue,"Inside",1f,55f));
Check(!(bool)Call(Load("MapDistrict",new{district.Name,district.Points,Hidden=true}),"Valid"));
Check(!(bool)Call(Load("MapDistrict",new{district.Name,Points=new[]{new[]{0,0},new[]{1,1},new[]{2,2}}}),"Valid"));
Check((int)Call("OceanWorlds","BlendSky",0x88ccee,0x15113b,12f)==0x88ccee);
Check((int)Call("OceanWorlds","BlendSky",0x88ccee,0x15113b,23f)==0x15113b);
Check((int)Call("OceanWorlds","BlendSky",0x88ccee,0,23f)==0x88ccee);
Check((int)Call("OceanWorlds","BlendSky",0x88ccee,0x15113b,6f)==(int)Call("OceanWorlds","BlendSky",0x88ccee,0x15113b,18f));
Check(Math.Abs((float)Call("OceanWorlds","IslandWater",-2f,1.5f)-.35f)<.01f);
Check((float)Call("OceanWorlds","IslandWater",2f,3.15f)==2f);
Check((float)Call("OceanWorlds","IslandWater",2f,18f)==2f);
Console.WriteLine("District validation, point containment, island water, day and night transitions PASS");
var pod=new{Id=podId,Items=new{fruit=3,veggie=4},Blueprints=new[]{"Bridge","Lamp"},Item="plort",Amount=12,Blueprint="Gadget",MissionId=link,Position=new[]{1,0,1}};
var gordo=new{Id=Guid.NewGuid().ToString("N"),Gordo="Cotton",Position=new[]{8,0,8}};
var draft=Load("WorldStory",new{Missions=new object[]{
    new{Sender="A",Subject="Hola",Message="Llegaste"},
    new{Sender="B",Subject="Puerto",Message="Llegá al puerto",Reach=true,X=18,Y=5,Z=-40,Radius=3,LinkId=link}
}});
var story=Call(draft,"Publish",original,name,"ALKA","Mundo original",false);
var weather=new{Active="Rain Med State",Events=new Dictionary<string,object>{{"Rain Med State",new{Intensity=70,Rain=0x112233,Puddle=0x334455}}}};
object Pack(string id,string title,object definition,string summary){
    var pkg=Load("AreaMapPackage",new{Version=1,Id=id,Name=title,Author="ALKA",Description=summary,CustomWorld=true,
        Size=new[]{512,512,512},WorldSky=123456,WorldNightSky=0x28346a,Districts=new[]{district},WorldSea=654321,Weather=weather,Story=definition,
        Pieces=new{Encounters=JsonSerializer.Serialize(definition).Contains(link)?new object[]{pod,gordo}:Array.Empty<object>(),
            Structures=new[]{new{DefinitionId="free_floor",Scale=1,Position=new[]{0,0,0},Rotation=new[]{0,0,0,1}}}}});
    Reject(()=>Call("AreaMapService","SaveExpansion",pkg,null,null,null));
    using var input=new MemoryStream((byte[])Call("AreaMapService","Write",pkg));
    var result=((string,byte[],int,int))Call("ExpansionArchive","Build",input,null,null,null,null,null,null);
    var path=(string)Call("ExpansionDll","Write",Path.Combine(AppContext.BaseDirectory,"fixtures"),id,result.Item2,id+".dll");
    using var bytes=(Stream)Call("ExpansionDll","Open",path);
    return Call("AreaMapService","ReadManifest",bytes);
}
var first=Pack(original,name,story,"Mundo original");
var parts=Call(first,"get_Pieces");
var encounters=(System.Collections.IList)Call(parts,"get_Encounters");
Check(encounters.Count==2 && (int)Call(first,"get_PieceCount")==3);
var linkedPod=encounters[0];
Check(((Dictionary<string,int>)Call(linkedPod,"get_Items"))["veggie"]==4);
Check(((string[])Call(linkedPod,"get_Blueprints")).SequenceEqual(new[]{"Bridge","Lamp"}));
Check((bool)Call(Load("Encounter",new{pod.Id,pod.Position,pod.Items,pod.Blueprints,Dispensed=7}),"Valid"));
Check(!(bool)Call(Load("Encounter",new{pod.Id,pod.Position,pod.Items,pod.Blueprints,Dispensed=8}),"Valid"));
Check(!(bool)Call(Load("Encounter",new{pod.Id,pod.Position,Blueprints=new[]{"A","A"}}),"Valid"));
Check(!(bool)Call(Load("Encounter",new{pod.Id,pod.Position,Items=new{a=99}}),"Valid"));
Check((string)Call(linkedPod,"get_Blueprint")=="Gadget" && (int)Call(linkedPod,"get_Amount")==12);
Check((string)Call(encounters[1],"get_Gordo")=="Cotton" && (bool)Call(encounters[1],"Valid"));
Check((bool)Call("Encounter","ValidId","area_encounter_"+original+"_1"));
Check(!(bool)Call("Encounter","ValidId","area_encounter_wrong_1"));
Check(!(bool)Call(Load("Encounter",new{Id=podId,Position=pod.Position,Item="pink",Amount=21}),"Valid"));
Check(!(bool)Call(Load("Encounter",new{Id=podId,Position=pod.Position,Gordo="g",Blueprint="x"}),"Valid"));
Check(!(bool)Call(Load("Encounter",new{Id=podId,Position=pod.Position}),"Valid"));
Reject(()=>Call("AreaMapService","ValidateNetwork",parts,true));
Call("AreaMapService","ValidateNetwork",parts,false);
var done=Load("ModSaveData",new{Encounters=new object[]{
    new{Id=podId,Item="plort",Amount=12,Dispensed=12,Done=true,Position=pod.Position},
    new{Id=gordo.Id,Gordo="Cotton",Fed=8,Position=gordo.Position}}});
Call("AreaMapService","ValidateNetwork",done,false);
Reject(()=>Call("AreaMapService","ValidateNetwork",Load("ModSaveData",new{Encounters=new[]{pod,pod}}),false));
var finishedWorld=JsonSerializer.SerializeToNode(first);
finishedWorld["Pieces"]=JsonSerializer.SerializeToNode(done);
Reject(()=>Call("AreaMapService","Write",Load("AreaMapPackage",finishedWorld)));
Console.WriteLine("Pod + blueprint, Gordo, host-only network, runtime progress, fresh world DLL PASS");
var fake=JsonSerializer.SerializeToNode(first);
fake["LocalStudio"]=true;
var external=Load("AreaMapPackage",fake);
Check(!(bool)Get("AreaMapPackage").GetField("LocalStudio",flags).GetValue(external));
var studio=Load("AreaZoneSaveEntry",new{PackageId=original,CustomWorld=true,LocalStudio=true,Story=draft});
Check(!(bool)Call(studio,"get_Published"));
Call(studio,"ValidateStory");
Console.WriteLine("Local studio persists, DLL cannot grant itself editing access PASS");
var imported=Call("WorldStory","From",first);
var zone=Load("AreaZoneSaveEntry",new{Id="zone",PackageId=original,CustomWorld=true,Story=imported,
    Districts=new[]{new{district.Name,district.Points,district.Node,district.Hidden,Revealed=true,HideLabel=true}},Origin=new[]{2600,64,2600},Size=new[]{512,512,512}});
Check((bool)Call(zone,"get_Published"));
Check(!(bool)Call(linkedPod,"Available",zone));
Check((bool)Call(zone,"ReadMission",0));
Check(!(bool)Call(zone,"ReadMission",0));
Check(!(bool)Call(zone,"Visit",18f,5f,-40f));
Check(!(bool)Call(linkedPod,"Available",zone));
Check((bool)Call(zone,"ReadMission",1));
Check((bool)Call(linkedPod,"Available",zone));
Check(!(bool)Call(zone,"Visit",18f,9f,-40f));
var data=Load("ModSaveData",new{AreaZones=new[]{zone}});
Call("AreaMapService","ValidateNetwork",data,false);
var packet=Load("RanchPacket",new{Revision=3,Rows=new Dictionary<string,string>{{"zzone",JsonSerializer.Serialize(zone)}}});
var frames=(string[])Call(packet,"Split",2048);
var receiver=Activator.CreateInstance(Get("RanchPacket").GetNestedType("Receiver",flags));
object received=null;
for(int i=0;i<frames.Length;i++)received=Call(receiver,"Receive",3,i,frames.Length,frames[i],1.0,2048);
var rows=(Dictionary<string,string>)Call(received,"get_Rows");
var guest=JsonSerializer.Deserialize(rows["zzone"],Get("AreaZoneSaveEntry"));
Call(guest,"ValidateStory");
var guestDistrict=((System.Collections.IList)Call(guest,"get_Districts"))[0];
Check((bool)Call(guestDistrict,"get_Revealed") && (bool)Call(guestDistrict,"get_HideLabel"));
Check((string)Call(guestDistrict,"get_Name")=="Harbor" && ((float[])Call(guestDistrict,"get_Node")).SequenceEqual(new[]{-11f,2f,26f}));
Console.WriteLine("RanchPacket mission, district name, node, unlock and label setting roundtrip PASS");
Check((bool)Call(guest,"Visit",18f,5f,-40f));
Check(!(bool)Call(guest,"Visit",18f,5f,-40f));
Check((int)Call(guest,"get_Completed")==2);
Check((bool)Call(linkedPod,"Available",guest));
Call(guest,"RestartStory");
Check(!(bool)Call(linkedPod,"Available",guest));
Check((bool)Call(Load("Encounter",new{Item="x",Position=pod.Position}),"Available",guest));
Console.WriteLine("Linked pods hidden until acceptance, visible after completion, hidden on restart PASS");
Console.WriteLine("Mission workflow, save data, packet relay, duplicate and distance checks PASS");
var snapshotRows=Enumerable.Range(0,10000).ToDictionary(i=>"m"+i,i=>"{\"Key\":\"Grass\",\"Index\":"+i+"}");
var hostSnapshot=Load("RanchPacket",new{Revision=4,Full=true,Rows=snapshotRows});
var chunks=((Task<string[]>)Call(hostSnapshot,"SplitSnapshot")).GetAwaiter().GetResult();
Check(chunks.Length>1 && chunks.SequenceEqual((string[])Call(hostSnapshot,"Split",2048)));
for(int i=0;i<chunks.Length;i++)received=Call(receiver,"Receive",4,i,chunks.Length,chunks[i],2.0,2048);
var decodedRows=(Dictionary<string,string>)Call(received,"get_Rows");
Check(decodedRows.Count==snapshotRows.Count && snapshotRows.All(pair=>decodedRows[pair.Key]==pair.Value));
Console.WriteLine("10,000 model host snapshot, wire format and reassembly PASS");
var livePlot=Activator.CreateInstance(Get("PlotData"));
var savedPlot=Load("PlotSaveEntry",new{PlotType="Corral",PlotSize="Size05x05",IsEditable=true,
    Position=new float[3],Scale=new float[3],Rotation=new float[4]});
bool PlotUnchanged()=>(bool)Call("ModDataManager","SamePlot",savedPlot,livePlot);
Check(PlotUnchanged());
Get("PlotData").GetField("GardenCropId").SetValue(livePlot,"Carrot");
Check(!PlotUnchanged());
Get("PlotSaveEntry").GetProperty("GardenCropId").SetValue(savedPlot,"Carrot");
Check(PlotUnchanged());
var liveSilo=(System.Collections.IList)Get("PlotData").GetField("SiloContent").GetValue(livePlot);
var slotRecord=Activator.CreateInstance(Get("SiloSlotData"));
liveSilo.Add(slotRecord);
Check(!PlotUnchanged());
((System.Collections.IList)Call(savedPlot,"get_SiloContent")).Add(Activator.CreateInstance(Get("SiloSlotEntry")));
Check(PlotUnchanged());
Get("SiloSlotData").GetField("Count").SetValue(slotRecord,9);
Check(!PlotUnchanged());
Console.WriteLine("Plot change detection, crop and in-place silo edits PASS");
var revision=Call(imported,"Publish",next,"Puerto II","Otra persona","Cambios",true);
var second=Pack(next,"Puerto II",revision,"Cambios");
var json=JsonSerializer.SerializeToNode(second);
var meta=json["Story"];
Check(meta["OriginalId"].GetValue<string>()==original && meta["OriginalName"].GetValue<string>()==name);
Check(meta["Creator"].GetValue<string>()=="ALKA" && meta["Description"].GetValue<string>()=="Mundo original");
Check(meta["Contributors"][0].GetValue<string>()=="Otra persona" && json["Description"].GetValue<string>()=="Cambios");
Check(meta["Missions"].ToJsonString()==JsonSerializer.SerializeToNode(story)["Missions"].ToJsonString());
Check(json["Completed"]==null && meta["Completed"]==null && json["Pieces"]["AreaZones"].AsArray().Count==0);
Check(json["Districts"][0]["Name"].GetValue<string>()=="Harbor" && json["WorldNightSky"].GetValue<int>()==0x28346a);
Check(json["WorldSky"].GetValue<int>()==123456 && json["WorldSea"].GetValue<int>()==654321);
Check(json["Weather"]["Events"]["Rain Med State"]["Puddle"].GetValue<int>()==0x334455);
Check(JsonSerializer.SerializeToNode(story)["Contributors"].AsArray().Count==0);
Console.WriteLine("Two DLLs, consent gate, preserved origin, revision, weather and fresh progress PASS");
json["Author"]="Override";
Reject(()=>Call("AreaMapService","Write",Load("AreaMapPackage",json)));
meta["Missions"][0]["Radius"]=99;
Reject(()=>Call(Load("WorldStory",meta),"Validate",true));
Call(guest,"set_Completed",999);
Reject(()=>Call(guest,"ValidateStory"));
Console.WriteLine("Invalid credits, out-of-range mission and impossible progress rejected PASS");
var terminal=Guid.NewGuid().ToString("N");
var dispatch=Load("WorldStory",new{
    Stations=new[]{new{Id=terminal,Name="Puerto",X=-42,Y=0,Z=128,Yaw=90}},
    Missions=new object[]{
        new{Sender="A",Subject="Pedido",Message="Recursos",StationId=terminal,RancherId="r1",
            Needs=new[]{new{Item="plort",Amount=2},new{Item="fruit",Amount=1},new{Item="slime",Amount=1}}},
        new{Sender="B",Subject="Listo",Message="Gracias",StationId=terminal,RancherId="r2",DelayMinutes=90}
    }
});
var source=Call(dispatch,"Publish",original,name,"ALKA","Mundo original",false);
var saved=Call("WorldStory","From",Pack(original,name,source,"Mundo original"));
var play=Load("AreaZoneSaveEntry",new{CustomWorld=true,PackageId=original,Story=saved});
Call(play,"ValidateStory");
bool Give(string id)=>(bool)Call(play,"Deposit",terminal,0,id);
bool IntakeOpen(string station,int step)=>(bool)Call("MissionStations","CanReceive",play,station,step);
Check(!IntakeOpen(terminal,0));
Check(!Give("fruit") && (bool)Call(play,"ReadMission",0));
Check(IntakeOpen(terminal,0) && !IntakeOpen("wrong",0) && !IntakeOpen(terminal,1));
Check(!(bool)Call(play,"Deposit","wrong",0,"fruit") && !Give("other"));
Check(Give("plort") && Give("slime") && !Give("slime"));
var progress=JsonSerializer.SerializeToNode(play);
play=Load("AreaZoneSaveEntry",progress);
Call(play,"ValidateStory");
Check(IntakeOpen(terminal,0) && Give("fruit") && Give("plort") && !Give("plort"));
Check(!IntakeOpen(terminal,0));
Console.WriteLine("Mission intake, station isolation, plorts and reload PASS");
Check((int)Call(play,"get_Completed")==1);
Call(play,"set_ReadyAt",100d);
play=Load("AreaZoneSaveEntry",play);
Call(play,"ValidateStory");
Check(!(bool)Call(play,"ReadMission",1) && !(bool)Call(play,"Release",99d));
Check((bool)Call(play,"Release",100d) && (bool)Call(play,"ReadMission",1));
Check((int)Call(play,"get_Completed")==2);
Call(play,"RestartStory");
Call(play,"ValidateStory");
Check((int)Call(play,"get_Completed")==0 && !Give("fruit"));
progress["Delivered"][0]=3;
Reject(()=>Call(Load("AreaZoneSaveEntry",progress),"ValidateStory"));
var bad=JsonSerializer.SerializeToNode(saved);
bad["Missions"][0]["Needs"][1]["Item"]="plort";
Reject(()=>Call(Load("WorldStory",bad),"Validate",true));
bad=JsonSerializer.SerializeToNode(saved);
bad["Stations"].AsArray().Clear();
Reject(()=>Call(Load("WorldStory",bad),"Validate",true));
Console.WriteLine("Intercom DLL, partial deliveries, wrong items, limits, cooldown and restart PASS");
var parallel=Load("AreaZoneSaveEntry",new{Story=new{
    Stations=new[]{new{Id=terminal,Name="Intercom 1"}},
    Missions=new object[]{
        new{Sender="Viktor",Subject="A",Message="A",StationId=terminal,RancherId="r1",Needs=new[]{new{Item="wax",Amount=2}}},
        new{Sender="Ogden",Subject="B",Message="B",StationId=terminal,RancherId="r2",Needs=new[]{new{Item="hen",Amount=1}}},
        new{Sender="Ogden",Subject="C",Message="C",StationId=terminal,RancherId="r2",Continuation=true}
    }
}});
Check(!(bool)Call(parallel,"SwitchTo",2));
Check((bool)Call(parallel,"ReadMission",0) && (bool)Call(parallel,"Deposit",terminal,0,"wax"));
Check((bool)Call(parallel,"SwitchTo",1) && (bool)Call(parallel,"ReadMission",1));
parallel=Load("AreaZoneSaveEntry",parallel);
Call(parallel,"ValidateStory");
Check((bool)Call(parallel,"Active",0) && (bool)Call(parallel,"Active",1));
Check((string)Call(Call(parallel,"get_Pending"),"get_Sender")=="Ogden");
Check(!(bool)Call(parallel,"Deposit",terminal,1,"wax") && (bool)Call(parallel,"Deposit",terminal,1,"hen"));
Check((bool)Call(parallel,"ReadMission",2) && (int)Call(parallel,"CountAt",0,0)==1);
Call(parallel,"ValidateStory");
Check((bool)Call(parallel,"Deposit",terminal,0,"wax") && (int)Call(parallel,"get_Completed")==3);
Console.WriteLine("Intercom concurrent orders, reload, dependencies and out-of-order completion PASS");
if(args.Length>2){
    var slots=JsonNode.Parse(File.ReadAllText(args[2]))["AreaZones"].AsArray();
    foreach(var slot in slots){
        var zoneCopy=Load("AreaZoneSaveEntry",slot);
        Call(zoneCopy,"ValidateStory");
        var missions=slot["Story"]?["Missions"]?.AsArray();
        if(missions==null || missions.Count<2)continue;
        int focus=(int)Call(zoneCopy,"get_Step");
        if(focus>=missions.Count)continue;
        var before=JsonSerializer.Serialize(zoneCopy);
        for(int i=0;i<missions.Count;i++){
            if(i==focus || missions[i]["StationId"]?.ToString()!=missions[focus]["StationId"]?.ToString() ||
               !(bool)Call(zoneCopy,"SwitchTo",i))continue;
            zoneCopy=Load("AreaZoneSaveEntry",zoneCopy);
            Call(zoneCopy,"ValidateStory");
            var selected=Call(zoneCopy,"get_Pending");
            Check((string)Call(selected,"get_RancherId")==missions[i]["RancherId"]?.ToString());
            Check((bool)Call(zoneCopy,"SwitchTo",focus));
            Check(JsonNode.Parse(before).ToJsonString()==JsonSerializer.Serialize(zoneCopy));
            Console.WriteLine($"Saved intercom {missions[focus]["Sender"]} -> {missions[i]["Sender"]} -> original progress PASS");
        }
    }
}
var chart=Get("WorldChart");
int Biome(string zone,bool grass)=>(int)Call("WorldChart","BiomeColor",zone,"",grass);
Check(Biome("zoneStrand",true)!=Biome("zoneFields",true));
Check(Biome("zonePowderfall",false)!=Biome("zoneEmber",false));
Check((bool)Call("WorldChart","IceCrown","icetree01_bare_0"));
Check((int)Call("WorldChart","NaturalColor",0x328abb,0x745266,true,false,false)==0x328abb);
Check((bool)Call("WorldChart","IsCrystal","iceshard06"));
Check((int)Call("WorldChart","NaturalColor",0x56d4ff,0xbbbbbb,false,true,false)==0x56d4ff);
Check((int)Call("WorldChart","NaturalColor",0xb1acce,0x806bad,false,false,false)==0x806bad);
var ridgeFixture=new Dictionary<int,(float y,int color)>();
for(int j=0;j<12;j++)for(int i=0;i<40;i++)
    ridgeFixture[(j+25)*100+i+20]=(20-Math.Abs(j-5)*2,j==5?0x277cf97:0x1b1acce);
Check(!(bool)Call("WorldChart","ShadeRidge",ridgeFixture,100,30f,100f));
Check((bool)Call("WorldChart","ShadeRidge",ridgeFixture,100,100f,100f));
Check(ridgeFixture.Count==480 && ridgeFixture[3020].y==20 && ridgeFixture.Values.All(v=>v.color>>24==9));
Check(ridgeFixture[3020].color!=ridgeFixture[2520].color);
Console.WriteLine("Biome, ice crown, mineral colors and selective ridge relief PASS");
AppDomain.CurrentDomain.SetData("CustomRanchBuilder.ChartDirectory",Path.Combine(AppContext.BaseDirectory,"fixtures","charts"));
var climate=chart.GetNestedType("Climate",flags);
var shapes=Activator.CreateInstance(typeof(List<>).MakeGenericType(chart.GetNestedType("Footprint",flags)));
int[] Draw(int clouds,int intensity)=>(int[])Call("WorldChart","Draw",shapes,650f,600f,
    Activator.CreateInstance(climate,0x135789,clouds,0x111177,intensity));
var clear=Draw(0xFF8855,0);
var changed=Draw(0x334455,0);
var rain=Draw(0x334455,100);
var mid=clear.Length/2+(int)Math.Sqrt(clear.Length)/2;
Check(clear[0]==0xFF8855 && changed[0]==0x334455 && clear[mid]==changed[mid]);
Check(rain[0]!=changed[0] && rain[mid]!=changed[mid]);
Console.WriteLine("World map cloud edges, independent water and weather changes PASS");
var footprint=chart.GetNestedType("Footprint",flags);
object Kind(string key)=>Call("WorldChart","Identify",key.ToLowerInvariant());
int Pigment(string key,int rgb)=>(int)Call("WorldChart","SurfaceTint",Kind(key),rgb);
int Blue(int c)=>c&255;
int Green(int c)=>c>>8&255;
int Red(int c)=>c>>16&255;
foreach(var sandName in new[]{"moundSand01b","envReefSand01","moundSand_Transition","envReefSand01_transitionWet","dune02"}){
    int sandColor=Pigment(sandName,0x32bd6a);
    Check(Red(sandColor)>Green(sandColor)&&Green(sandColor)>Blue(sandColor));
}
Check(Kind("envReefSand01_transitionWet").ToString()=="WetTransition");
Check(Kind("SandyYellowCoral").ToString()=="Normal");
Check(Kind("PlatformRoundMoss").ToString()=="Moss");
Check(Kind("objdecoFieldsFlowers01").ToString()=="Flower");
Check(Kind("FlowerLampPink").ToString()=="Normal");
Check((int)Call("WorldChart","Bloom","indigoflowers",null)==0xb398ff);
Console.WriteLine("Dry sand, wet transitions, moss, flower colors and prop exclusions PASS");
Check(Call("WorldChart","TerrainKind","zoneStrand_Area5","rockLayered05 · 76337adf").ToString()=="Sand");
Check(Call("WorldChart","TerrainKind","zoneFields_Area3","rocklayered07").ToString()=="Normal");
Console.WriteLine("Strand layered beach vs Fields rock PASS");
void VerifyLocalTiles(object snapshot,bool fixture){
    var zoneType=Get("AreaZoneSaveEntry");
    var entries=Activator.CreateInstance(typeof(List<>).MakeGenericType(zoneType));
    var tiles=(System.Collections.IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(zoneType,Get("ModSaveData")));
    var before=JsonSerializer.Serialize(snapshot);
    Call("WorldMapLayer","CollectAreas",snapshot,entries,tiles);
    Check(JsonSerializer.Serialize(snapshot)==before);
    var ids=new HashSet<string>();
    foreach(var value in tiles.Values){
        var local=JsonNode.Parse(JsonSerializer.Serialize(value));
        foreach(string list in new[]{"SceneModels","Structures","Polygons"})
            foreach(var row in local[list].AsArray())Check(ids.Add(row["UniqueId"].ToString()));
    }
    if(fixture)Check(ids.SetEquals(new[]{"tree","sand","wall","floor"}));
    else Console.WriteLine($"Unzoned save objects {ids.Count}, local tiles {tiles.Count}");
}
VerifyLocalTiles(Load("ModSaveData",new{
    AreaZones=new[]{new{Id="exp",Origin=new[]{0,0,0},Size=new[]{100,100,100},CustomWorld=false},
        new{Id="studio",Origin=new[]{2600,64,2600},Size=new[]{512,512,512},CustomWorld=true}},
    SceneModels=new[]{new{UniqueId="tree",Position=new[]{563,19,351}},new{UniqueId="sand",Position=new[]{556,21,326}},
        new{UniqueId="area_scene_exp_1",Position=new[]{-100,1,250}},new{UniqueId="studioTree",Position=new[]{2572,65,2582}},
        new{UniqueId="inside",Position=new[]{12,4,13}}},
    Structures=new[]{new{UniqueId="wall",Position=new[]{-410,4,-300}}},
    Polygons=new[]{new{UniqueId="floor",Verts=new[]{-100,2,2,-103,2,3,-104,2,4}}}
}),true);
Console.WriteLine("Unzoned buildings, models and floors without duplicate expansion or world rows PASS");
bool SameCrop(string a,string b)=>(bool)Call("SceneCropHarvest","SameResource",a,b);
Check(SameCrop("IdentifiableType.LemonFruit","IdentifiableType.LemonFruit"));
Check(!SameCrop("IdentifiableType.LemonFruit","IdentifiableType.CarrotVeggie"));
Check(!SameCrop(null,null) && !SameCrop("",""));
{
    var parked=(System.Collections.IDictionary)Get("PlacedCellStreamer").GetField("parked",flags).GetValue(null);
    var floor=RuntimeHelpers.GetUninitializedObject(Get("PlacedSceneModel"));
    var instance=floor.GetType().GetField("LiveInstanceId",flags);
    instance.SetValue(floor,81);
    Check(!(bool)Call("PlacedCellStreamer","IsParked",floor));
    parked.Add(floor,81);
    try {
        Check((bool)Call("PlacedCellStreamer","IsParked",floor));
        instance.SetValue(floor,82);
        Check(!(bool)Call("PlacedCellStreamer","IsParked",floor));
    } finally { parked.Remove(floor); }
}
bool TerrainChecked(bool waiting,bool checkedArea,int missing,bool floors) =>
    (bool)Call("RestorePolicy","TerrainChecked",waiting,checkedArea,missing,floors);
Check(TerrainChecked(false,true,0,false));
Check(!TerrainChecked(true,true,0,false) && !TerrainChecked(false,false,0,false));
Check(!TerrainChecked(false,true,1,false) && !TerrainChecked(false,true,0,true));
bool ScanStructures(int floors,int details,bool arriving)=>(bool)Call("RestorePolicy","ScanStructures",floors,details,arriving);
Check(ScanStructures(0,96,true) && !ScanStructures(1,96,true));
Check(!ScanStructures(0,96,false) && ScanStructures(0,0,false));
for(int mode=0;mode<=2;mode++){
    float Reach(bool terrain,float scale,int phase)=>(float)Call("RestorePolicy","Reach",mode,terrain,scale,phase);
    bool Release(float wait,bool remote,bool nearby,bool chart)=>(bool)Call("RestorePolicy","Release",mode,wait,remote,nearby,chart);
    bool Gate(float wait,bool remote,bool terrain)=>(bool)Call("RestorePolicy","ReleaseWithTerrain",mode,wait,remote,terrain,true,true);
    Check(!Gate(0,false,false) && !Gate(7.9f,false,false) && Gate(8,false,false));
    Check(Gate(0,true,false) && Gate(0,false,true));
    Check(Reach(true,1,0)>Reach(false,1,0) && Reach(true,4,0)>Reach(true,1,0));
    Check(Reach(false,1,0)<Reach(false,1,1) && Reach(false,1,1)<Reach(false,1,2));
    Check(!Release(0,false,false,true) && Release(0,false,true,true));
    float deadline=mode switch {0=>3,1=>5,_=>8};
    Check(Release(0,true,false,false) && Release(deadline,false,false,false) && !Release(deadline-.01f,false,false,false));
    Check(Reach(false,1,0)==new[]{48f,72f,108f}[mode] && Reach(true,1,0)==Reach(false,1,0)+48);
    Check(Release(0,false,true,false)==(mode!=2));
}
Console.WriteLine("Arrival terrain, progressive distance, late RT snapshot and bounded map wait PASS");
Check((int)Call("WorldChart","Daylight",0)==0 && (int)Call("WorldChart","Daylight",0xffffff)==0xffffff);
int jadeLight=(int)Call("WorldChart","Daylight",0x327864);
Check(Green(jadeLight)>140 && Green(jadeLight)>Blue(jadeLight) && Blue(jadeLight)>Red(jadeLight));
int snow=Pigment("iceSnowPile01",0xa3a5be);
Check(Blue(snow)>239 && Green(snow)>220 && Red(snow)>205);
int ice=Pigment("IceShard01",0xf5c859);
Check(Blue(ice)>230 && Blue(ice)>Red(ice)+105);
Check(Pigment("labyBlock_Block01",0xddd7ca)==Pigment("labyBlock_Block01",0x78778a));
Check(Pigment("rockFields08",0x8855aa)==0x8855aa);
var blueRock=Enumerable.Repeat(0x3369aa,160).Concat(Enumerable.Repeat(0xefbe64,96)).ToArray();
int albedo=(int)Call("WorldChart","RockAlbedo",0xefbe64,blueRock);
Check(Blue(albedo)>Red(albedo)+60);
int meadow=(int)Call("WorldChart","MeadowTone",Biome("zoneFields_Area1",true),0x6d8084);
Check(Green(meadow)>Red(meadow)+50 && Green(meadow)>Blue(meadow)+30);
var lightRock=Activator.CreateInstance(Get("ToneShift"),-109,100,100);
var darkRock=Activator.CreateInstance(Get("ToneShift"),-44,100,-100);
var mineralSource=new[]{0x728fbf,0x627fae,0x929292};
var greenCap=(int[])Call("WorldChart","MineralPattern",mineralSource,0x658acb,lightRock,true);
var iceCap=(int[])Call("WorldChart","MineralPattern",mineralSource,0x658acb,darkRock,true);
Check(greenCap.All(c=>Green(c)>Red(c)+40 && Green(c)>Blue(c)+40));
Check(iceCap.All(c=>Green(c)>Red(c)+50 && Blue(c)>Red(c)+50));
Check(greenCap[0]!=greenCap[1] && mineralSource[0]==0x728fbf && mineralSource[2]==0x929292);
Console.WriteLine("Fields meadow, Bluffs mineral caps at both lightness limits and shared albedo isolation PASS");
Check((int)Call("WorldChart","RockAlbedo",0xefbe64,Enumerable.Repeat(0xefbe64,256).ToArray())==0xefbe64);
Check(!(bool)Call("WorldChart","IceCrown","auroraicetree"));
int[] ProjectStyle(string key,int rgb,bool crystals=false){
    var obj=Activator.CreateInstance(footprint,0f,0f,5f,5f,0f,Pigment(key,rgb),true,1);
    footprint.GetProperty("Style",flags).SetValue(obj,Kind(key));
    footprint.GetProperty("Crystal",flags).SetValue(obj,crystals);
    var group=Activator.CreateInstance(shapes.GetType());
    ((System.Collections.IList)group).Add(obj);
    var samples=new Dictionary<int,(float y,int color)>();
    for(int j=0;j<10;j++)for(int i=0;i<10;i++)
        samples[(j+10)*32+i+10]=(j,Pigment(key,rgb)|(crystals?0x4000000:0));
    Call("WorldChart","FinishProjection",group,samples,32,10f,10f);
    return samples.Values.Select(p=>p.color&0xffffff).ToArray();
}
var aurora=ProjectStyle("AuroraIceTree",0x328abb);
Check(aurora.Any(c=>Green(c)>Red(c)+50) && aurora.Any(c=>Red(c)>Green(c)+50));
var carousel=ProjectStyle("CarouselPrismatic",2817891-1);
Check(carousel.All(c=>Blue(c)>Green(c) && Blue(c)>Red(c)));
var prism=ProjectStyle("labyrinthCoreRadiantShardPile_01",0xffc16f,true);
Check(prism.Distinct().Count()>=5 && prism.Any(c=>Blue(c)>Red(c)+60) && prism.Any(c=>Red(c)>Green(c)+35));
Check(ProjectStyle("IceCube01",0xaaaaaa,true).Length>140);
Console.WriteLine("Snow, blue ice, prismatic piles, smooth slabs, AuroraIceTree and CarouselPrismatic PASS");
var piece=Activator.CreateInstance(footprint,0f,0f,32f,32f,0f,0xee546b,false,2);
footprint.GetProperty("Points",flags).SetValue(piece,new float[]{-16,5,-16,16,5,-16,-16,5,16});
footprint.GetProperty("Indices",flags).SetValue(piece,new[]{0,1,2});
((System.Collections.IList)shapes).Add(piece);
var painted=Draw(0xFF8855,0);
int side=(int)Math.Sqrt(painted.Length);
Check(painted[mid-12*side-12]!=clear[mid-12*side-12] && painted[mid+12*side+12]==clear[mid+12*side+12]);
Console.WriteLine("Triangular chart outline, no bounding-box fill PASS");
var localOverlay=(int[])Call("WorldChart","Atlas","test/base/@local/2/1",shapes,100f,100f,Activator.CreateInstance(climate),true,null);
Check(localOverlay.Length==768*768 && localOverlay[360*768+360]!=0 && localOverlay[420*768+420]==0);
Check(localOverlay.All(c=>(c>>24)==0));
Console.WriteLine("Local map tile geometry and transparent ground outside the model PASS");
var mapped=Activator.CreateInstance(footprint,0f,0f,32f,32f,0f,0x808080,false,2);
footprint.GetProperty("Points",flags).SetValue(mapped,new float[]{-16,5,-16,16,5,-16,-16,5,16});
footprint.GetProperty("Indices",flags).SetValue(mapped,new[]{0,1,2});
footprint.GetProperty("UV",flags).SetValue(mapped,new float[]{0,0,1,0,0,1});
footprint.GetProperty("Pattern",flags).SetValue(mapped,Enumerable.Range(0,256).Select(i=>i%16<8?0xff0000:0x0000ff).ToArray());
((System.Collections.IList)shapes)[0]=mapped;
var uvMap=(int[])Call("WorldChart","DrawOverlay",shapes,100f,100f);
int uvSide=(int)Math.Sqrt(uvMap.Length),basePixel=(uvSide/2-160)*uvSide+uvSide/2;
Check(Red(uvMap[basePixel-80])>Blue(uvMap[basePixel-80]) && Blue(uvMap[basePixel+80])>Red(uvMap[basePixel+80]));
Console.WriteLine("Per-triangle albedo sampling at UV coordinates PASS");
footprint.GetProperty("Source",flags).SetValue(mapped,"fixed-surface");
int[] PaintMap(int color){
    footprint.GetProperty("Pattern",flags).SetValue(mapped,Enumerable.Repeat(color,256).ToArray());
    ((System.Collections.IList)shapes)[0]=mapped;
    return (int[])Call("WorldChart","Atlas","test/base/@local/3/1",shapes,100f,100f,Activator.CreateInstance(climate),true,null);
}
int paintPixel=360*768+360;
var redMap=PaintMap(0xff0000);
var blueMap=PaintMap(0x0000ff);
Check(Red(redMap[paintPixel])>Blue(redMap[paintPixel]) && Blue(blueMap[paintPixel])>Red(blueMap[paintPixel]));
Check(blueMap.SequenceEqual(PaintMap(0x0000ff)));
Console.WriteLine("Equal-detail map texture change and cache reuse PASS");
footprint.GetProperty("Stone",flags).SetValue(piece,true);
((System.Collections.IList)shapes)[0]=piece;
var overlay=(int[])Call("WorldChart","DrawOverlay",shapes,100f,100f);
Check(overlay[0]==0 && overlay.Any(c=>c!=0) && overlay.Any(c=>c!=0 && Math.Abs((c>>16)-(c&255))<40));
Console.WriteLine("Transparent expansion map and stone edges PASS");
footprint.GetProperty("Sea",flags).SetValue(piece,5.1f);
((System.Collections.IList)shapes)[0]=piece;
Check(((int[])Call("WorldChart","DrawOverlay",shapes,100f,100f)).All(c=>c==0));
footprint.GetProperty("Points",flags).SetValue(piece,new float[]{-16,0,-16,16,12,-16,-16,0,16});
((System.Collections.IList)shapes)[0]=piece;
var coast=(int[])Call("WorldChart","DrawOverlay",shapes,100f,100f);
Check(coast.Any(c=>c!=0) && coast.Count(c=>c!=0)<overlay.Count(c=>c!=0)/2);
Check(coast.SequenceEqual((int[])Call("WorldChart","DrawOverlay",shapes,100f,100f)));
Console.WriteLine("Submerged triangle, sloped coast and repeated layers PASS");
var partsList=(System.Collections.IList)shapes;
var bank=(float)Call("WorldChart","BankLevel",0f,new List<float>{-10f,-4.62f,-4.7f,-4.65f});
Check(bank< -5 && bank> -6);
object GroundTest(float height,bool cover){
    var obj=Activator.CreateInstance(footprint,0f,0f,32f,32f,0f,0xb1acce,false,0);
    footprint.GetProperty("Points",flags).SetValue(obj,new float[]{-16,height,-16,16,height,-16,-16,height,16});
    footprint.GetProperty("Indices",flags).SetValue(obj,new[]{0,1,2});
    footprint.GetProperty("Floor",flags).SetValue(obj,true);
    footprint.GetProperty("Stone",flags).SetValue(obj,true);
    footprint.GetProperty("Cap",flags).SetValue(obj,0x77cf97);
    footprint.GetProperty("Sea",flags).SetValue(obj,bank);
    footprint.GetProperty("Cover",flags).SetValue(obj,cover);
    return obj;
}
int TestBank(){
    var img=(int[])Call("WorldChart","DrawOverlay",shapes,100f,100f);
    int n=(int)Math.Sqrt(img.Length);
    return img[(n/2-64)*(n+1)];
}
partsList[0]=GroundTest(bank-.1f,false);
var grassy=TestBank();
{
    var summit=GroundTest(3f,false);
    footprint.GetProperty("Cap",flags).SetValue(summit,0xeef2f0);
    footprint.GetProperty("Pattern",flags).SetValue(summit,Enumerable.Repeat(0x121122,256).ToArray());
    footprint.GetProperty("TopPattern",flags).SetValue(summit,Enumerable.Repeat(0xfafaf5,256).ToArray());
    partsList[0]=summit;
    int upper=TestBank();
    Check((upper>>16&255)>165);
    footprint.GetProperty("TopPattern",flags).SetValue(summit,Enumerable.Repeat(0x228763,256).ToArray());
    partsList[0]=summit;
    int vein=TestBank();
    Check((vein>>8&255)>(vein>>16&255)+35);
    footprint.GetProperty("Meadow",flags).SetValue(summit,true);
    footprint.GetProperty("Cap",flags).SetValue(summit,meadow);
    footprint.GetProperty("TopPattern",flags).SetValue(summit,Enumerable.Repeat(0xd5d5d5,256).ToArray());
    partsList[0]=summit;
    int field=TestBank();
    Check(Green(field)>Red(field)+34 && Green(field)>Blue(field)+12);
    footprint.GetProperty("Meadow",flags).SetValue(summit,false);
    footprint.GetProperty("Cap",flags).SetValue(summit,iceCap[0]);
    footprint.GetProperty("TopPattern",flags).SetValue(summit,Enumerable.Repeat(iceCap[0],256).ToArray());
    partsList[0]=summit;
    int cyan=TestBank();
    Check(Green(cyan)>Red(cyan)+50 && Blue(cyan)>Red(cyan)+50);
    footprint.GetProperty("Glow",flags).SetValue(summit,2);
    partsList[0]=summit;
    int molten=TestBank();
    Check((molten>>16&255)>(molten&255)+50);
    partsList[0]=GroundTest(bank-.1f,false);
    Console.WriteLine("Upper albedo, jade detail and lava emission PASS");
}
Check(grassy!=0 && ((grassy>>8)&255)>(grassy>>16));
var turfMap=(int[])Call("WorldChart","DrawOverlay",shapes,100f,100f);
int turfSide=(int)Math.Sqrt(turfMap.Length);
int turfRim=turfMap[((int)Math.Ceiling(.34*turfSide)+2)*turfSide+turfSide/2-64];
Check(turfRim!=0 && (turfRim>>8&255)+12<(grassy>>8&255));
var shard=Activator.CreateInstance(footprint,0f,0f,.02f,.02f,0f,0x56d4ff,false,1);
footprint.GetProperty("Points",flags).SetValue(shard,new float[]{0,4,0,.02f,4,0,0,4,.02f});
footprint.GetProperty("Indices",flags).SetValue(shard,new[]{0,1,2});
footprint.GetProperty("Crystal",flags).SetValue(shard,true);
partsList[0]=shard;
var shardMap=(int[])Call("WorldChart","DrawOverlay",shapes,100f,100f);
Check(shardMap.Count(c=>c>0 && c<=0xffffff && (c&255)>(c>>16))>=9);
partsList[0]=GroundTest(bank-.1f,false);
Console.WriteLine("Grass inner shadow and subpixel ice bevel PASS");
partsList.Add(GroundTest(bank+2,true));
Check(TestBank()==0);
partsList[1]=GroundTest(bank-1,true);
Check(TestBank()==grassy);
partsList.RemoveAt(1);
partsList[0]=GroundTest(bank-1,false);
Check(TestBank()==0);
Console.WriteLine("Low grass bank, submerged floor, native cover above and below PASS");
partsList[0]=GroundTest(bank+1,false);
var waterJoin=(int[])Call("WorldChart","DrawOverlay",shapes,100f,100f);
int joinSize=(int)Math.Sqrt(waterJoin.Length);
int edgeIndex=(joinSize/2-65)*joinSize+(int)Math.Floor(joinSize*.34)-1;
Check(waterJoin[edgeIndex]!=0);
object neighbor=GroundTest(bank+3,true);
footprint.GetProperty("Adjacent",flags).SetValue(neighbor,true);
footprint.GetProperty("Points",flags).SetValue(neighbor,new float[]{-30,4,-16,12,4,-16,-30,4,24});
partsList.Add(neighbor);
var landJoin=(int[])Call("WorldChart","DrawOverlay",shapes,100f,100f);
Check(landJoin[edgeIndex]==0 && landJoin[edgeIndex+16]!=0);
Check(landJoin[edgeIndex-7]==0 && waterJoin[edgeIndex-7]!=0);
partsList.RemoveAt(1);
Console.WriteLine("Adjacent expansion hides surf without erasing the overlapping land PASS");
var persistentId="mission-smoke-test-fence";
footprint.GetProperty("Source",flags).SetValue(piece,persistentId);
footprint.GetProperty("Fine",flags).SetValue(piece,true);
footprint.GetProperty("Thin",flags).SetValue(piece,true);
footprint.GetProperty("Native",flags).SetValue(piece,true);
footprint.GetProperty("Points",flags).SetValue(piece,new float[]{-10,8,0,10,8,0,-10,9,.0001f});
partsList[0]=piece;
var fence=(int[])Call("WorldChart","DrawOverlay",shapes,100f,100f);
Check(fence.Any(c=>c!=0));
footprint.GetProperty("Points",flags).SetValue(piece,null);
footprint.GetProperty("Indices",flags).SetValue(piece,null);
partsList[0]=piece;
Check(fence.SequenceEqual((int[])Call("WorldChart","DrawOverlay",shapes,100f,100f)));
footprint.GetProperty("Source",flags).SetValue(piece,persistentId+"-moved");
partsList[0]=piece;
Check(((int[])Call("WorldChart","DrawOverlay",shapes,100f,100f)).All(c=>c==0));
Console.WriteLine("Thin fence remains after unloading and invalidates when moved PASS");
footprint.GetProperty("Thin",flags).SetValue(piece,false);
footprint.GetProperty("Elevation",flags).SetValue(piece,12f);
partsList[0]=piece;
Check(((int[])Call("WorldChart","DrawOverlay",shapes,100f,100f)).All(c=>c==0));
Console.WriteLine("No synthetic silhouettes for unloaded placements PASS");
var frame=Activator.CreateInstance(climate);
var editImage=(int[])Call("WorldChart","Atlas","test/slot1/edit",shapes,100f,100f,frame,true,null);
Check(editImage.Any(c=>c!=0));
Check(((int[])Call("WorldChart","DrawOverlay",shapes,100f,100f)).All(c=>c==0));
Console.WriteLine("Editor can preview an unvisited area without polluting in-game map sheets PASS");
var whole=(int[])Call("WorldChart","Atlas","test/slot1",shapes,100f,100f,frame,true,null);
Check(whole.All(c=>c==0));
footprint.GetProperty("Source",flags).SetValue(piece,persistentId);
partsList[0]=piece;
var refreshed=(int[])Call("WorldChart","Atlas","test/slot1",shapes,100f,100f,frame,true,null);
Check(fence.SequenceEqual(refreshed));
var diskChart=((string hash,int[] rgb))Call("WorldChart","LoadAtlas","test/slot1");
Check(diskChart.hash.Length==64&&diskChart.rgb.SequenceEqual(refreshed));
var otherChart=((string hash,int[] rgb))Call("WorldChart","LoadAtlas","test/slot2");
Check(otherChart.rgb==null);
Console.WriteLine("Compressed chart reload, change of placement and slot isolation PASS");
Check(!(bool)Call("MissionRegions","Enough",Load("WorldMission",new{MinPlayers=2})));
Check((bool)Call("MissionRegions","Enough",Load("WorldMission",new{})));
Reject(()=>Call(Load("WorldMission",new{Sender="A",Message="B",Subject="C",MinPlayers=17}),"Validate"));
Console.WriteLine("Co-op minimum, solo fallback and player limit PASS");
var cp=Call("RanchCheckpoint","Pack","game_x",Load("ModSaveData",new{TotalPlotsPlaced=55}));
var packed=(byte[])cp.GetType().BaseType.GetMethod("ToBytes",flags).Invoke(cp,null);
var unpacked=cp.GetType().BaseType.GetMethods(flags).Single(m=>m.Name=="FromBytes"&&!m.IsGenericMethod).Invoke(null,new object[]{packed});
Check(Call(unpacked,"Restore","game_y")==null && (int)Call(Call(unpacked,"Restore","game_x"),"get_TotalPlotsPlaced")==55);
Console.WriteLine("Starlight RootSave roundtrip and slot isolation PASS");
if(args.Length>2){
    var originalBytes=File.ReadAllBytes(args[2]);
    var snapshot=JsonSerializer.Deserialize(originalBytes,Get("ModSaveData"));
    VerifyLocalTiles(snapshot,false);
    var checkpoint=Call("RanchCheckpoint","Pack","game_test",snapshot);
    var bytes=(byte[])checkpoint.GetType().BaseType.GetMethod("ToBytes",flags).Invoke(checkpoint,null);
    var loadedCheckpoint=checkpoint.GetType().BaseType.GetMethods(flags).Single(m=>m.Name=="FromBytes"&&!m.IsGenericMethod).Invoke(null,new object[]{bytes});
    Check(JsonSerializer.Serialize(snapshot)==JsonSerializer.Serialize(Call(loadedCheckpoint,"Restore","game_test")));
    Check(originalBytes.SequenceEqual(File.ReadAllBytes(args[2])));
    Console.WriteLine($"Starlight full real save in memory {bytes.Length} bytes, unchanged sidecar PASS");
}
var id1=Guid.NewGuid().ToString("N");
var sequence=Load("WorldStory",new{
    Stations=new[]{new{Id=terminal,Name="Intercom Ocean Studio 1",Scale=1.25}},
    Missions=new object[]{
        new{Sender="Viktor",Subject="Pedido",Message="Hola",StationId=terminal,RancherId="r1",LinkId=id1,
            ConfirmDelivery=true,TimeLimit=60,Priority=3,Lines=new[]{"Dos","Tres"},
            Needs=new[]{new{Item="dream",Amount=25},new{Item="onion",Amount=10},new{Item="hen",Amount=10}}},
        new{Sender="Viktor",Subject="Destino",Message="Visita",StationId=terminal,RancherId="r1",
            Continuation=true,Requires=id1,Reach=true,Radius=8}
    }
});
Call(sequence,"Validate",false);
var trial=Load("AreaZoneSaveEntry",new{PackageId=original,Story=sequence});
Check((bool)Call(trial,"ReadMission",0) && !(bool)Call(trial,"Submit",terminal,0));
Check(!(bool)Call(trial,"Visit",0f,0f,0f) && !(bool)Call(trial,"ReadMission",1));
Call(trial,"set_Deadline",100d);
Check(!(bool)Call(trial,"Expire",99d) && (bool)Call(trial,"Expire",100d));
Check((bool)Call(trial,"ReadMission",0));
foreach(var item in new[]{"dream","onion","hen"})
    for(int i=0;i<(item=="dream"?25:10);i++)Check((bool)Call(trial,"Deposit",terminal,0,item));
trial=Load("AreaZoneSaveEntry",trial);
Call(trial,"ValidateStory");
Check((bool)Call(trial,"CanSubmit") && !(bool)Call(trial,"Submit","wrong",0));
Check((bool)Call(trial,"Submit",terminal,0) && !(bool)Call(trial,"Submit",terminal,0));
Check((bool)Call(trial,"ReadMission",1));
Call(trial,"set_WaitForExit",true);
Check(!(bool)Call(trial,"TrackArrival",true) && !(bool)Call(trial,"TrackArrival",false));
Check((bool)Call(trial,"TrackArrival",true) && (int)Call(trial,"get_Completed")==2);
var addon=Load("Pack",new{Id=Guid.NewGuid().ToString("N"),Package=original,Place="Azure",Story=sequence});
var area=Load("AreaZoneSaveEntry",new{PackageId=original});
Check((bool)Call("MissionPacks","Merge",area,addon) && !(bool)Call("MissionPacks","Merge",area,addon));
Check((bool)Call(area,"Protected",0) && (bool)Call(area,"Protected",1));
Call(area,"ValidateStory");
Console.WriteLine("25/10/10, manual submit, timer, re-entry, linked phases, mission DLL merge PASS");
var suggestedOrder=(Array)Call("MissionSuggestion","Parse","necesito 25 dream slimes 10 cebolla extraña y 10 gallinas petreas",
    new Dictionary<string,string>{{"slime","Dream Slime"},{"veg","Odd Onion"},{"hen","Gallina pétrea"}});
Check(suggestedOrder?.Length==3 && (int)Call(suggestedOrder.GetValue(0),"get_Amount")==25 &&
    (string)Call(suggestedOrder.GetValue(2),"get_Item")=="hen");
Console.WriteLine("Ocean Studio legacy order suggestion PASS");
var packId=(string)Call(addon,"get_Id");
var missionResource=(string)Get("ExpansionDll").GetField("MissionResource",flags).GetRawConstantValue();
var packPath=(string)Call("ExpansionDll","WritePayload",Path.Combine(AppContext.BaseDirectory,"fixtures"),
    packId,JsonSerializer.SerializeToUtf8Bytes(addon),"CRB.Missions."+packId+".dll",missionResource);
Reject(()=>Call("ExpansionDll","Open",packPath));
using(var payload=(Stream)Call("ExpansionDll","OpenPayload",packPath,missionResource)){
    var importedPack=JsonSerializer.Deserialize(payload,Get("Pack"));
    Check((bool)Call("MissionPacks","Merge",Load("AreaZoneSaveEntry",new{PackageId=original}),importedPack));
    Check(!(bool)Call("MissionPacks","Merge",Load("AreaZoneSaveEntry",new{PackageId=Guid.NewGuid().ToString("N")}),importedPack));
}
var publishedStory=Call(sequence,"Publish",original,"Azure","ALKA","Prueba",false);
var expansionFixture=Load("AreaMapPackage",new{Version=1,Id=original,Name="Azure",Author="ALKA",Story=publishedStory,
    Size=new[]{120,80,120},Pieces=new{Structures=new[]{new{DefinitionId="free_floor",Scale=1,Position=new[]{0,0,0},Rotation=new[]{0,0,0,1}}}}});
using(var stream=new MemoryStream((byte[])Call("AreaMapService","Write",expansionFixture))){
    var reloaded=Call("AreaMapService","ReadManifest",stream);
    Check(JsonSerializer.Serialize(Call(reloaded,"get_Story"))==JsonSerializer.Serialize(publishedStory));
}
Console.WriteLine("Standalone mission PE, wrong destination, separate resource and expansion story roundtrip PASS");
}catch(Exception ex){
    Console.Error.WriteLine(ex);
    Environment.ExitCode=1;
}
