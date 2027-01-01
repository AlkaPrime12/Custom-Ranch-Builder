#if !WORLDS_ONLY
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Il2CppTMPro;
using SlimeCorralSpawn.AreaMaps;
using SlimeCorralSpawn.SceneBuilder;
using SlimeCorralSpawn.UI;
using Starlight.UI;
using Starlight.UI.Blueprints;
using Tab=SlimeCorralSpawn.UI.PlotsMenuUI.MenuTab;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class RanchScreen
    {
        private static AreaMapPackage _map,_publication;
        private static AreaMapService.Installation _review;
        private static Task _mapWork;
        private static Action _mapDone;
        private static int _zoneIndex;
        private static string _mapMsg="";
        private static bool _installedOnly, _missingSource;
        private static bool GuestSession=>Starlight.Networking.Multiplayer.IsClient || SaveData.ModDataManager.IsGuest;
        private static string HostTools=>T("El anfitrión administra las expansiones y los archivos de la partida.",
            "The host manages expansions and save files.");

        internal static bool RequestMaps(AreaMapPackage map,AreaMapService.Installation review)
        {
            if(!RanchNavigation.Request(RanchNavigation.Source.Maps))return false;
            _parts=null;_missingSource=false;_map=map;_review=review;_publication=review==null?map:null;
            return true;
        }
        private static void ResetMapView()
        {
            _parts=null;_missingSource=false;_map=null;_publication=null;_review=null;_mapWork=null;_mapDone=null;_zoneIndex=0;_confirm=null;_mapMsg="";
        }
        private static void MapList(string message="")
        {
            ResetMapView();_mapMsg=message;_maps=Task.Run(AreaMapService.ListExpansions);Render(Page.Tools);
        }
        private static void MapTask(Task task,Action onDone)
        {
            _mapWork=task;_mapDone=onDone;_waiting=false;Render(Page.Tools);
        }
        private static void TickMap()
        {
            if(_mapWork==null||!_mapWork.IsCompleted)return;
            var task=_mapWork;var next=_mapDone;
            _mapWork=null;_mapDone=null;
            try{task.GetAwaiter().GetResult();next?.Invoke();}
            catch(Exception ex){_mapMsg=ex.GetBaseException().Message;Render(Page.Tools);}
        }
        private static void PrepareMap(AreaMapPackage map)
        {
            if(!map.HasWorldOrigin){Leave(()=>SectionStampTool.BeginMapPlacement(map));return;}
            MapTask(Task.Run(()=>AreaMapService.PrepareAssets(map)),()=>{
                _review=AreaMapService.Review(map);
                Render(Page.Tools);
            });
        }
        private static void InstallMap(bool? replace)
        {
            if(GuestSession){MapList(HostTools);return;}
            var zone=AreaMapService.Install(_review,replace);
            MapList(T("Zona guardada · ","Area saved · ")+zone.Name);
        }
        private static void MapReview()
        {
            var n=_review.Existing.Count;
            Text(_review.Package.Name,0,100,1034,92,35);
            if(_review.Package.SectionKey!=null){
                bool duplicate=_review.SameMap!=null;
                Text(duplicate?T("Esta sección ya está aquí.","This section is already here."):
                    T($"Se añadirán {_review.Package.PieceCount} piezas. Se conservan los {n} elementos existentes.",
                      $"Add {_review.Package.PieceCount} pieces and keep all {n} existing items."),0,-29,947,153,23);
                if(!duplicate)Button(T("Añadir sección","Add section"),0,-193,515,70,()=>InstallMap(false));
                Button(T("Cancelar","Cancel"),0,-310,405,58,()=>MapList(),true);
                return;
            }
            string caption=n==0?T("La zona está libre.","The area is empty."):
                T($"Hay {n} elementos en el área a distintas alturas. Reemplazar también quita trazos y polígonos completos que entran en la zona.",
                  $"There are {n} items at different heights in this area. Replacing them also removes entire strokes and polygons that enter the area.");
            if(n>0 && !_review.Package.CustomWorld)caption=T("Conservar repone los modelos que coinciden exactamente en tipo y posición. Reemplazar borra toda la zona.",
                "Keep restores matching models at identical positions. Replace clears the whole area.");
            Text(caption,0,-29,947,153,23);
            if(n==0)Button(T("Instalar","Install"),0,-193,603,70,()=>InstallMap(null));
            else
            {
                Button(_review.SameMap!=null?T("Reparar y conservar","Repair and keep builds"):T("Instalar sin borrar","Keep and install"),-276,-193,515,70,()=>InstallMap(false));
                Button(T($"Quitar {n} e instalar",$"Remove {n} and install"),276,-193,515,70,()=>InstallMap(true),true);
            }
            Button(T("Cancelar","Cancel"),0,-310,405,58,()=>MapList(),true);
        }
        private static TMP_InputField MapInput(string title,int y,string value,int limit)
        {
            Text(title,-387,y,279,63,21,true);
            var field=Place(new InputUIBlueprintV01{Name=title,Position=new(143,y),Size=new(765,69),
                FontSize=22,DefaultValue=value??"",CornerRadius=15,BackgroundColor=UIColor.AccentAlternate,
                DisablePlaceHolderAutoTranslation=true}).GetComponentInChildren<TMP_InputField>(true);
            field.characterLimit=limit;field.richText=false;return field;
        }
        private static void PublishPanel(AreaMapPackage map)
        {
            var title=MapInput(T("Título","Title"),136,map.Name,80);
            var author=MapInput(T("Autor","Author"),39,map.Author,64);
            var description=MapInput(T("Descripción","Description"),-58,map.Description,400);
            Text(map.PieceCount+T(" piezas"," pieces")+"     /     "+map.SpawnerCount+T(" generadores"," spawners"),0,-159,966,58,22);
            Button(T("Generar DLL en Mods","Build DLL in Mods"),0,-280,658,72,()=>{
                if(map.SaveTask is {IsCompleted:false}){_status.text=T("Guardando…","Saving…");return;}
                string name=title.text.Trim(),by=author.text.Trim(),about=description.text.Trim();
                if(name.Length<3){_status.text=T("Elegí un título","Choose a title");return;}
                LargoBook.Capture(map);
                var save=Task.Run(()=>AreaMapService.SaveExpansion(map,name,by,about));
                MapTask(save,()=>MapList(Path.GetFileName(save.Result)));
            });
        }
        private static void MapDetails(AreaMapPackage map)
        {
            var zones=AreaMapService.InstalledZones().Where(z=>z!=null && !z.CustomWorld && z.PackageId==map.Id).ToList();
            Text(map.Name,-149,148,779,78,32,true);
            if(_missingSource)
                Text(T("La DLL ya no está en Mods. Podés retirar lo instalado.","The DLL is missing from Mods. You can still remove installed items."),0,38,1060,89,23);
            else
            {
            Text(map.PieceCount+T(" piezas"," pieces")+"    /    "+map.SpawnerCount+T(" generadores"," spawners"),-149,84,773,48,20,true,UIColor.TextCategory);
            if(!GuestSession){
                Button(T("Instalar","Install"),383,138,317,71,()=>PrepareMap(map));
                Button(T("Elegir ubicación","Choose location"),383,53,317,62,()=>Leave(()=>SectionStampTool.BeginMapPlacement(map)),true);
                if(map.ManifestOnly)Button(T("Elegir partes","Choose parts"),383,-22,317,62,()=>OpenParts(map));
            }
            Text(map.Description??"",-149,4,779,96,20,true);
            }
            Box(0,-84,1082,2,UIColor.Accent,0);
            if(GuestSession){
                Text(HostTools,0,-162,1020,94,22,false,UIColor.TextCategory);
                Button(T("Atrás","Back"),0,-288,395,64,()=>MapList(),true);
                return;
            }
            if(zones.Count>0)
            {
                _zoneIndex=Math.Clamp(_zoneIndex,0,zones.Count-1);
                var z=zones[_zoneIndex];
                Button("<",-496,-148,84,53,()=>{_zoneIndex=(_zoneIndex+zones.Count-1)%zones.Count;_confirm=null;Render(Page.Tools);},true);
                Button(">",496,-148,84,53,()=>{_zoneIndex=(_zoneIndex+1)%zones.Count;_confirm=null;Render(Page.Tools);},true);
                Text($"{_zoneIndex+1} / {zones.Count}    {z.Name}   ({z.Origin[0]:0}, {z.Origin[2]:0})",0,-148,875,61,22);
                if(!GuestSession && !z.Published){
                    Button(T("Editar mapa","Edit map"),-408,-293,250,46,()=>EditMap(z),true);
                    AreaActions(z,-293);
                }
                void Remove(bool builds)
                {
                    var key=z.Id+(builds?"-parts":"-zone");
                    if(_confirm!=key){_confirm=key;Render(Page.Tools);return;}
                    int removed=AreaMapService.RemoveInstallation(map.Id,z.Id,builds);
                    MapList(removed+T(" elementos retirados"," items removed"));
                }
                Button(_confirm==z.Id+"-parts"?T("¿Confirmar?","Confirm?"):T("Quitar estructuras","Remove builds"),-276,-232,512,60,()=>Remove(true),true);
                Button(_confirm==z.Id+"-zone"?T("¿Confirmar?","Confirm?"):T("Quitar zona","Remove area"),276,-232,512,60,()=>Remove(false),true);
            }
            if(_missingSource){Button(T("Ver mapas","View maps"),0,-359,342,61,()=>MapList(),true);return;}
            Button(T("Guardar progreso","Save progress"),-364,-359,342,61,()=>{
                var selected=zones.ElementAtOrDefault(_zoneIndex);
                if(selected?.SectionKey!=null || !AreaMapService.TryWorldBox(map,selected,out _,out _))
                {Leave(()=>SectionStampTool.BeginCapture(true,AreaMapService.NextRevisionName(map.Name)));return;}
                _publication=AreaMapService.RecaptureProgress(map,selected?.Id);Render(Page.Tools);
            });
            Button(T("Editar ficha","Edit details"),0,-359,342,61,()=>{_publication=map;Render(Page.Tools);},true);
            bool dll=!string.IsNullOrEmpty(map.DllPath) && string.IsNullOrEmpty(map.EmbeddedResource);
            Button(_confirm=="uninstall"?(dll?T("Quitar zonas y DLL","Remove areas & DLL"):T("Quitar zonas","Remove areas")):T("Desinstalar","Uninstall"),364,-359,342,61,()=>{
                if(_confirm!="uninstall"){_confirm="uninstall";Render(Page.Tools);return;}
                AreaMapService.Uninstall(map,dll);MapList();
            },true);
        }
        private static void Maps()
        {
            _waiting=false;
            if(_mapWork!=null){Text(T("Preparando mapa…","Preparing map…"),0,0,977,78,31);return;}
            if(_mapMsg!="")_status.text=_mapMsg;
            if(GuestSession && (_review!=null || _publication!=null)){
                Text(HostTools,0,0,1010,105,24);
                Button(T("Atrás","Back"),0,-171,390,62,()=>MapList(),true);
                return;
            }
            if(_review!=null){MapReview();return;}
            if(_parts!=null && !GuestSession){PartsPanel();return;}
            if(_publication!=null){PublishPanel(_publication);return;}
            if(_map!=null){MapDetails(_map);return;}
            _waiting=!_maps.IsCompleted;
            if(_waiting){_status.text=T("Leyendo mapas…","Reading maps…");return;}
            if(!_maps.IsCompletedSuccessfully){_status.text=_maps.Exception?.GetBaseException().Message;return;}
            var zones=AreaMapService.InstalledZones().Where(z=>z!=null && !z.CustomWorld && !string.IsNullOrEmpty(z.PackageId)).ToArray();
            var installed=zones.Select(z=>z.PackageId).ToHashSet();
            var available=_maps.Result.Select(m=>m.Id).ToHashSet();
            var missing=zones.Where(z=>!available.Contains(z.PackageId)).DistinctBy(z=>z.PackageId)
                .Select(z=>new AreaMapPackage{Id=z.PackageId,Name=z.Name??z.PackageId});
            var list=_maps.Result.Where(m=>!_installedOnly||installed.Contains(m.Id)).Concat(missing).ToArray();
            if(GuestSession)Text(T("Solo anfitrión","Host only"),-411,154,259,60,19,false,UIColor.TextCategory);
            else Button(T("+ Capturar zona","+ Capture area"),-411,154,265,65,()=>Leave(()=>SectionStampTool.BeginCapture(true)));
            Button(_installedOnly?T("Ver todos","Show all"):T("Instalados","Installed"),-137,154,260,65,()=>{_installedOnly=!_installedOnly;_offset=0;Render(Page.Tools);},true);
            Button(T("Carpeta Mods","Mods folder"),137,154,260,65,Marketplace.ExpansionsPanel.OpenModsFolder,true);
            Button(T("Actualizar","Refresh"),411,154,265,65,()=>MapList(),true);
            if(list.Length==0){
                _offset=0;
                void GuideCard(int y,int art,string title,string body){
                    Box(0,y,1084,194,UIColor.AccentAlternate,23);
                    LaterArt(_panel,art,-419,y,114,114);
                    Text(title,78,y+43,793,51,25,true);
                    Text(body,78,y-31,793,83,20,true,UIColor.TextCategory);
                }
                GuideCard(-25,6,SectionName(Tab.Expansions),GuestSession?HostTools:
                    T("Elegí + Capturar zona, marcá dos esquinas opuestas con clic izquierdo y presioná Enter.",
                    "Choose + Capture area, left-click two opposite corners and press Enter."));
                GuideCard(-243,2,_installedOnly?T("Instalados","Installed"):T("Carpeta Mods","Mods folder"),
                    _installedOnly?T("Usá Ver todos para buscar una expansión que quieras instalar.",
                    "Choose Show all to find an expansion to install."):
                    T("Copiá la DLL de una expansión en Mods y tocá Actualizar para verla en esta lista.",
                    "Put an expansion DLL in Mods and select Refresh to see it here."));
                return;
            }
            Pager(list.Length,4,-404);
            for(int i=0;i<4 && _offset*4+i<list.Length;i++)
            {
                var m=list[_offset*4+i];int y=46-i*113;
                Box(0,y,1084,99,UIColor.AccentAlternate,18);
                LaterArt(_panel,installed.Contains(m.Id)?0:2,-486,y,73,73);
                Text(m.Name,-106,y+18,647,46,24,true);
                bool absent=!available.Contains(m.Id);
                Text(absent?T("Zona instalada sin DLL","Installed area • DLL missing"):(installed.Contains(m.Id)?T("Instalado","Installed"):"DLL")+"   /   "+m.PieceCount+T(" piezas"," pieces")+"   /   "+m.Author,-106,y-21,647,33,18,true,UIColor.TextCategory);
                Button(T("Abrir","Open"),376,y,264,62,()=>{_missingSource=absent;_map=m;_zoneIndex=0;_confirm=null;Render(Page.Tools);});
            }
        }
    }
}
#endif
