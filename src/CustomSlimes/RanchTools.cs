using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SlimeCorralSpawn.AreaMaps;
using SlimeCorralSpawn.Music;
using SlimeCorralSpawn.Placement;
using SlimeCorralSpawn.SaveData;
using SlimeCorralSpawn.SceneBuilder;
using SlimeCorralSpawn.Spawners;
using SlimeCorralSpawn.UI;
using Starlight.UI;
using Starlight.UI.Blueprints;
using UnityEngine;
using UnityEngine.UI;
using Tab = SlimeCorralSpawn.UI.PlotsMenuUI.MenuTab;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class RanchScreen
    {
        private static Tab _tab;
        private static string ToolTitle, _zone, _group, _category, _music;
        private static int _offset, _parentOffset, _plot = -1;
        private static int _pieceGroup;
        private static Task<IReadOnlyList<AreaMapPackage>> _maps;
        private static readonly List<(SceneModelInfo model, RawImage image)> Previews = new();


        private static string HomeHint(Tab tab) => tab switch
        {
            Tab.Scene => T("Terreno y modelos","Terrain and models"),
            Tab.Plots => T("Parcelas y cultivos","Pens and gardens"),
            Tab.Houses => T("Diseños guardados","Saved builds"),
            Tab.Structures => T("Piezas y materiales","Parts and materials"),
            Tab.FreeBuild => T("Pisos y formas","Floors and shapes"),
            Tab.Music => T("Sonido por zona","Zone settings"),
            Tab.Expansions => T("Capturar e instalar","Capture and install"),
            _ => T("Idioma y controles","Language and controls")
        };

        private static RectTransform Tile(string title, string hint, int x, int y, int w, int h, Action click, int i)
        {
            var head = Label(title, w - 46, 53, 21, true, UIColor.TextButton);
            head.Position = new(7, 19);
            var caption = Label(hint, w - 46, 39, 18, true, UIColor.TextButton);
            caption.Position = new(7, -26);
            var tile = Place(new ButtonUIBlueprintV01 {
                Name = "CRB.Tile." + i, Position = new(x,y), Size = new(w,h), CornerRadius = 20,
                ButtonColors = UIColorBlock.AlternativeButtons, OnClick = () => {
                    try { click(); } catch (Exception ex) { Error(ex); }
                },
                Children = new() {
                    head, caption
                }
            });
            var shadow = tile.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0.11f,0.20f,0.16f,0.12f);
            shadow.effectDistance = new(0,-2 * UIBlueprint.ScaleFactor);
            return tile;
        }

        private static void OpenTools(Tab tab, string key,bool restoreMap=false,int? section=null,bool guide=false)
        {
            if(!restoreMap)ResetMapView();
            _waiting=false;
            _sceneDialog=0;
            guideOpen=guide;
            _section=0;_notice="";PlotsMenuUI.Binding=null;
            _placedView=false;_confirm=null;_advancedScene=false;
            _tab = tab;
            ToolTitle = tab==Tab.Expansions?SectionName(tab):Loc.T(key);
            _music = null;
            _offset = _parentOffset = 0;
            if(restoring){
                _offset=Math.Clamp(memory.Offset,0,100000);
                _placedView=memory.Placed;
                if(tab==Tab.Config)_section=memory.Section==5?5:Math.Clamp(memory.Section,0,3);
            }
            if(tab==Tab.Config && section.HasValue){_section=section.Value;_offset=0;}
            if(tab==Tab.Scene){
                ReadBrowser(memory.Favorites);
                _advancedScene=restoring && memory.Advanced;
            }
            _maps = tab == Tab.Expansions ? Task.Run(AreaMapService.ListExpansions) : null;
            Render(Page.Tools);
        }

        private static void BackTools()
        {
            if(_tab==Tab.Expansions && (_map!=null || _review!=null || _mapWork!=null))
            {
                if(_mapWork!=null){_mapWork=null;_mapDone=null;}
                if(_review!=null){_review=null;Render(Page.Tools);}
                else if(_publication!=null && _publication!=_map){_publication=null;Render(Page.Tools);}
                else MapList();
                return;
            }
            if(_tab==Tab.Scene){SaveBrowser();memory.Favorites=_favorites;memory.Advanced=_advancedScene;}
            if(_tab==Tab.Scene && _sceneDialog!=0){SceneDialog(0);return;}
            if (_music != null) { _section=0;_music = null; _offset = _parentOffset; Render(Page.Tools); }
            else Render(Page.Home);
        }

        private static void Detail()
        {
            _parentOffset = _offset;
            _offset = 0;
            Render(Page.Tools);
        }

        private static void Grid(int count, Action<int,int,int,int> draw)
        {
            int pages = Math.Max(1,(count+11)/12);
            _offset = Math.Clamp(_offset,0,pages-1);
            for (int j=0; j<12 && _offset*12+j<count; j++)
                draw(_offset*12+j, (j%3-1)*370, 160-134*(j/3), j);
            if (count==0) Text(T("Sin elementos","No entries"),0,0,900,65);
            if (pages<=1) return;
            void Move(int step) { _offset=(_offset+step+pages)%pages; Render(Page.Tools); }
            PageArrow("<",-182,-391,104,56,()=>Move(-1),true);
            PageNumber(($"{_offset+1} / {pages}"),0,-391,230,52);
            PageArrow(">",182,-391,104,56,()=>Move(1),true);
        }

        private static void Tools()
        {
            if(_tab==Tab.Scene){SceneTools();return;}
            if(Docked){BuildDock();return;}
            if(_tab==Tab.Config){Settings();return;}
            if(_tab==Tab.Expansions)_status=Text(T("Expansiones locales","Local expansions"),0,266,1070,77,20,false,UIColor.TextCategory);
            switch (_tab)
            {

                case Tab.Music: MusicTools(); break;
                case Tab.Expansions: Maps(); break;
            }
        }

        private static void Buy(int cost, Action place)
        {
            if(ModDataManager.IsGuest && RanchNetwork.ReadOnly){_status.text=T("Solo lectura. El anfitrión bloqueó la edición.","Read only. The host locked building.");return;}
            if(EconomyHelper.CanAfford(cost)) Leave(place);
            else _status.text=string.Format(Loc.T("buy_no_money"),EconomyHelper.GetNewbucks(),cost);
        }

        private static bool _waiting;
        private static float _nextPreview;
        private static void TickTools()
        {
            if (_page==Page.Tools && _tab==Tab.Scene) UpdateBrowser();
            if(_page==Page.Tools && DockImages.Count!=0)TickDockImages();
            if(_page==Page.Tools && _tab==Tab.Config){TickBinding();return;}
            if(_page==Page.Tools && _tab==Tab.Expansions && _mapWork!=null){TickMap();return;}
            if (_page==Page.Tools && _tab==Tab.Expansions && _waiting && _maps.IsCompleted) { _waiting=false; Render(Page.Tools); }
            if (Previews.Count==0 || Time.unscaledTime<_nextPreview) return;
            _nextPreview=Time.unscaledTime+.04f;
            for(int i=Previews.Count-1;i>=0;i--)
            {
                var (model,image)=Previews[i];
                if(!image){Previews.RemoveAt(i);continue;}
                var tex=_favorites && _page==Page.Tools?SceneThumbnailRenderer.Favorite(model):SceneThumbnailRenderer.Get(model);
                if(_page==Page.Tools && _tab==Tab.Scene)
                {
                    foreach(var cell in Cells)
                        if(cell!=null && cell.Preview==image && cell.Loading!=null)
                        {
                            string state=tex!=null?"":SceneThumbnailRenderer.Unavailable(model)?T("Sin vista","No preview"):"...";
                            if(cell.Loading.text!=state)cell.Loading.text=state;
                            break;
                        }
                }
                if(tex==null) continue;
                image.texture=tex;
                image.enabled=true;
                image.color=Color.white;
                Previews.RemoveAt(i);
            }
            if(Previews.Count>0)SceneThumbnailRenderer.Tick();
        }


        private static void GeneralSettings()
        {
            Text(T("Aspecto","Appearance"),-338,136,400,46,24,true,UIColor.TextCategory);
            Text(T("Construcción","Building"),222,136,448,46,24,true,UIColor.TextCategory);
            Box(-24,-102,2,500,UIColor.Accent,0);
            void Toggle(string label,float x,int y,bool value,Action change)
            {
                y-=30;Text(label,x-59,y,336,58,20,true);
                Button(value?T("Sí","On"):T("No","Off"),x+168,y,113,50,()=>{change();Render(Page.Tools);},!value);
            }
            Toggle(T("Largos con plorts custom","Custom plort largos"),-301,-253,SpeciesLargos.Enabled,SpeciesLargos.Toggle);
            int active=PaletteIndex;
            void Theme(int delta)
            {
                int next=(active+delta+Palettes.Length)%Palettes.Length;
                PlayerPrefs.SetInt(ThemeKey,next);
                if(Palettes[active]==Starlight.Enums.StarlightMenuTheme.Black)Themes.SlimeTheme.DarkMode=false;
                PlayerPrefs.Save();
                Render(Page.Tools);
            }
            Button("<",-501,60,63,54,()=>Theme(-1),true);
            Text(T(new[]{"Naturaleza","Melón","Lava","Nieve","Luz estelar","Negro"}[active],Palettes[active].ToString()),-300,60,305,55,24);
            Button(">",-94,60,63,54,()=>Theme(1),true);
            bool black=Palettes[active]==Starlight.Enums.StarlightMenuTheme.Black;
            Toggle(Loc.T("cfg_dark_mode"),-301,19,black||Themes.SlimeTheme.DarkMode,()=>{
                if(black){PlayerPrefs.SetInt(ThemeKey,0);Themes.SlimeTheme.DarkMode=false;PlayerPrefs.Save();}
                else Themes.SlimeTheme.ToggleDarkMode();
            });
            Text(Loc.T("cfg_lang"),-429,-92,205,48,20,true);
            Button(NativeLanguageLabel(),-183,-92,250,57,()=>Section(4),true);
            if(OceanWorlds.InWorld)Button(T("Ambiente del mundo","World environment"),-302,-191,463,64,OpenWorlds);
            Toggle(T("Ver generadores","Spawner markers"),277,90,SpawnerManager.ShowMarkers,()=>SpawnerManager.ShowMarkers=!SpawnerManager.ShowMarkers);
            Toggle(T("Puntos de ajuste","Snap points"),277,4,SnapPointsOverlay.Visible,()=>SnapPointsOverlay.Visible=!SnapPointsOverlay.Visible);
            Toggle(T("Diagnóstico","Diagnostic log"),277,-82,ModDiagnostics.Enabled,()=>ModDiagnostics.Enabled=!ModDiagnostics.Enabled);
            Toggle(T("Caché local","Local assets"),277,-168,OwnedAssetCache.Enabled,()=>OwnedAssetCache.Enabled=!OwnedAssetCache.Enabled);
            Toggle(T("Carga por distancia","Distance loading"),277,-254,PlacedCellStreamer.Enabled,()=>PlacedCellStreamer.Enabled=!PlacedCellStreamer.Enabled);
            Text(T("Tipo de carga","Loading mode"),-301,-361,455,54,21,true);
            Button("‹   "+PerformanceMode.CurrentName+"   ›",249,-361,513,54,()=>{
                PerformanceMode.Cycle();Render(Page.Tools);
            },true);
        }

        private static ZoneMusicOverride.Slot _timeBand=ZoneMusicOverride.Slot.All;
        private static bool entireRegion;
        private static string Region(ZoneMusicCatalog.ZoneEntry zone) =>
            SceneModelLibrary.ZoneGroupId(zone.DisplayName.Replace(" ","").Replace("_",""));
        private static string AreaLabel(ZoneMusicCatalog.ZoneEntry zone)
        {
            try
            {
                var name=Starlight.Utils.NamingEUtil.GetName(zone.Zone,false);
                if(!string.IsNullOrWhiteSpace(name) && !name.StartsWith("No translation",StringComparison.OrdinalIgnoreCase))
                    return name;
            }
            catch(Exception e){ModEntry.LogErrorOnce("Music.ZoneName",e);}
            return zone.DisplayName;
        }
        private static void MusicTools()
        {
            if(!ZoneMusicCatalog.Ready)ZoneMusicCatalog.Build();
            var zones=ZoneMusicCatalog.Zones;
            var selected=ZoneMusicCatalog.Find(_music);
            if(selected==null)_music=null;
            var family=selected==null?Array.Empty<ZoneMusicCatalog.ZoneEntry>():zones.Where(z=>Region(z)==Region(selected)).ToArray();
            string targetLabel=selected==null?"":entireRegion?SceneModelLibrary.ZoneDisplay(Region(selected)):AreaLabel(selected);
            void ChangeZones(Func<string,bool> change)
            {
                int changed=0,total=0;
                foreach(var zone in family)
                {
                    if(!entireRegion && zone!=selected)continue;
                    total++;
                    if(change(zone.ReferenceId))changed++;
                }
                if(changed>0)MusicApplier.RefreshCurrentZone();
                BackTools();
                _status.text=targetLabel+"    ·    "+T("Actualizadas","Updated")+"   "+changed+" / "+total;
            }
            string[] tabs=selected==null ? new[]{T("Regiones","Regions"),T("Pistas","Tracks"),T("Mis archivos","Local files")} :
                new[]{T("Copiar ciclo de zona","Copy zone cycle"),T("Asignar pista","Assign track"),T("Restaurar original","Restore default")};
            for(int i=0;i<tabs.Length;i++)
            {
                int n=i;
                Button(tabs[i],-366+366*i,307,344,58,()=>{
                    if(n==2 && selected!=null){ChangeZones(ZoneMusicOverride.Revert);return;}
                    if(n==2)CustomAudioLibrary.Refresh();
                    Section(n);
                },n!=_section);
            }
            _status=Text("",0,-423,1050,45,19,false,UIColor.TextCategory);
            if(selected!=null)
            {
                void Cycle(int step)
                {
                    int index=entireRegion?0:Array.IndexOf(family,selected)+1;
                    index=(index+step+family.Length+1)%(family.Length+1);
                    entireRegion=index==0;
                    _music=family[Math.Max(index-1,0)].ReferenceId;
                    Render(Page.Tools);
                }
                Text(T("Destino","Target"),-445,220,180,54,20,true,UIColor.TextCategory);
                if(family.Length>1){
                    Button("<",-314,220,57,49,()=>Cycle(-1),true);
                    Button(">",504,220,57,49,()=>Cycle(1),true);
                }
                Text((entireRegion?T("Toda la región   ·   ","Whole region   ·   "):"")+targetLabel,92,220,740,61,22);
            }
            if(_section==0)
            {
                if(selected==null)
                {
                    var groups=zones.GroupBy(Region).ToList();
                    void Pick(ZoneMusicCatalog.ZoneEntry zone,bool all)
                    {
                        _music=zone.ReferenceId;entireRegion=all;_timeBand=ZoneMusicOverride.Slot.All;
                        Detail();
                    }
                    var current=MusicApplier.CurrentZone;
                    var here=current==null?null:zones.FirstOrDefault(z=>z.Zone==current);
                    if(here!=null) Button(T("Mi zona","My area")+"   ·   "+AreaLabel(here),-182,212,713,58,()=>Pick(here,false));
                    else Text(T("Elegí una región","Choose a region"),-182,212,713,58,24,true);
                    Button(T("Límites","Bounds"),274,212,168,52,()=>{ZoneBoundsOverlay.Toggle();Render(Page.Tools);},!ZoneBoundsOverlay.Enabled);
                    Button(T("Actualizar","Refresh"),456,212,172,52,()=>{ZoneMusicCatalog.Build();Render(Page.Tools);},true);
                    Pager(groups.Count,8,-360);
                    for(int j=0;j<8 && 8*_offset+j<groups.Count;j++)
                    {
                        var region=groups[8*_offset+j];
                        int assigned=region.Count(z=>!string.IsNullOrEmpty(ZoneMusicOverride.GetSourceFor(z.ReferenceId)));
                        var hint=region.Count()+T(" zonas"," areas")+"    ·    "+(assigned==0?T("Original","Default"):assigned+T(" con cambios"," modified"));
                        Tile(SceneModelLibrary.ZoneDisplay(region.Key),hint,j%2==0?-274:274,100-116*(j/2),529,103,()=>Pick(region.First(),region.Count()>1),j);
                    }
                    _status.text=T("Elegí una región completa o ajustá una zona individual.","Choose a whole region or adjust a single area.");
                }
                else
                {
                    Text(T("Elegí el ciclo de día y noche que querés copiar","Choose the day and night cycle to copy"),0,136,1060,53,20,false,UIColor.TextCategory);
                    var cycles=zones.Where(z=>z.Zone!=null && z.Zone._zoneMusic!=null)
                        .GroupBy(z=>z.Zone._zoneMusic.Pointer).Select(g=>g.First()).ToList();
                    Pager(cycles.Count,8,-360);
                    for(int j=0;j<8 && 8*_offset+j<cycles.Count;j++)
                    {
                        var source=cycles[8*_offset+j];
                        Tile(AreaLabel(source),SceneModelLibrary.ZoneDisplay(Region(source)),j%2==0?-274:274,46-101*(j/2),529,94,
                            ()=>ChangeZones(id=>ZoneMusicOverride.Apply(id,source.ReferenceId)),j);
                    }
                    _status.text=T("Las flechas cambian el destino. Cada ciclo compartido aparece una vez.","Arrows change the target. Shared cycles appear once.");
                }
                return;
            }
            bool local=_section==2;
            if(selected==null)Text(local?T("Archivos locales","Local files"):T("Para asignar una pista, elegí primero la región.","To assign a track, choose a region first."),0,220,1040,55,21);
            if(local)
            {
                Button(T("Carpeta","Folder"),-443,133,197,55,CustomAudioLibrary.OpenFolder,true);
                Button(T("Actualizar","Refresh"),-227,133,210,55,()=>{CustomAudioLibrary.Refresh();Section(2);},true);
                Button(T("Detener","Stop"),-16,133,187,55,CustomAudioLibrary.Stop,true);
                SliderAt("Volume",328,133,380,0,100,(int)(CustomAudioLibrary.Volume*100),v=>CustomAudioLibrary.Volume=v/100f);
                _status.text=CustomAudioLibrary.NowPlaying??"";
            }
            else
            {
                if(!GameMusicCatalog.Ready)GameMusicCatalog.Build();
                if(_music!=null)
                {
                    var slots=new[]{ZoneMusicOverride.Slot.All,ZoneMusicOverride.Slot.Morning,ZoneMusicOverride.Slot.Afternoon,ZoneMusicOverride.Slot.Night};
                    string[] keys={"mus_slot_all","mus_morning","mus_afternoon","mus_night"};
                    for(int i=0;i<slots.Length;i++)
                    {
                        var slot=slots[i];
                        Button(Loc.T(keys[i]),-410+273*i,133,257,54,()=>{_timeBand=slot;Render(Page.Tools);},slot!=_timeBand);
                    }
                    _status.text=targetLabel;
                }
                else Button(Loc.T("mus_scan_tracks"),0,133,618,56,()=>{GameMusicCatalog.Build();Section(1);},true);
            }
            int count=local?CustomAudioLibrary.AllFiles.Count:GameMusicCatalog.All.Count;
            Pager(count,5,-359);
            for(int j=0;j<5 && 5*_offset+j<count;j++)
            {
                int ix=5*_offset+j,y=43-84*j;
                var file=local?CustomAudioLibrary.AllFiles[ix]:null;
                var track=local?null:GameMusicCatalog.All[ix];
                Text(local?System.IO.Path.GetFileNameWithoutExtension(file):track.Name,-195,y,677,67,20,true);
                Button(T("Escuchar","Play"),250,y,186,52,()=>{
                    if(local)CustomAudioLibrary.Play(file);else MusicApplier.PlayNow(track.Definition);
                    _status.text=local?System.IO.Path.GetFileName(file):track.Name;
                },true);
                if(!local && _music!=null)Button(T("Usar","Use"),447,y,177,52,()=>{
                    ChangeZones(id=>ZoneMusicOverride.SetTrack(id,track.Name,_timeBand));
                });
            }
        }
    }
}
