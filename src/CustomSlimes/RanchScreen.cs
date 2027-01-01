using System;
using System.Collections.Generic;
using Il2CppTMPro;
using SlimeCorralSpawn.Spawners;
using SlimeCorralSpawn.UI;
using Starlight.Enums;
using Starlight.Utils;
using Starlight.Prism.Lib;
using Starlight.UI;
using Starlight.UI.Blueprints;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class RanchScreen
    {
        private enum Page { Home, House, Catalog, Editor, Product, Journal, Largo, Spawn, Tools, Worlds, Finish, Groups, Brush, Naming, Weather, Missions, MissionEdit, PublishWorld, WorldTerms, NewStudio, Encounters, Wardrobe, MapEdit, District }
        private static Page _page;
        internal static bool Browsing => Ready && (_page==Page.Tools || _page==Page.Finish);

        private static Guid _confirmDelete,_editId;
        private static bool _customOnly;
        private static int _catalogPage;
        private static bool _animals;
        private static Transform _focus;
        private static Vector3 _focusScale;
        private static float _focusTime;
        private static bool _fromCatalog;
        private static RanchMenu _menu;
        private static RectTransform _panel;
        private static UITheme _theme,_worldTheme;
        private static FontTheme _font;
        private static Action _next;
        private static float _start;
        private static int _pageIndex, _band;
        private static SlimeDesign _draft = new();
        private static bool _draftLoaded;

        private static TextMeshProUGUI _status;
        private static TMP_InputField _name;
        private static readonly Image[] Swatches = new Image[3];
        private static readonly Slider[] Channels = new Slider[3];
        private static bool _syncing;
        private static bool _external;
        private const int PageSize = 3;
        private static bool EditingSpawner => RanchNavigation.From == RanchNavigation.Source.Draft;
        internal static bool Ready { get; private set; }
        private static string T(string es,string en)=>Loc.Native(es,en);

        internal static void Opened(RanchMenu menu, UITheme theme, FontTheme font)
        {
            if(RanchNavigation.From!=RanchNavigation.Source.MapNode)mapEdit=null;
            _menu = menu;
            _theme = theme;
            _worldTheme=theme;
            _font = _baseFont = font;
            _next = null;
            _fromCatalog = false;
            #if !WORLDS_ONLY
            if(RanchNavigation.From==RanchNavigation.Source.Brush)Render(Page.Brush);
            else if(RanchNavigation.From==RanchNavigation.Source.Naming)Render(Page.Naming);
            else if(RanchNavigation.From==RanchNavigation.Source.Maps)OpenTools(PlotsMenuUI.MenuTab.Expansions,"tab_hub",true);
            else if (RanchNavigation.From is RanchNavigation.Source.Scene or RanchNavigation.Source.Browse) OpenTools(PlotsMenuUI.MenuTab.Scene,"tab_scene");
            else if (RanchNavigation.From is RanchNavigation.Source.Finish or RanchNavigation.Source.Tone) Render(Page.Finish);
            else
#endif
            if(RanchNavigation.From==RanchNavigation.Source.MapNode)Render(Page.District);
            else if(RanchNavigation.From==RanchNavigation.Source.MoveStation)EditStationFromScene();
            else if(RanchNavigation.From==RanchNavigation.Source.Intercom)OpenJournal();
            else if(RanchNavigation.From==RanchNavigation.Source.House)Render(Page.House);
            else if(RanchNavigation.From==RanchNavigation.Source.Groups)
            {
                var target=_requestedGroup;_requestedGroup=null;
                if(target==null)Render(Page.Groups);else BeginGroup(target.Kind,target);
            }
            else if (RanchNavigation.From == RanchNavigation.Source.Home)
            {
#if !WORLDS_ONLY
                Render(Page.Home);
#else
                Render(Page.Home);
#endif
            }
            else OpenEditor();
            Ready = true;
        }

        private static void OpenEditor()
        {
            _confirmDelete=Guid.Empty;
            if(!_draftLoaded && _editId==Guid.Empty){_draft=PendingDesign();_draftLoaded=true;}
            SlimeProviders.Refresh();
            Render(Page.Editor);
        }

        internal static void Back()
        {
            if(previousPanel){CloseKeys();return;}
            if(!Ready || _menu==null || _panel==null || !_menu.isOpen)return;
            if(_page==Page.Weather && mapEdit!=null){Render(Page.MapEdit);return;}
            if(_page==Page.District){Render(Page.MapEdit);return;}
            if(_page==Page.MapEdit){
                var previous=mapEdit;mapEdit=null;
                if(previous?.CustomWorld==false)Render(Page.Tools);
                else if(browseWorlds && _worlds!=null)Render(Page.Worlds);
                else OpenWorlds();
                return;
            }
            if(_page is Page.Encounters or Page.Missions && CanEditMap()){
                MissionRegions.Editing=null;Render(Page.MapEdit);return;
            }
            if(_page==Page.WorldTerms){Render(Page.PublishWorld);return;}
            if(_page==Page.MissionEdit){BackLetter();return;}
            if(_page==Page.Missions && RanchNavigation.From==RanchNavigation.Source.Intercom){_menu.Close();return;}
            if (_page is Page.NewStudio or Page.Missions or Page.PublishWorld or Page.Weather){OpenWorlds();return;}
            if (_page==Page.Worlds){Render(Page.Home);return;}
#if !WORLDS_ONLY
            if(_page==Page.Tools && _tab==PlotsMenuUI.MenuTab.Scene && listField>=0){listField=-1;Render(Page.Tools);return;}
            if(_page==Page.Tools && _tab==PlotsMenuUI.MenuTab.Config && guideOpen){Section(2);return;}
            if (_page == Page.Tools && _tab==PlotsMenuUI.MenuTab.Config && _section==4){Section(0);return;}
            if (_page == Page.Tools) { if(PlotsMenuUI.Binding!=null){Section(2);return;} BackTools(); return; }
#endif
            if(_page is Page.Wardrobe or Page.Product or Page.Journal or Page.Largo){Render(Page.Editor);return;}
            if (_page == Page.Spawn) { Render(_spawnReturn); return; }
            if (_page == Page.Groups)
            {
                if(RanchNavigation.From==RanchNavigation.Source.Groups)_menu.Close();else Render(Page.Catalog);
                return;
            }
            if (_page == Page.Catalog) { Render(Page.Home); return; }
            if (_page == Page.Encounters) { Render(Page.Catalog); return; }
            if (_page == Page.Editor && _fromCatalog) { Render(Page.Catalog); return; }
            if (_page == Page.Editor && RanchNavigation.From == RanchNavigation.Source.Home)
            { Render(Page.Home); return; }
            _menu.Close();
        }

        internal static void Closed()
        {
            if(_menu==null)return;
            #if !WORLDS_ONLY
            CloseTone();
            if(Ready)RememberF5();
#endif
            if(_page==Page.Naming)Placement.PrefabTool.Cancel();
            PlotsMenuUI.Binding=null;
            Clear();
            Ready = false;
            _groupDraft=_targetGroup=null;_removeGroup=null;
            SlimeProviders.Items.Clear();
            if (_next == null && EditingSpawner) _next = () => SpawnerMenuUI.ResumeFromSlimes(null);
            if (_next == null && RanchNavigation.From == RanchNavigation.Source.Tab) _next = PlotsMenuUI.OpenMenu;
            RanchNavigation.AfterClose(_next);
            _next = null;
            _menu = null;
        }

        internal static void Leave(Action next)
        {
            _next = next;
            _menu.Close();
        }

        // Only reuse a finished, unedited home page on the same Starlight canvas.
        private static RectTransform cachedHome;
        private static TextMeshProUGUI cachedSync;
        private static int homeKey;
        internal static void DiscardHome(){
            if(cachedHome)Object.Destroy(cachedHome.gameObject);
            cachedHome=null;cachedSync=null;
        }
        private static int HomeKey()=>HashCode.Combine(Loc.Current,Screen.width,Screen.height,
            SceneBuilder.SceneBuilderManager.Count,SlimeLibrary.Designs.Count,SpawnerCatalog.CachedSlimes.Count,
            Starlight.Networking.Multiplayer.IsActive,HashCode.Combine(_theme.PrimaryColor,_theme.AccentAlternateColor,UIBlueprint.ScaleFactor,GamepadHelper.Available,GamepadHelper.Layout));
        private static void Clear()
        {
            CloseKeys();
            if(_page==Page.Home && _panel!=null && Ready
#if !WORLDS_ONLY
                && pendingArt.Count==0
#endif
            ){
                DiscardHome();
                if(_focus)_focus.localScale=_focusScale;
                cachedHome=_panel;cachedSync=syncLine;
                _panel.gameObject.SetActive(false);_panel=null;
            }
            speakerParts.Clear();
            awaitingSpeaker=false;
            netDetail=netCounts=netPlayers=syncLine=null;
#if !WORLDS_ONLY
            pendingArt.Clear();brushWheel=null;wheelChanged=null;DockImages.Clear();
            Previews.Clear();
            Results.Clear();
            Array.Clear(Cells);
            _searchDue = -1;
#endif
            if (_panel != null)
            {
                _panel.gameObject.SetActive(false);
                Object.Destroy(_panel.gameObject);
            }
            _focus = null;
            inspected=null;
            _panel = null;
            fields.Clear();
            _name = null;
            _status = null;
            Array.Clear(Swatches);
            Array.Clear(Channels);
        }

        internal static void Animate()
        {
            if(previousPanel){KeyboardShortcuts();return;}
            if(_panel!=null)PanelInput();
            if(previousPanel||!_panel||!Ready)return;
            NetworkLabels();
            if(_page==Page.Missions){UpdateSpeaker();RefreshJournal();}
            if(_page is Page.WorldTerms or Page.Worlds)CheckPublication();
#if !WORLDS_ONLY
            TickArt();if((_page==Page.Finish && _textures)||(_page==Page.Brush&&_palette&&!legacy))finishTiles.Tick();
            if(_page==Page.Finish && toneOpen){TickTone();AnimatePanel();return;}
            if ((_page == Page.Tools || _page == Page.Finish) && _panel != null) TickTools();
            if(((_page==Page.Brush && !_palette)||(_page==Page.Finish && !_textures)) && InputHelper.GetMouseButton(0) &&
                PickWheel(brushWheel,InputHelper.GetMousePosition(),out var picked))wheelChanged?.Invoke(picked);
            if((_page==Page.Brush || _page==Page.Finish) && DockImages.Count>0)
            {
                Themes.TextureFactory.WarmStep();
                Themes.TextureFactory.BeginThumbFrame();
                TickDockImages();
            }
#endif
            if (_page == Page.Worlds && _loadingWorlds && _worlds.IsCompleted)
            {
                _loadingWorlds = false;
                Render(Page.Worlds);
            }
            AnimatePanel();
        }

        private static bool Docked
        {
            get
            {
#if !WORLDS_ONLY
                return (_page==Page.Finish && RanchNavigation.From==RanchNavigation.Source.Tone) ||
                    (_page==Page.Tools && _tab is PlotsMenuUI.MenuTab.Scene or PlotsMenuUI.MenuTab.Plots or PlotsMenuUI.MenuTab.Houses or PlotsMenuUI.MenuTab.Structures or PlotsMenuUI.MenuTab.FreeBuild);
#else
                return false;
#endif
            }
        }

        private static GameObject inspected;
        private static void AnimatePanel()
        {
            if (_panel == null) return;
            var events = UnityEngine.EventSystems.EventSystem.current;
            var selected = events == null ? null : events.currentSelectedGameObject;
            if (selected != inspected)
            {
                inspected=selected;
                var next = selected == null ? null : selected.transform;
                if (_focus != null) _focus.localScale = _focusScale;
                _focus = null;
                if (next != null && next.IsChildOf(_panel) && selected.GetComponent<UnityEngine.UI.Button>() != null)
                {
                    _focus = next;
                    _focusScale = next.localScale;
                    _focusTime = 0f;
                }
            }
            if (_focus != null && _focusTime < 1f)
            {
                _focusTime = Mathf.Min(1f,_focusTime + Time.unscaledDeltaTime * 7f);
                _focus.localScale = _focusScale * (1f + .019f * _focusTime * (2f - _focusTime));
            }
            if (_start < 0f && Screen.width==lastWidth && Screen.height==lastHeight)return;
            lastWidth=Screen.width;lastHeight=Screen.height;
            float t = Mathf.Clamp01((Time.unscaledTime - _start) / 0.10f);
            float scale=Mathf.Max(.01f,UIBlueprint.ScaleFactor);
            float fit=Mathf.Min(1f,Mathf.Min((Screen.height/scale-34f)/(Docked?1006f:936f),
                (Screen.width/scale-36f)/(Docked?560f:1190f)));
            fit=Mathf.Max(.25f,fit);
            if(Docked)_panel.anchoredPosition=new Vector2((18-50*(1-t)*(1-t))*UIBlueprint.ScaleFactor,0);
            _panel.localScale = Vector3.one * (fit * (1f - 0.045f * (1f - t) * (1f - t)));
            if (t >= 1f) _start = -1f;
        }

        private static int lastWidth,lastHeight;
        private static FontTheme _baseFont;
        private static void Render(Page page)
        {
            Clear();
            _page = page;
            if(page!=Page.Missions)showFanNotice=false;
#if !WORLDS_ONLY
            if(page!=Page.Tools)listField=-1;
            if(page!=Page.Tools && page!=Page.Finish && page!=Page.Brush)pickRegion=false;
#endif
            _font=MenuFonts.ForLanguage(_baseFont);
#if !WORLDS_ONLY
            _theme=BuilderTheme();
#endif
            if(page==Page.Home){
                int key=HomeKey();
                if(cachedHome && cachedHome.parent==_menu.transform && homeKey==key){
                    _panel=cachedHome;syncLine=cachedSync;refreshAt=0;
                    cachedHome=null;cachedSync=null;_fromCatalog=false;
                    _panel.SetAsLastSibling();_panel.gameObject.SetActive(true);
                    _start=Time.unscaledTime;AnimatePanel();return;
                }
                DiscardHome();homeKey=key;
            }
            _panel = new PanelUIBlueprintV01
            {
                Name = "CRB.Window", Size = Docked?new(540,1006):new(1190, 936), Color = UIColor.Primary, CornerRadius = Docked?23:35
            }.Render(_theme, _font, _menu.transform);
            if(Docked)_panel.anchorMin=_panel.anchorMax=_panel.pivot=new Vector2(0,.5f);
            var shadow = _panel.gameObject.AddComponent<Shadow>();
            shadow.effectDistance = new Vector2(0f, -9f * UIBlueprint.ScaleFactor);
            shadow.effectColor = new Color(0.12f, 0.09f, 0.13f, 0.28f);
            _start = Time.unscaledTime;
            AnimatePanel();

            bool online=Starlight.Networking.Multiplayer.IsActive;
            if(!Docked)Box(0,403,1134,92,UIColor.AccentAlternate,26).raycastTarget=false;
            var title = page==Page.NewStudio?T("Nuevo mundo","New world"):page==Page.Missions?(AtStation?T("Intercom · Fans","Intercom · Fan stories"):T("Misiones de fans","Fan missions")):page==Page.MissionEdit?EditorTitle():
                page==Page.PublishWorld?T("Exportar mundo","Export world"):page==Page.WorldTerms?T("Créditos y uso","Credits and use"):page==Page.District&&!string.IsNullOrWhiteSpace(draftZone?.Name)?draftZone.Name.Replace("<","‹"):page is Page.MapEdit or Page.District?T("Editar mapa","Edit map"):page==Page.Weather?T("Clima","Weather"):page==Page.House?Loc.T("house_title"):page==Page.Wardrobe?T("Cápsulas de moda","Fashion Pods"):page==Page.Product?T("Diseñar plort","Plort design"):page is Page.Journal or Page.Largo?"Slimepedia":page==Page.Brush?T("Pincel","Brush"):page==Page.Naming?T("Guardar plano","Save prefab"):page == Page.Finish ? T("Acabado","Appearance") : page == Page.Worlds ? T("Mundos","Worlds") :
#if !WORLDS_ONLY
                page == Page.Tools ? ToolTitle :
#endif
                page == Page.Groups ? T("Generadores","Spawner groups") : page == Page.Home ? "Custom Ranch Builder" :
                page == Page.Spawn ? T("Editar grupo","Group settings") :
                page == Page.Encounters ? T("Gordos y cápsulas","Gordos & treasure pods") :
                page == Page.Catalog ? T("Generadores","Spawners") : Loc.T("tab_slimes");
            if(Docked)
            {
                #if !WORLDS_ONLY
                bool grading=page==Page.Finish;
                int badge=grading?4:Array.FindIndex(PlotsMenuUI.MenuTabs,t=>t.Page==_tab);
                if(badge>=0)LaterArt(_panel,badge,-210,455,60,60);
                Text(grading?T("Ajustar color","Adjust color"):SectionName(_tab),-31,online?468:453,269,online?40:57,online?24:29,true);
                if(online){syncLine=Text("",-31,435,266,28,15,true,UIColor.TextCategory);refreshAt=0;}
#endif
                Button(T("Atrás","Back"),180,453,126,51,Back,true,true);
                Box(0,414,490,2,UIColor.Accent,0);
            }
            else
            {
            #if !WORLDS_ONLY
            int badge=page switch {
                    Page.Home or Page.House=>10,Page.Brush or Page.Finish=>4,Page.Naming=>2,
                    Page.Tools=>Array.FindIndex(PlotsMenuUI.MenuTabs,t=>t.Page==_tab),
                    Page.NewStudio or Page.Worlds or Page.Weather or Page.Missions or Page.MissionEdit or Page.PublishWorld or Page.WorldTerms=>0,Page.Spawn or Page.Groups or Page.Catalog=>13,_=>9
                };
                LaterArt(_panel,badge is <0 or 8 ? 9 : badge,-513,403,68,68);
                Text(title,online?-164:-74,403,online?610:790,68,page==Page.Home?35:32,true,UIColor.TextGeneral);
#else
                Text(title,-160,402,610,64,36,true);
#endif
            HeaderStatus(255,403,213,48);
            Button(page == Page.Home ? T("Cerrar", "Close") : Loc.T("spw_back"), 464, 402, 176, 58, Back, true, true);

            }
            if (page == Page.Home) Home();
            else if(page==Page.NewStudio)NewStudio();
            else if(page==Page.Missions)JournalPanel();
            else if(page==Page.MissionEdit)MissionEditor();
            else if(page==Page.PublishWorld)PublicationPanel();
            else if(page==Page.WorldTerms)PublicationTerms();
            else if (page == Page.Worlds) Worlds();
            else if (page == Page.Weather) WeatherPanel();
            else if(page==Page.MapEdit)MapEditor();
            else if(page==Page.District)DistrictEditor();
#if !WORLDS_ONLY
            else if (page == Page.Tools) Tools();
            else if (page == Page.Finish && RanchNavigation.From==RanchNavigation.Source.Tone) TonePanel();
            else if (page == Page.Finish) FinishPanel();
            else if(page==Page.Brush)BrushPanel();
            else if(page==Page.Naming)NamePrefab();
#endif
            else if (page == Page.Groups) Groups();
            else if(page==Page.House){
                for(int i=0;i<3;i++){
                    int choice=i;
                    Button(Loc.T(i==0?"sleep_morning":i==1?"sleep_night":"sleep_6h"),0,161-i*141,680,94,
                        ()=>Leave(()=>Houses.HouseInteraction.Sleep(choice)),i!=0);
                }
                Button(Loc.T("exit"),0,-313,388,60,Back,true);
            }
            else if (page == Page.Catalog) Catalog();
            else if (page == Page.Encounters) EncounterPanel();
            else if (page == Page.Editor) Editor();
            else if (page == Page.Product) Product();
            else if(page==Page.Wardrobe)Wardrobe();
            else if (page == Page.Journal) Journal();
            else if(page==Page.Largo)LargoEditor();
            else Spawner();
        }

        private static void Home()
        {
            _fromCatalog = false;
            #if !WORLDS_ONLY
            Text(T("Construir","Build"),-302,296,489,48,28,true,UIColor.TextCategory);
            var counter=Box(21,296,211,41,UIColor.AccentAlternate,19);
            counter.raycastTarget=false;
            Text(SceneBuilder.SceneBuilderManager.Count+T(" modelos"," models"),21,296,194,37,17,false,UIColor.TextCategory);
            Text(T("Criaturas","Creatures"),355,296,380,48,28,true,UIColor.TextCategory);
            var sceneTile=Place(new ButtonUIBlueprintV01{
                Name="OpenScene",Position=new(-211,179),Size=new(674,151),CornerRadius=26,
                ButtonColors=UIColorBlock.Buttons,OnClick=()=>OpenTools(PlotsMenuUI.MenuTab.Scene,"tab_scene")
            });
            LaterArt(sceneTile,0,-256,0,111,111);
            Text(T("Escena","Scene"),-173,203,392,53,34,true,UIColor.TextButton);
            Text(T("Modelos, texturas y cámara libre","Models, textures and free camera"),-155,153,432,42,18,true,UIColor.TextCategory);
            Text(">",70,179,58,56,34,false,UIColor.TextButton);
            int index=0;
            foreach(var item in PlotsMenuUI.MenuTabs)
            {
                var target=item;
                if(target.Page==PlotsMenuUI.MenuTab.Slimes || target.Page==PlotsMenuUI.MenuTab.Scene)continue;
                int n=index++;
                var name=Label(SectionName(target.Page),n==6?221:215,40,21,true,UIColor.TextButton);
                name.Position=n==6?new(-119,0):new(38,16);
                var sub=Label(HomeHint(target.Page),n==6?277:215,31,15,true,UIColor.TextCategory);
                sub.Position=n==6?new(160,0):new(38,-18);
                var tile=Place(new ButtonUIBlueprintV01{
                    Name="Home."+target.Page,Position=n==6?new(-211,-306):new(-386+348*(n%2),39-113*(n/2)),
                    Size=n==6?new(674,61):new(326,94),
                    ButtonColors=UIColorBlock.AlternativeButtons,CornerRadius=20,
                    OnClick=()=>{try{OpenTools(target.Page,target.Key);}catch(Exception ex){Error(ex);}},
                    Children=new(){name,sub}});
                LaterArt(tile,n+1,n==6?-285:-113,0,n==6?49:62,n==6?49:62);
            }
            Box(355,61,391,386,UIColor.AccentAlternate,26);
            var creatures=SpawnerCatalog.CachedSlimes;
            if(creatures.Count==0)LaterArt(_panel,9,355,167,115,115);
            SpawnEntry Portrait(string name){
                foreach(var entry in creatures)
                    if(entry.RefId?.Contains(name,StringComparison.OrdinalIgnoreCase)==true ||
                       entry.Display?.Contains(name,StringComparison.OrdinalIgnoreCase)==true)return entry;
                return null;
            }
            var featured=Portrait("Springtail")??Portrait("Ringtail");
            var trio=new[]{Portrait("Angler"),featured,Portrait("Boom")};
            for(int i=0;i<trio.Length;i++){
                if(trio[i]!=null)Icon(trio[i],244+111*i,i==1?177:159,i==1?112:91);
                else if(creatures.Count>0)LaterArt(_panel,9,244+111*i,167,91,91);
            }
            Button(T("Mis slimes","My slimes"),355,57,342,63,OpenEditor);
            Button(T("Generadores","Spawners"),355,-19,342,59,()=>Render(Page.Catalog),true);
            Text(T("Mis diseños","My designs")+"  ·  "+SlimeLibrary.Designs.Count,355,-87,345,38,21);
            LaterArt(_panel,8,355,-215,390,127);
            Button(T("Mundos","Worlds"),355,-307,390,61,OpenWorlds);
            Box(0,-358,1100,2,UIColor.Accent,0);
            Button(T("Guía de mando","Controller guide"),-397,-402,302,53,()=>OpenTools(PlotsMenuUI.MenuTab.Config,"tab_config",section:2,guide:true),true);
            Button(T("Red y sincronización","Network and sync"),0,-402,432,53,()=>OpenTools(PlotsMenuUI.MenuTab.Config,"tab_config",section:5),true);
            if(GamepadHelper.Available){
                var buttons=PadLabels(GamepadHelper.Layout);
                Text(buttons.south+T("  Aceptar","  Confirm")+"   ·   "+buttons.east+T("  Volver","  Back"),398,-402,306,42,18,false,UIColor.TextCategory);
            }else Text("STARLIGHT   /   v"+ModEntry.Version,399,-402,302,42,18,false,UIColor.TextCategory);
#else
            Text(T("Construcción", "Build"), -300, 295, 492, 44, 29, true, UIColor.TextCategory);
            Text(T("Criaturas", "Creatures"), 324, 295, 424, 44, 29, true, UIColor.TextCategory);
            int i = 0;
            foreach (var item in PlotsMenuUI.MenuTabs)
            {
                var page = item.Page;
                if (page == PlotsMenuUI.MenuTab.Slimes) continue;
#if WORLDS_ONLY
                Button(Loc.T(item.Key), -403 + (i % 2) * 305, 192 - (i / 2) * 138, 284, 111,
                    () => Leave(() => PlotsMenuUI.OpenPage(page)), i >= 6);
#else
                Tile(Loc.T(item.Key), HomeHint(page), -403 + (i % 2) * 305, 192 - (i / 2) * 138,
                    284, 111, () => OpenTools(page, item.Key), i);
#endif
                i++;
            }
            Box(333, -15, 432, 530, UIColor.AccentAlternate, 26);
            var list = SpawnerCatalog.Slimes;
            for (int n = 0; n < 3 && n < list.Count; n++)
                Icon(list[n], 224 + 110 * n, 146, 95);
            Button(Loc.T("tab_slimes"), 333, 27, 368, 76, OpenEditor);
            Button(Loc.T("spw_title"), 333, -72, 368, 76, () => Render(Page.Catalog));
            Text(T("Mis diseños", "My designs") + "  ·  " + SlimeLibrary.Designs.Count, 333, -193, 390, 55, 25);
#if WORLDS_ONLY
            Button("WORLDS", 0, -325, 470, 64, OpenWorlds);
            Text("Custom Ranch Builder  " + ModEntry.Version + "     /     Starlight 5   +   Prism",
                0, -408, 1050, 49, 23, false, UIColor.TextCategory);
#else
            Box(0, -323, 1100, 3, UIColor.Accent, 0);
            Button("WORLDS", -322, -380, 450, 73, OpenWorlds);
            Text("Starlight   /   Prism", 173, -380, 310, 46, 22, false, UIColor.TextCategory);
            Text("v" + ModEntry.Version, 470, -380, 150, 46, 22);
#endif
#endif
        }

        private static void Catalog()
        {
            var list = _animals ? SpawnerCatalog.Animals : SpawnerCatalog.Slimes;
            if(_customOnly)list=list.FindAll(s=>s.IsCustom);
            const int perPage = 12;
            int pages = Math.Max(1, (list.Count + perPage - 1) / perPage);
            _catalogPage = Math.Clamp(_catalogPage, 0, pages - 1);
            void Group(bool animals,bool custom){_animals=animals;_customOnly=custom;_catalogPage=0;Render(Page.Catalog);}
            Button("Slimes",-484,287,120,57,()=>Group(false,false),_animals||_customOnly);
            Button(T("Mis slimes","Custom"),-339,287,150,57,()=>Group(false,true),!_customOnly);
            Button(T("Animales","Animals"),-179,287,150,57,()=>Group(true,false),!_animals);
            Button(T("Grupos","Groups"),-26,287,136,57,()=>{_groupOffset=0;Render(Page.Groups);},true);
            Button(T("+ Crear slime","+ New slime"),154,287,204,57,()=>{_fromCatalog=true;_editId=Guid.Empty;_draft=PendingDesign();OpenEditor();});
            Button(T("Gordos y cápsulas","Gordos & pods"),405,287,278,57,OpenEncounters,true);
            if(list.Count==0)Text(T("Todavía no hay slimes en esta lista","No slimes in this list yet"),0,0,1000,66);
            for (int i = 0; i < perPage; i++)
            {
                int index = _catalogPage * perPage + i;
                if (index >= list.Count) break;
                var entry = list[index];
                int x = -417 + (i % 4) * 278, y = 145 - i / 4 * 177;
                var bp = new ButtonUIBlueprintV01
                {
                    Name = "Spawn." + entry.RefId, Size = new(257, 162), Position = new(x, y), CornerRadius = 19,
                    ButtonColors = entry.IsCustom ? UIColorBlock.Buttons : UIColorBlock.AlternativeButtons,
                    OnClick = () => { try { Choose(entry); } catch (Exception ex) { Error(ex); } },
                    Children = new()
                };
                if (entry.Icon != null)
                    bp.Children.Add(new PanelUIBlueprintV01 { Name = "Icon", Position = new(0, 24),
                        Size = new(99, 99), Sprite = entry.Icon, CustomColor = Color.white });
                var text = Label(entry.Display, 235, 49, 20, false, UIColor.TextButton);
                text.Position = new(0, -53);
                bp.Children.Add(text);
                var root=Place(bp);
#if !WORLDS_ONLY
                if(entry.Icon==null)LaterArt(root,9,0,24,95,95);
#endif
                foreach(var icon in root.GetComponentsInChildren<Image>(true))
                    if(icon.transform!=root && icon.sprite!=null){icon.preserveAspect=true;icon.raycastTarget=false;}
            }
            PageArrow("<", -300, -333, 170, 61, () =>
                { _catalogPage = (_catalogPage + pages - 1) % pages; Render(Page.Catalog); }, true);
            PageArrow(">", 300, -333, 170, 61, () =>
                { _catalogPage = (_catalogPage + 1) % pages; Render(Page.Catalog); }, true);
            PageNumber((_catalogPage + 1) + " / " + pages, 0, -333, 300, 54);
            Box(0,-378,772,6,UIColor.AccentAlternate,3).raycastTarget=false;
            float fill=772f*(_catalogPage+1)/pages;
            Box((fill-772)/2,-378,fill,6,UIColor.Accent,3).raycastTarget=false;
            _status = Text(list.Count+T(" disponibles   ·   Elegí una especie para configurar el grupo"," available   ·   Choose a species to set up its group"), 0, -414, 1080, 49, 18,false,UIColor.TextCategory);
        }

        private static RectTransform Place(UIBlueprint blueprint){
            var root=blueprint.Render(_theme,_font,_panel);
            if(blueprint is ButtonUIBlueprintV01 b)
                StyleControl(root,_theme,b.ButtonColors==UIColorBlock.Buttons,b.Name?.StartsWith("CRB.")==true?b.Name[4..]:"");
            if(blueprint is InputUIBlueprintV01){
                var field=root.GetComponentInChildren<TMP_InputField>(true);
                if(field!=null){
                    field.richText=false;field.interactable=true;field.readOnly=false;
                    if(field.targetGraphic!=null)field.targetGraphic.raycastTarget=true;
                    fields.Add(field);
                }
            }
            return root;
        }

        private static Image Box(float x, float y, float w, float h, UIColor color, int radius = 14)
        {
            var image=Place(new PanelUIBlueprintV01
            {
                Name = "Panel", Size = new(w, h), Position = new(x, y), Color = color, CornerRadius = radius
            }).GetComponent<Image>();
            image.raycastTarget=false;
            return image;
        }

        private static TextUIBlueprintV01 Label(string title, float width, float height, int size, bool left, UIColor color) =>
            new()
            {
                Name = "Label", Size = new(width, height), DisableAutoTranslation = true, TextContent = title,
                Alignment = left ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Center,
                EnableAutoSizing = true, FontAutoSizeMin = Math.Min(size,Math.Max(11,size*.62f)), FontAutoSizeMax = size, FontSize = size, Color = color
            };

        private static TextMeshProUGUI Text(string title, float x, float y, float w, float h, int size = 26,
            bool left = false, UIColor color = UIColor.TextGeneral)
        {
            var bp = Label(title, w, h, size, left, color);
            bp.Position = new(x, y);
            var text = Place(bp).GetComponent<TextMeshProUGUI>();
            text.richText = false;
            text.enableWordWrapping=true;
            text.overflowMode=TextOverflowModes.Ellipsis;
            text.raycastTarget = false;
            return text;
        }

        private static void PageArrow(string title,float x,float y,float w,float h,Action action,bool alternate=false)
            =>Button(title,x,y,w,h,action,alternate,role:ControllerRole.Page);

        private static TextMeshProUGUI PageNumber(string title,float x,float y,float w,float h,int size=21)
        {
            var counter=Place(new ButtonUIBlueprintV01{
                Name="CRB.Page",Position=new(x,y),Size=new(w,h),CornerRadius=18,
                ButtonColors=UIColorBlock.AlternativeButtons,Interactable=false,
                ControllerRole=ControllerRole.ShownPage,OnClick=()=>{},
                Children=new(){Label(title,w-12,h-4,size,false,UIColor.TextButton)}
            });
            // Starlight reads ShownPage when the controller changes pages.
            var control=counter.GetComponent<Button>();
            if(control!=null){
                var colors=control.colors;
                colors.disabledColor=_theme.AccentAlternateColor;
                colors.fadeDuration=0;
                control.colors=colors;
                if(control.targetGraphic!=null)control.targetGraphic.raycastTarget=false;
            }
            var caption=counter.GetComponentInChildren<TextMeshProUGUI>(true);
            caption.raycastTarget=false;
            return caption;
        }

        private static TextMeshProUGUI Button(string title, float x, float y, float w, float h, Action action,
            bool alternate = false, bool back = false, ControllerRole role=ControllerRole.None)
        {
            var control = Place(new ButtonUIBlueprintV01
            {
                Name = "CRB." + title, Size = new(w, h), Position = new(x, y), CornerRadius = Math.Min(20,(int)(h*.36f)),
                ButtonColors = alternate ? UIColorBlock.AlternativeButtons : UIColorBlock.Buttons,
                ControllerRole = back ? ControllerRole.Back : role,
                OnClick = () =>
                {
                    try { action(); }
                    catch (Exception ex) { Error(ex); }
                },
                Children = new() { Label(title, w - (w<=62?4:16), h - 4,
                    h<=45?18:w<=158?16:w<=235&&title.Length>=16?16:h<=60?20:w<315?22:24, false, UIColor.TextButton) }
            });
            var label=control.GetComponentInChildren<TextMeshProUGUI>(true);
            if(label){
                label.overflowMode=TextOverflowModes.Ellipsis;
                label.enableWordWrapping=true;
                label.richText=false;
                label.raycastTarget=false;
            }
            return label;
        }

        private static void Icon(SpawnEntry entry, float x, float y, int size)
        {
            SpriteIcon(entry?.Icon,x,y,size);
        }

        private static void SpriteIcon(Sprite icon,float x,float y,int size)
        {
            if (icon == null) return;
            var image = Place(new PanelUIBlueprintV01
            {
                Name = "Icon", Position = new(x, y), Size = new(size, size), Sprite = icon, CustomColor = Color.white
            }).GetComponent<Image>();
            image.preserveAspect = true;
            image.raycastTarget = false;
        }

        private static Slider SliderAt(string name, int x, int y, int width, int low, int high, int value, Action<float> changed) =>
            Place(new SliderUIBlueprintV01
            {
                Name = name, Size = new(width, 38), Position = new(x, y), HandleWidth = 62,
                MinValue = low, MaxValue = high, DefaultValue = value, WholeNumbers = true, onValueChanged = changed
            }).GetComponent<Slider>();

        private static void Error(Exception ex)
        {
            ModEntry.LogErrorOnce("RanchMenu." + ex.GetType().Name, ex);
            if (_status != null) _status.text = T("No se pudo completar. ", "Could not complete. ") + ex.Message;
        }

        private static void Editor()
        {
            var nameRoot = Place(new InputUIBlueprintV01
            {
                Name = "SlimeName", Position = new(-290, 311), Size = new(520, 50), CornerRadius = 17,
                BackgroundColor = UIColor.AccentAlternate, PlaceHolderContent = T("Nombre del slime", "Slime name"),
                DisablePlaceHolderAutoTranslation = true, DefaultValue = _draft.Name ?? "", FontSize = 30,
                OnValueChanged = value => _draft = _draft with { Name = value }
            });
            _name = nameRoot.GetComponentInChildren<TMP_InputField>(true);
            _name.characterLimit = 32;
            _name.richText = false;

            var summary=Place(new InputUIBlueprintV01 {
                Name="SlimeSummary",Position=new(-290,256),Size=new(520,44),CornerRadius=13,
                BackgroundColor=UIColor.AccentAlternate,PlaceHolderContent=T("Descripción de Slimepedia","Slimepedia description"),
                DisablePlaceHolderAutoTranslation=true,DefaultValue=_draft.Summary??"",FontSize=19,
                OnValueChanged=value=>_draft=_draft with{Summary=value}
            }).GetComponentInChildren<TMP_InputField>(true);
            summary.characterLimit=150;
            summary.richText=false;
            Selector(T("Cuerpo","Body"),211,DesignStore.Bases,_draft.Body,s=>_draft=_draft with {Body=s});
            Selector(T("Aspecto","Look"),171,DesignStore.Bases,_draft.Appearance,s=>_draft=_draft with {Appearance=s});
            Selector(T("Orejas","Ears"),131,DesignStore.EarChoices,_draft.Ears,s=>_draft=_draft with {Ears=s});
            Selector(T("Alas","Wings"),91,DesignStore.WingChoices,_draft.Wings,s=>_draft=_draft with {Wings=s});
            Selector(T("Efecto","Effect"),51,DesignStore.Effects,_draft.Effect,s=>_draft=_draft with {Effect=s});
            Selector(T("Dieta","Diet"),11,DesignStore.Diets,_draft.Diet,s=>_draft=_draft with {Diet=s});
            Button(_draft.CustomPlort?T("Plort propio","Custom plort"):"Plort   ·   "+_draft.Plort,-419,-34,258,42,()=>Render(Page.Product));
            Button("Slimepedia",-153,-34,242,42,()=>Render(Page.Journal));
            Box(0,138,2,380,UIColor.Accent,0);
            Button(T("Radiante","Radiant")+"   "+Loc.T(_draft.Radiant?"on_label":"off_label"),158,-23,258,52,
                ()=>{_draft=_draft with {Radiant=!_draft.Radiant};Render(Page.Editor);},!_draft.Radiant);
            Button(T("Cápsulas de moda","Fashion Pods"),423,-23,239,52,()=>{fashionPage=0;Render(Page.Wardrobe);},true);
            var bands = new[]{T("Arriba","Top"),T("Centro","Middle"),T("Abajo","Bottom")};
            for (int i = 0; i < 3; i++)
            {
                int index = i, x = 112 + 176 * i;
                Swatches[i] = Box(x, 301, 160, 47, UIColor.Accent, 12);
                Button(bands[i], x, 242, 160, 49, () => SelectBand(index), true);
            }
            for (int i = 0; i < 3; i++)
            {
                int index = i, y = 175 - i * 60;
                string label = "RGB"[i].ToString();
                Text(label, 61, y, 60, 50);
                Channels[i] = SliderAt(label, 316, y, 380, 0, 255, Channel(i), f => SetChannel(index, (int)f));
            }
            SelectBand(_band);
            bool editing=_editId!=Guid.Empty;
            if(Starlight.Networking.Multiplayer.IsClient){Text(T("Solo el anfitrión puede guardar las especies de esta partida.","Only the host can save species for this session."),0,-89,1074,60,22,false,UIColor.TextCategory);}else{
            Button(editing?T("Guardar cambios","Save edits"):T("Guardar","Save"),-290,-89,520,55,()=>Save(false),true);
            if(editing)Button(T("Guardar como variante","Save as variant"),290,-89,520,55,()=>{DuplicateDraft(_draft);Save(false);});
            else Button(EditingSpawner?T("Crear y añadir","Create and add"):T("Crear y usar","Create and use"),290,-89,520,55,()=>Save(true));}
            _status=Text("",0,-138,1080,34,18,false,UIColor.TextCategory);
            UpdateColor();
            DrawSlimeLibrary();
        }

        private static void Selector(string label, int y, string[] options, string value, Action<string> set)
        {
            Text(label, -455, y, 184, 39, 19, true);
            int index = Math.Max(0,Array.IndexOf(options, value));
            string Caption() => Loc.Current != Loc.Lang.ES ? T(options[index],options[index]) : options[index] switch
            {
                "None"=>"Sin", "Glow"=>"Brillo", "Fruit" => "Fruta", "Veggie" => "Vegetales", "Meat" => "Carne", "Nectar" => "Néctar", _ => options[index]
            };
            var text = Text(Caption(), -188, y, 191, 39, 19);
            void Change(int direction)
            {
                index = (index + direction + options.Length) % options.Length;
                set(options[index]);
                text.text = Caption();
            }
            Button("<", -317, y, 51, 37, () => Change(-1), true);
            Button(">", -63, y, 51, 37, () => Change(1), true);
        }

        private static int BandColor(int band) => band == 0 ? _draft.Top : band == 1 ? _draft.Middle : _draft.Bottom;
        private static int Channel(int channel) => (BandColor(_band) >> ((2 - channel) * 8)) & 255;
        private static void SelectBand(int index)
        {
            _band = index;
            _syncing = true;
            try
            {
                for (int i = 0; i < 3; i++)
                {
                    Channels[i].value = Channel(i);
                    Swatches[i].rectTransform.localScale = Vector3.one * (index == i ? 1.05f : 0.88f);
                }
            }
            finally { _syncing = false; }
            UpdateColor();
        }

        private static void SetChannel(int channel, int value)
        {
            if (_syncing) return;
            int shift = (2 - channel) * 8;
            int color = (BandColor(_band) & ~(255 << shift)) | (value << shift);
            _draft = _band switch
            {
                0 => _draft with { Top = color },
                1 => _draft with { Middle = color },
                _ => _draft with { Bottom = color }
            };
            UpdateColor();
        }

        private static void UpdateColor()
        {
            for (int i = 0; i < 3; i++) Swatches[i].color = SlimeLibrary.ColorOf(BandColor(i));
            if (_status != null) _status.text = T("Color", "Color") + "   " + (_band + 1) + "    /    #" + BandColor(_band).ToString("X6");
        }

        private static void DuplicateDraft(SlimeDesign template)
        {
            _editId=Guid.Empty;
            var name=template.Name?.Trim()??"";
            if(name.Length>25)name=name.Substring(0,25);
            int i=2;
            string candidate;
            do {candidate=name+" "+i++;}
            while(System.Linq.Enumerable.Any(SlimeLibrary.Designs.Values,d=>StringComparer.OrdinalIgnoreCase.Equals(d.Name,candidate)));
            _draft=template with{Name=candidate};
            _confirmDelete=Guid.Empty;
        }

        private static void Save(bool use)
        {
            if (!SlimeLibrary.Ready) { _status.text = T("Prism todavía no está listo.", "Prism is not ready yet."); return; }
            _draft = _draft with { Name = _name.text.Trim() };
            if (string.IsNullOrWhiteSpace(_draft.Name))
            { _status.text = T("Poné un nombre primero.", "Enter a name first."); return; }
            foreach (var d in SlimeLibrary.Designs)
                if (d.Key!=_editId && string.Equals(d.Value.Name, _draft.Name, StringComparison.OrdinalIgnoreCase))
                { _status.text = T("Ya existe. Elegí otro nombre.", "Already saved. Pick another name."); return; }
            if(_editId!=Guid.Empty)
            {
                SlimeLibrary.Edit(_editId,_draft);
                _editId=Guid.Empty;_draft=new();
                Render(Page.Editor);
                _status.text=T("Cambios guardados. Reiniciá el juego para actualizar la especie.","Saved. Restart the game to reload this species.");
                return;
            }
            var key = SlimeLibrary.Create(_draft);
            ClearPendingDesign();
            var def = SlimeLibrary.Find(key);
            _pageIndex = 0;
            _external = false;
            var saved = _draft.Name;
            _draft = new();
            Render(Page.Editor);
            if (def == null || !SaveRegistry.IsRegistered(def))
            {
                _status.text = T("Diseño guardado. Reiniciá el juego para reintentar el registro.",
                    "Design saved. Restart the game to retry registration.");
                return;
            }
            _status.text = T("Guardado   ·   ", "Saved   ·   ") + saved;
            if (use) Choose(SpawnerCatalog.AddCustom(def, saved));
        }

        private static bool showLargos;
        private static LargoBook.Item largoItem;
        private static SlimeDesign largoDraft;
        private static void LargoEditor()
        {
            Field(T("Nombre","Name"),largoDraft.Name,293,55,32,v=>largoDraft=largoDraft with{Name=v});
            Field(T("Descripción","Description"),largoDraft.Summary,203,90,150,v=>largoDraft=largoDraft with{Summary=v});
            Field(T("Slimología","Slimeology"),largoDraft.Slimeology,83,120,480,v=>largoDraft=largoDraft with{Slimeology=v});
            Field(T("Riesgos","Rancher risks"),largoDraft.Risks,-54,120,480,v=>largoDraft=largoDraft with{Risks=v});
            Field(T("Plortonomía","Plortonomics"),largoDraft.Plortonomics,-191,120,480,v=>largoDraft=largoDraft with{Plortonomics=v});
            var feedback=Text("",0,-298,1060,50,18);
            Button(T("Cancelar","Cancel"),-268,-380,510,66,()=>Render(Page.Editor),true);
            Button(T("Guardar ficha","Save entry"),268,-380,510,66,()=>{
                try{LargoBook.Save(largoItem,largoDraft);Render(Page.Editor);}
                catch(Exception e){feedback.text=e.Message;}
            });
        }
        private static void DrawSlimeLibrary()
        {
            int count = showLargos?LargoBook.Items.Count:_external ? SlimeProviders.Items.Count : SlimeLibrary.Order.Count;
            int pages = Math.Max(1, (count + PageSize - 1) / PageSize);
            _pageIndex = Math.Clamp(_pageIndex, 0, pages - 1);
            void LibraryTab(bool mods,bool largos){
                _external=mods;showLargos=largos;_pageIndex=0;Render(Page.Editor);
            }
            Button(T("Mis slimes","My slimes"),-436,-187,225,55,()=>LibraryTab(false,false),_external||showLargos);
            Button("Largos ("+LargoBook.Items.Count+")",-204,-187,219,55,()=>LibraryTab(false,true),!showLargos);
            Button("Mods",10,-187,187,55,()=>LibraryTab(true,false),!_external);
            PageNumber((_pageIndex + 1) + " / " + pages, 329, -187, 148, 47);
            PageArrow("<", 174, -187, 83, 55, () => { _pageIndex = (_pageIndex + pages - 1) % pages; Render(Page.Editor); }, true);
            PageArrow(">", 509, -187, 83, 55, () => { _pageIndex = (_pageIndex + 1) % pages; Render(Page.Editor); }, true);
            if (count == 0){
#if !WORLDS_ONLY
                LaterArt(_panel,9,0,-289,99,99);
#endif
                Text(showLargos?T("Creá un slime con plort propio para formar largos.","Create a slime with a custom plort first."):_external ? T("Sin proveedores activos.", "No active providers.") :
                    T("Tus slimes guardados aparecerán acá.", "Your saved slimes will appear here."), 0,-382,1020,60,21,false,UIColor.TextCategory);}
            for (int row = 0; row < PageSize; row++)
            {
                int i = _pageIndex * PageSize + row;
                if (i >= count) break;
                if(showLargos){
                    var item=LargoBook.Items[i];
                    var d=LargoBook.Read(item);
                    int y=-263-row*73;
                    Box(0,y,1100,65,UIColor.AccentAlternate);
                    var entry=SpawnerCatalog.AddCustom(item.Def,d.Name);
                    if(entry!=null)Icon(entry,-506,y,54);
                    Text(d.Name,-144,y,630,55,22,true);
                    Button(T("Editar ficha","Edit entry"),364,y,338,52,()=>{
                        largoItem=item;largoDraft=d;Render(Page.Largo);
                    });
                }
                else if (_external)
                {
                    var provider = SlimeProviders.Items[i];
                    Row(row, provider.Source, provider.Slime, provider.Template);
                }
                else
                {
                    var id = SlimeLibrary.Order[i];
                    var design = SlimeLibrary.Designs[id];
                    var slime = SlimeLibrary.Find(id);
                    var entry = slime == null ? null : SpawnerCatalog.AddCustom(slime, design.Name);
                    Row(row, design.Appearance + "  /  " + design.Plort, entry, design, id);
                }
            }
        }

        private static void Row(int row, string source, SpawnEntry entry, SlimeDesign template, Guid id=default)
        {
            int y = -263 - row * 73;
            Box(0, y, 1100, 65, UIColor.AccentAlternate);
            if (entry != null) Icon(entry, -506, y, 54);
            else Box(-506, y, 44, 44, UIColor.Accent).color = SlimeLibrary.ColorOf(template.Middle);
            if(template!=null)
            {
                Box(-454,y+15,22,13,UIColor.Accent,5).color=SlimeLibrary.ColorOf(template.Top);
                Box(-454,y,22,13,UIColor.Accent,5).color=SlimeLibrary.ColorOf(template.Middle);
                Box(-454,y-15,22,13,UIColor.Accent,5).color=SlimeLibrary.ColorOf(template.Bottom);
                Text(template.Name,-298,y,256,56,19,true);
            }
            else Text(entry.Display,-320,y,290,56,19,true);
            if(id!=Guid.Empty)
            {
                Button(T("Editar","Edit"),-80,y,139,47,()=>{
                    _editId=id;_draft=template;_confirmDelete=Guid.Empty;Render(Page.Editor);
                    _status.text=T("Editando ","Editing ")+template.Name;
                },true);
                if(!Starlight.Networking.Multiplayer.IsActive)Button(_confirmDelete==id?T("¿Seguro?","Sure?"):T("Borrar","Delete"),459,y,152,47,()=>{
                    if(_confirmDelete==id)
                    {
                        SlimeLibrary.Delete(id);
                        if(_editId==id || _draft==template){_editId=Guid.Empty;_draft=new();}
                        _confirmDelete=Guid.Empty;
                    }
                    else _confirmDelete=id;
                    Render(Page.Editor);
                    if(_confirmDelete!=Guid.Empty)_status.text=T("Se quitará el diseño y sus referencias en generadores.","This removes the design and its spawner references.");
                },true);
            }
            else Text(source,-81,y,163,50,17);
            if(template!=null)Button(T("Duplicar","Duplicate"),86,y,163,47,()=>{
                DuplicateDraft(template);Render(Page.Editor);
                _status.text=T("Variante nueva. Guardá para crearla.","New variant. Save to create it.");
            },true);
            if (entry != null)
                Button(EditingSpawner ? T("Añadir","Add") : T("Usar","Use"),277,y,156,49,()=>Choose(entry));
            else Text(_external ? T("Plantilla", "Template") : T("Sin registrar", "Not registered"), 277, y, 156, 43, 17);
        }

        private static void Choose(SpawnEntry entry)
        {
            if (entry?.Type == null || (entry.IsCustom && !SaveRegistry.IsRegistered(entry.Type)))
            { _status.text = T("Prism no tiene un ID de guardado para este slime.", "Prism has no save ID for this slime."); return; }
            if (EditingSpawner) { Leave(() => SpawnerMenuUI.ResumeFromSlimes(entry.RefId)); return; }
            BeginGroup(entry.Kind,null,entry);
        }
    }
}
