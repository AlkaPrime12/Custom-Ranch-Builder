using System;
using System.Collections.Generic;
using Il2CppTMPro;
using Starlight.Enums;
using Starlight.UI;
using Starlight.UI.Blueprints;
using Starlight.Utils;
using UnityEngine;
using UnityEngine.UI;
using SlimeCorralSpawn.SceneBuilder;
using SlimeCorralSpawn.Placement;
using SlimeCorralSpawn.Spawners;
using Tool=SlimeCorralSpawn.SceneBuilder.SceneBuilderTool;
using Object=UnityEngine.Object;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class RanchScreen
    {
        // The gameplay dock is a sibling of the modal menu on Starlight's canvas.
        // It shares the blueprints, but never requests pause or overrides the camera.
        private static bool PickWheel(RectTransform wheel,Vector2 screen,out Color result)
        {
            result=Color.white;
            if(wheel==null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(wheel,screen,null,out var local))return false;
            Vector2 d=(local-wheel.rect.center)*(2f/wheel.rect.width);
            if(d.sqrMagnitude>1f)return false;
            float h=Mathf.Atan2(d.y,d.x)/(2*Mathf.PI);
            result=Color.HSVToRGB(h<0?h+1:h,d.magnitude,1);
            return true;
        }
        internal static class BuildOverlay
        {
            private static RectTransform dock,strip,toast;
            private static TextMeshProUGUI heading,hint,message;
            private static TextMeshProUGUI dockTip;
            private static string keyboardTip;
            private static bool padHint;
            private static readonly List<(RectTransform rect,Button control)> hits=new();
            private static readonly List<(RawImage image,SceneModelInfo model)> images=new();
            private static UITheme palette;
            private static FontTheme font;
            private static int last=-10,kind=-1,revision,signature,group=1,page,width,height,actionFrame=-1;
            private static float previewAt,openedAt;
            private static int dockTop;
            private static bool wasEditing,hadGhost;
            private static int zone=-1;
            private static PlacedSceneModel target;
            private static GameObject subject;
            private static List<(int Id,string Name)> zones=new();
            private static string title,help;
            private static Action<int> choose;
            private static int activeChoice;
            private static bool IsTool=>Tool.ToolOpen&&!MapNodes.Placing&&!SpawnerPlaceTool.Active&&!SpawnerMenuUI.IsOpen;
            internal static bool Over(Vector2 p)=>Inside(dock,p) || (kind is >0 and <4 && Inside(strip,p));
            private static bool Inside(RectTransform r,Vector2 p)=>r!=null && r.gameObject.activeInHierarchy &&
                RectTransformUtility.RectangleContainsScreenPoint(r,p,null);
            private static bool session,expanded;
            private static bool CatalogOpen=>group is 1 or 3 or 5;
            private static int filterField=-1,filterPage,modelPages;
            private static float scrollAfter;
            private static int ModelTab=>BrowserMemory.State.Models is 3 or 5?BrowserMemory.State.Models:1;
            private static void StoreTab(){
                if(!session)return;
                if(group is 1 or 3 or 5 or 7){
                    var view=BrowserMemory.State.At("tool"+group);
                    view.Page=page;view.Search=search;
                    if(group!=7)BrowserMemory.State.Models=group;else view.Zone=GameSurfaces.Region;
                }
                if(group is >=1 and <=5)BrowserMemory.State.Mode=group;
            }
            private static void Leave(){
                if(!session)return;
                StoreTab();BrowserMemory.State.Save();session=false;expanded=false;
            }
            internal static void OpenModels(){Change(session?ModelTab:0);}
            internal static void EditSelection(){if(SceneSelection.HasAny && group!=0)Change(0);}
            internal static void Solids(){Change(2);}
            internal static void Prompt(string text)
            {
                if(last!=Time.frameCount && !IsTool)Show(text,"",-1);
            }
            internal static void Show(string name,string text="",int type=0,int selected=0,Action<int> action=null)
            {
                if(Event.current!=null && Event.current.type!=EventType.Repaint)return;
                last=Time.frameCount;title=name;help=text;choose=action;
                if(type!=kind||activeChoice!=selected){Drop(ref strip);kind=type;activeChoice=selected;}
            }
            private static void Drop(ref RectTransform rect)
            {
                if(rect==null)return;
                hovered=-1;
                rect.gameObject.SetActive(false);
                Object.Destroy(rect.gameObject);rect=null;
                hits.RemoveAll(h=>h.rect==null || !h.rect.gameObject.activeSelf || !h.rect.gameObject.activeInHierarchy);
            }
            internal static void Reset()
            {
                Leave();Drop(ref strip);Drop(ref dock);Drop(ref toast);hits.Clear();images.Clear();tiles.Clear();wheel=null;
                dockTip=null;keyboardTip=null;
                last=-10;kind=-1;signature=0;palette=null;target=null;subject=null;zones.Clear();wasEditing=hadGhost=false;choose=null;group=1;page=0;typing=false;
            }
            private static RectTransform Panel(Transform parent,string name,int w,int h,int x,int y,bool left=false)
            {
                var bp=new PanelUIBlueprintV01{Name="CRB."+name,Size=new(w,h),Position=new(x,y),CornerRadius=24,Color=UIColor.Primary};
                if(left){bp.Anchors=new(0,.5f,0,.5f);bp.Pivot=new(0,.5f);}
                var r=bp.Render(palette,font,parent);
                var shadow=r.gameObject.AddComponent<Shadow>();
                shadow.effectColor=new Color(.04f,.06f,.1f,.22f);
                shadow.effectDistance=new Vector2(0,-5*UIBlueprint.ScaleFactor);
                // The mod's virtual pointer and the physical mouse feed the same native click event.
                r.gameObject.AddComponent<CanvasGroup>().blocksRaycasts=false;
                return r;
            }
            private static TextMeshProUGUI Caption(RectTransform r,string value,int x,int y,int w,int h,int size,bool left=false)
            {
                var bp=Label(value,w,h,size,left,UIColor.TextGeneral);bp.Position=new(x,y);
                var t=bp.Render(palette,font,r).GetComponent<TextMeshProUGUI>();
                t.richText=false;t.enableWordWrapping=true;t.overflowMode=TextOverflowModes.Ellipsis;
                t.raycastTarget=false;return t;
            }
            private static RectTransform Key(RectTransform parent,string name,int x,int y,int w,int h,Action click,bool on=false,int size=18)
            {
                var bp=new ButtonUIBlueprintV01{Name="CRB."+name,Position=new(x,y),Size=new(w,h),CornerRadius=14,
                    ButtonColors=on?UIColorBlock.Buttons:UIColorBlock.AlternativeButtons,
                    OnClick=()=>{revision++;click();},Children=new(){Label(name,w-10,h-3,size,false,UIColor.TextButton)}};
                var r=bp.Render(palette,font,parent);
                StyleControl(r,palette,on,name);
                var b=r.GetComponent<Button>();
                hits.Add((r,b));
                return r;
            }
            private static TextMeshProUGUI toolNetwork,selectionCount;
            private static int shownCount;
            private static float statusAt;
            private static int hovered=-1;
            private static string search="";
            private static bool typing;
            internal static bool Typing=>typing && Tool.CursorUnlocked && IsTool && dock!=null;
            private static string hex="";
            private static RectTransform wheel;
            private static int zoneOffset;
            private static void ReadSearch()
            {
                if(!Typing || !Application.isFocused){typing=false;return;}
                if(group==6){
                    if(InputHelper.CtrlHeld && InputHelper.GetKeyDown(KeyCode.V)){
                        string pasted=(GUIUtility.systemCopyBuffer??"").Trim().TrimStart('#');
                        if(pasted.Length==6 && int.TryParse(pasted,System.Globalization.NumberStyles.AllowHexSpecifier,null,out int rgb)){
                            typing=false;PaintZone(false,null,rgb+1);
                        }
                        return;
                    }
                    if(InputHelper.GetKeyDown(KeyCode.Escape)||InputHelper.GetMouseButtonDown(0)){typing=false;revision++;return;}
                    var previous=hex;
                    if(InputHelper.GetKeyDown(KeyCode.Backspace)&&hex.Length>0)hex=hex[..^1];
                    foreach(char ch in "0123456789abcdef")if(hex.Length<6 && InputHelper.GetKeyDown((KeyCode)ch))hex+=ch;
                    if(hex==previous)return;
                    if(hex.Length==6){typing=false;PaintZone(false,null,1+Convert.ToInt32(hex,16));}
                    revision++;
                    return;
                }
                var old=search;
                if(InputHelper.GetKeyDown(KeyCode.Escape)||InputHelper.GetKeyDown(KeyCode.Return)||
                    InputHelper.GetMouseButtonDown(0)){typing=false;revision++;return;}
                if(InputHelper.GetKeyDown(KeyCode.Backspace)&&search.Length>0)search=search[..^1];
                if(search.Length<32){
                    if(InputHelper.GetKeyDown(KeyCode.Space))search+=" ";
                    for(int k=97;k<=122;k++)if(InputHelper.GetKeyDown((KeyCode)k))search+=(char)k;
                    for(int k=48;k<=57;k++)if(InputHelper.GetKeyDown((KeyCode)k))search+=(char)k;
                }
                if(old!=search){page=0;revision++;}
            }
            private static void Pointer()
            {
                bool clickable=kind==3 && PaintTool.Active?PaintTool.PointerFree:SpawnerPlaceTool.Active?SpawnerPlaceTool.PointerFree:Tool.CursorUnlocked || !Tool.ToolOpen;
                var p=UI.VirtualCursor.Active?UI.VirtualCursor.Position:InputHelper.GetMousePosition();
                if(clickable && group==6 && target!=null && Inside(wheel,p) && InputHelper.GetMouseButton(0)){
                    if(PickWheel(wheel,p,out Color color)){
                        int rgb=Convert.ToInt32(PaintTool.Hex(color),16);
                        if(SceneFinish.Tint(target,ZoneId)!=rgb+1)PaintZone(false,null,rgb+1);
                    }
                    return;
                }
                int at=-1;
                if(clickable && Over(p))
                    for(int i=hits.Count-1;i>=0;i--)if(Inside(hits[i].rect,p)){at=i;break;}
                if(at!=hovered){
                    if(hovered>=0 && hovered<hits.Count){
                        var old=hits[hovered].control;
                        if(old!=null)old.targetGraphic.CrossFadeColor(old.colors.normalColor,.08f,true,true);
                    }
                    hovered=at;
                    if(at>=0){
                        var b=hits[at].control;b.targetGraphic.CrossFadeColor(b.colors.highlightedColor,.08f,true,true);
                    }
                }
                if(at<0 || actionFrame==Time.frameCount || !InputHelper.GetMouseButtonDown(0))return;
                actionFrame=Time.frameCount;
                hits[at].control.onClick.Invoke();
            }
            internal static void Tick()
            {
                if(palette==null && last<Time.frameCount-1 && !Tool.ToolOpen && !Tool.NoticeActive && string.IsNullOrEmpty(UndoStack.LastToast) && MissionLog.Notice==null)return;
                if(GamepadHelper.ChatBusy)return;
                if(RanchNavigation.Active || Time.timeScale==0f || !UI.CursorGuard.InGameplay){
                    if(palette!=null)Reset();return;
                }
                bool show=last>=Time.frameCount-1;
                bool panel=IsTool;if(panel&&!session)OpenModels();else if(!panel)Leave();
                ReadSearch();
                if(panel && CatalogOpen && filterField<0 && Tool.CursorUnlocked && !typing &&
                    Application.isFocused && !MenuEUtil.isAnyPopUpOpen && modelPages>1){
                    // Bumpers rotate the ghost during placement. Never page on the same press.
                    int step=Tool.HasGhost || !GamepadHelper.Available ? 0 :
                        (GamepadHelper.Down(GamepadHelper.Btn.R1)?1:0)-(GamepadHelper.Down(GamepadHelper.Btn.L1)?1:0);
                    if(step!=0){
                        page=(page+step+modelPages)%modelPages;
                        revision++;
                    }else if(Time.unscaledTime>=scrollAfter && Inside(dock,InputHelper.GetMousePosition())){
                        float scroll=InputHelper.GetAxis("Mouse ScrollWheel");
                        if(Math.Abs(scroll)>.01f){
                            int next=Math.Clamp(page+(scroll>0?-1:1),0,modelPages-1);
                            if(next!=page){page=next;revision++;}
                            scrollAfter=Time.unscaledTime+.12f;
                        }
                    }
                }
                if(UndoStack.LastToast!=null && Time.realtimeSinceStartup-UndoStack.LastToastAt>=2.2f)UndoStack.LastToast=null;
                string note=Tool.NoticeActive?Tool.Notice:Time.realtimeSinceStartup-UndoStack.LastToastAt<2.2f?UndoStack.LastToast:MissionLog.Notice;
                if(!panel && !show && string.IsNullOrEmpty(note) && !IsTool){
                    if(palette!=null)Reset();return;
                }
                var menu=MenuEUtil.GetMenu<RanchMenu>();
                if(menu==null)return;
                var parent=menu.transform.parent;
                if(parent==null)return;
                if(palette==null || width!=Screen.width || height!=Screen.height){
                    Drop(ref dock);Drop(ref strip);Drop(ref toast);
                    width=Screen.width;height=Screen.height;
#if WORLDS_ONLY
                    palette=MenuEUtil.GetTheme(StarlightMenuTheme.Nature);
#else
                    palette=BuilderTheme();
#endif
                    font=MenuFonts.ForLanguage(StarlightMenuFont.Native.GetFontTheme());
                }
                if(panel){
                    bool editing=Tool.HasGhost || SceneSelection.HasAny;
                    var current=Tool.HasGhost?Tool.Draft:SceneSelection.Count==1?SceneBuilderManager.FindPlacedInternal(SceneSelection.Uids[0]):null;
                    var root=Tool.HasGhost?Tool.PreviewObject:current?.LinkedObject;
                    if(current!=target || root!=subject || (root!=null && zones.Count==0 && Time.frameCount%30==0)){
                        target=current;subject=root;zone=-1;zoneOffset=0;
                        zones=SceneFinish.Zones(root);revision++;
                    }
                    if(editing && (!wasEditing || Tool.HasGhost!=hadGhost) && !SceneSolidTool.Busy && group!=2 && group!=4)Change(0);
                    if(!editing && wasEditing && (group==0 || group>=6) && !Tool.DeleteMode)Change(ModelTab);
                    if(group>=6 && target==null)Change(0);
                    wasEditing=editing;hadGhost=Tool.HasGhost;
                    int state=HashCode.Combine(HashCode.Combine(revision,Tool.LookLock,group is 0 or 1 or 3 or 5?SceneModelLibrary.AggregateRevision:0,SceneFavorites.Revision),Tool.CurrentMode,Tool.CurrentToolMode,Tool.SnapEnabled,
                        group==0?Math.Min(SceneSelection.Count,2):SceneSelection.Count,Tool.IsFreeCamActive,Tool.HasGhost,HashCode.Combine(SceneSolidTool.Busy,SceneSolidTool.SelectionNegative,Tool.LiquidFilter,Tool.SelectedKey,Tool.ContinuousMode,SceneLiquids.SelectedShape));
                    if(dock==null || state!=signature){
                        if(Tool.LiquidFilter!=0 && dock==null)group=4;
                        if(dock==null)openedAt=Time.unscaledTime;
                        Drop(ref dock);dockTip=null;selectionCount=null;shownCount=SceneSelection.Count;images.Clear();tiles.Clear();hovered=-1;signature=state;
                        bool compact=group==0 && !editing;
                        dockTop=compact?142:72;
                        bool quick=group==0 && Tool.HasGhost && !expanded;
                        if(quick)dockTop=178;
                        float available=Screen.height/Math.Max(.1f,UIBlueprint.ScaleFactor);
                        int panelHeight=quick?534:CatalogOpen?984:group==0?1100:822;
                        int panelWidth=quick?432:CatalogOpen?718:526;
                        if(CatalogOpen || group==0 && !quick)dockTop=0;
                        float fit=Math.Min(quick?1f:CatalogOpen?.86f:group==0?.87f:1f,Math.Min((available-32)/panelHeight,Screen.width*.43f/(panelWidth*UIBlueprint.ScaleFactor)));
                        fit=Math.Max(.45f,fit);
                        dockTop=(int)Math.Min(dockTop,Math.Max(0,(available-panelHeight*fit)*.5f-16));
                        dock=Panel(parent,"SceneTool",panelWidth,panelHeight,18,dockTop,true);
                        dock.localScale=dock.localScale*fit;
                        if(quick)PlacementCard();else BuildDockPanel();
                    }
                    float progress=Mathf.Clamp01((Time.unscaledTime-openedAt)/.16f);
                    if(progress<1 || dock.anchoredPosition.x<18*UIBlueprint.ScaleFactor)
                        dock.anchoredPosition=new Vector2(18-32*Mathf.Pow(1-progress,3),dockTop)*UIBlueprint.ScaleFactor;
                    if(selectionCount && shownCount!=SceneSelection.Count){
                        shownCount=SceneSelection.Count;
                        selectionCount.text=Loc.T("solid_selection")+"  "+shownCount;
                    }
                    if(toolNetwork!=null && Time.unscaledTime>statusAt){
                        statusAt=Time.unscaledTime+.25f;
                        var networkText=SaveData.RanchNetwork.Status(Spanish);
                        if(toolNetwork.text!=networkText)toolNetwork.text=networkText;
                    }
                    if(dockTip && padHint!=UI.VirtualCursor.Active)UpdateDockTip();
                    if(group==7)tiles.Tick();
                    if(images.Count>0 && Time.unscaledTime>previewAt){
                        previewAt=Time.unscaledTime+.12f;
                        for(int i=images.Count-1;i>=0;i--){
                            var (im,m)=images[i];var tex=group==3?SceneThumbnailRenderer.Favorite(m):SceneThumbnailRenderer.Get(m);
                            if(tex!=null){im.texture=tex;im.color=Color.white;images.RemoveAt(i);}
                            else if(SceneThumbnailRenderer.Unavailable(m))images.RemoveAt(i);
                        }
                    }
                }else if(dock!=null){Drop(ref dock);images.Clear();}
                if(show){
                    if(strip==null)BuildStrip(parent);
                    if(heading.text!=title)heading.text=title;
                    if(hint.text!=help)hint.text=help;
                }else if(strip!=null){Drop(ref strip);kind=-1;}
                if(!string.IsNullOrEmpty(note)){
                    if(toast==null){toast=Panel(parent,"Notice",712,68,0,379);message=Caption(toast,"",0,0,669,61,19);}
                    message.richText=false;
                    if(message.text!=note)message.text=note;
                }else Drop(ref toast);
                if(hits.Count>0 && Application.isFocused)Pointer();
            }
            private static void BuildStrip(Transform parent)
            {
                int w=Math.Min(884,(int)(1080f*width/height)-40);
                if(kind<0)w=Math.Min(w,484);
                int h=kind>0?190:kind<0?64:120;
                strip=Panel(parent,"Placement",w,h,0,-328+h/2);
                heading=Caption(strip,"",0,h/2-30,w-50,46,21);heading.color=palette.TextCategoryColor;
                hint=Caption(strip,"",0,h/2-81,w-44,55,17);if(kind<0)hint.gameObject.SetActive(false);
                if(kind<=0)return;
                bool mats=kind==1;
                var labels=kind==2?new[]{Loc.T("spw_gz_move"),Loc.T("spw_gz_rot"),T("Cursor","Cursor")}:
                           new[]{T("Color","Color"),Loc.T("paint_texture"),T("Salir","Exit")};
                int n=mats?PaintTool.QuickMats.Length:labels.Length;
                int step=Math.Min((w-28)/n,mats?65:248);
                for(int i=0;i<n;i++){
                    int j=i;
                    var r=Key(strip,mats?"":labels[i],(2*i-n+1)*step/2,-61,step-7,48,()=>choose?.Invoke(j),i==activeChoice);
                    if(mats)new PanelUIBlueprintV01{Name="Swatch",Size=new(step-21,33),CornerRadius=9,
                        CustomColor=Themes.UICards.Swatch(PaintTool.QuickMats[j].ToString())}.Render(palette,font,r);
                }
            }
            private static void UpdateDockTip(){
                padHint=UI.VirtualCursor.Active;
                var tip=keyboardTip;
                if(padHint && group<6){
                    var p=PadLabels(GamepadHelper.Layout);
                    if(Tool.HasGhost)tip=p.south+T("  Colocar","  Place")+"    ·    "+p.left+" / "+p.right+T("  Girar","  Rotate")+"    ·    "+p.east+T("  Cancelar","  Cancel");
                    else if(CatalogOpen && filterField<0)tip=p.south+T("  Elegir","  Select")+"    ·    "+p.left+" / "+p.right+T("  Páginas","  Pages");
                }
                dockTip.text=tip;
            }
            private static void Change(int next)
            {
                if(Tool.LiquidFilter!=0 && next!=4)Tool.SetToolMode(ToolMode.Placement);
                StoreTab();session=true;typing=false;filterField=-1;
                if(next is 1 or 3 or 5)expanded=false;
                group=next;
                var v=BrowserMemory.State.At("tool"+next);
                page=v.Page;search=v.Search;if(next==7)GameSurfaces.Restore(v.Zone);
                StoreTab();
                revision++;
            }
            private static void Art(RectTransform parent,int id,int x,int y,int size)
            {
#if !WORLDS_ONLY
                new TextureUIBlueprintV01{Name="CRB.Art",Size=new(size,size),Position=new(x,y),
                    Texture=Badge(id,palette),CustomColor=Color.white}.Render(palette,font,parent);
#endif
            }
            private static void Accent(RectTransform parent,int x,int y,int w,int h,int radius,Color color)=>
                new PanelUIBlueprintV01{Name="CRB.Accent",Size=new(w,h),Position=new(x,y),
                    CornerRadius=radius,CustomColor=color}.Render(palette,font,parent);
            private static (int group,int rev,int fav,int count,string query,string zone,string family,string category) cachedQuery;
            private static IReadOnlyList<SceneModelInfo> cachedList;
            internal static void ForgetResults(){cachedList=null;}
            private static void Grid()
            {
                const string all=SceneModelLibrary.AllCategories;
                var view=BrowserMemory.State.At("tool"+group);
                var regions=SceneModelLibrary.GetZones();
                string region=regions.Contains(view.Zone)?view.Zone:SceneModelLibrary.AllZones;
                var families=SceneModelLibrary.GetGroups(region);
                string family=families.Contains(view.Group)?view.Group:all;
                var categories=SceneModelLibrary.CategoriesIn(region,family,Array.Empty<string>());
                string type=categories.Contains(view.Category)?view.Category:all;
                void Select(int field,string value){
                    if(field==0){view.Zone=value;view.Group=null;}
                    if(field==1)view.Group=value;
                    view.Category=field==2?value:null;page=0;filterField=-1;
                }
                void Clear(){Select(0,SceneModelLibrary.AllZones);search="";typing=false;}
                bool natural=type==ConsumableCatalog.NaturalCategory;
                void OpenNatural(){
                    NaturalNodes.Discover();
                    Change(1);var dest=BrowserMemory.State.At("tool1");page=0;search="";
                    dest.Zone=ConsumableCatalog.MenuZoneId;dest.Group="Vegetacion";dest.Category=ConsumableCatalog.NaturalCategory;
                }
                Key(dock,typing?search+" |":search.Length==0?T("Buscar modelos","Find models"):search,-77,307,510,48,()=>{typing=true;filterField=-1;},typing,18);
                Key(dock,T("Limpiar","Reset"),260,307,144,48,Clear,false,17);
                Key(dock,T("Todos","All"),-265,249,135,45,()=>{
                    Change(1);
                    var dest=BrowserMemory.State.At("tool1");
                    if(dest.Category==ConsumableCatalog.NaturalCategory){
                        dest.Zone=SceneModelLibrary.AllZones;dest.Category=dest.Group=null;page=0;search="";
                    }
                },group==1&&!natural,16);
                Key(dock,T("Recientes","Recent"),-117,249,141,45,()=>Change(5),group==5,16);
                Key(dock,T("Favoritos","Favorites"),36,249,145,45,()=>Change(3),group==3,16);
                Key(dock,T("Recursos naturales","Natural resources"),226,249,212,45,OpenNatural,natural,16);
                string[] fields={T("Zona","Zone"),T("Grupo","Group"),T("Tipo","Type")};
                string Name(int field,string key)=>field==0?SceneModelLibrary.PrettyZone(key):
                    field==1?UI.PlotsMenuUI.ScbGroupDisplay(key):UI.PlotsMenuUI.ScbCatDisplay(key);
                void Selector(int k,string value){
                    int x=(k-1)*225;
                    Caption(dock,fields[k],x,207,209,24,15,true).color=palette.TextCategoryColor;
                    var options=k==0?regions:k==1?families:categories;
                    void Cycle(int d){
                        if(options.Count!=0)Select(k,options[(Math.Max(0,options.IndexOf(value))+d+options.Count)%options.Count]);
                    }
                    Key(dock,"<",x-90,168,32,52,()=>Cycle(-1));
                    Key(dock,">",x+90,168,32,52,()=>Cycle(1));
                    var cell=Key(dock,"",x,168,139,52,()=>{filterField=filterField==k?-1:k;filterPage=0;},filterField==k);
                    Caption(cell,Name(k,value),-6,0,119,49,15);
                    Caption(cell,filterField==k?"–":"+",58,0,18,38,18);
                }
                Selector(0,region);Selector(1,family);Selector(2,type);
                void Pager(int current,int pages,int count,Action<int> go){
                    int row=-336;
                    Key(dock,"<",-198,row,68,43,()=>go((current+pages-1)%pages));
                    Key(dock,">",198,row,68,43,()=>go((current+1)%pages));
                    if(pages>10){
                        Key(dock,"-10",-292,row,77,43,()=>go(Math.Max(0,current-10)),false,16);
                        Key(dock,"+10",292,row,77,43,()=>go(Math.Min(pages-1,current+10)),false,16);
                    }
                    Caption(dock,$"{current+1} / {pages}    ·    {count}",0,row,311,41,18);
                }
                if(filterField>=0){
                    var options=new List<string>(filterField==0?regions:filterField==1?families:categories);
                    if(filterField==2 && !options.Contains(all))options.Insert(0,all);
                    int pages=Math.Max(1,(options.Count+11)/12);
                    filterPage=Math.Min(filterPage,pages-1);
                    for(int j=0;j<12 && filterPage*12+j<options.Count;j++){
                        string option=options[filterPage*12+j];
                        Key(dock,Name(filterField,option),j%2==0?-169:169,90-73*(j/2),327,61,
                            ()=>Select(filterField,option),option==(filterField==0?region:filterField==1?family:type),17);
                    }
                    Pager(filterPage,pages,options.Count,p=>filterPage=p);return;
                }
                IReadOnlyList<SceneModelInfo> list=group==3?SceneFavorites.View():group==5?SceneToolGUI.Recent:SceneModelLibrary.GetModels(region,type);
                var q=search.Trim();
                var tag=(group,SceneModelLibrary.AggregateRevision,SceneFavorites.Revision,list.Count,q,region,family,type);
                if(group!=5&&cachedList!=null&&cachedQuery==tag)list=cachedList;
                else if(q.Length!=0||family!=all||group!=1){
                    var matches=new List<SceneModelInfo>();
                    foreach(var item in list){
                        if(item==null||region!=SceneModelLibrary.AllZones && SceneModelLibrary.MenuOwner(item)!=region ||
                            family!=all && SceneModelLibrary.GroupOf(item.Category)!=family || type!=all && item.Category!=type)continue;
                        if(q.Length==0||item.DisplayName.Contains(q,StringComparison.OrdinalIgnoreCase)||
                           item.Key.Contains(q,StringComparison.OrdinalIgnoreCase))matches.Add(item);
                    }
                    list=matches;cachedQuery=tag;cachedList=matches;
                }
                modelPages=Math.Max(1,(list.Count+5)/6);
                if(list.Count==0){
                    Art(dock,0,0,6,103);
                    Caption(dock,T("Sin resultados con estos filtros","No matches for these filters"),0,-86,571,53,19);
                    Key(dock,T("Ver todos","View all"),0,-157,310,50,()=>{Change(1);var dest=BrowserMemory.State.At("tool1");dest.Zone=SceneModelLibrary.AllZones;dest.Category=dest.Group=null;page=0;search="";},true);return;
                }
                page=Math.Clamp(page,0,modelPages-1);
                for(int i=0;i<6 && page*6+i<list.Count;i++){
                    var model=list[page*6+i];if(model==null)continue;
                    int x=(i%3)*224-224,y=20-i/3*217;
                    var card=Key(dock,"",x,y,208,199,()=>{Tool.Start(model,group==3);Change(0);});
#if WORLDS_ONLY
                    Caption(card,model.DisplayName,0,-63,192,54,17);
#else
                    Caption(card,FriendlyName(ModelLabels.Get(model)),0,-63,192,54,17);
#endif
                    var im=new TextureUIBlueprintV01{Name="Thumbnail",Size=new(119,119),Position=new(-5,29),
                        Texture=Texture2D.whiteTexture,CustomColor=Color.clear}.Render(palette,font,card).GetComponent<RawImage>();
                    im.raycastTarget=false;images.Add((im,model));
                    bool fav=SceneFavorites.Is(model);
                    Key(dock,fav?"-":"+",x+78,y+73,40,40,()=>SceneFavorites.Toggle(model),fav,20);
                }
                Pager(page,modelPages,list.Count,p=>page=p);
            }
            private static void SaveLook()
            {
                if(target==null)return;
                try{
                    if(!SceneFavorites.Remember(target)){Tool.SetNotice(T("Modelo fuera del catálogo","Model unavailable"));return;}
                    Tool.SetNotice(T("Acabado guardado en Favoritos","Appearance saved to Favorites"));
                }catch(Exception e){ModEntry.LogErrorOnce("SaveLook",e);Tool.SetNotice(T("Error al guardar","Could not save"));}
            }
            private static int ZoneId=>zone<0?-1:zones[zone].Id;
            private static void PaintZone(bool texture,string source,int tint)
            {
                if(target==null)return;
                if(target==Tool.Draft){
                    SceneFinish.Paint(target,ZoneId,texture,source,tint);
                    Tool.UpdateDraft();
                }else if(!SaveData.RanchNetwork.ReadOnly)SceneFinish.PaintPlaced(target,ZoneId,texture,source,tint);
                revision++;
            }
            private static readonly int[] Swatches={0xffffff,0xffd692,0xff8a64,0xe64364,0xa46adb,0x575099,
                0x172332,0x586b77,0x36a7eb,0x45e5e2,0x55c978,0xcada48};
            private static readonly GameSurfaces.Tiles tiles=new();
            private static void AppearanceDock()
            {
                if(target==null)return;
                int count=zones.Count;
                int per=6;
                zoneOffset=Math.Clamp(zoneOffset,0,count==0?0:(count-1)/per*per);
                Key(dock,T("Todo","All"),-194,220,83,45,()=>zone=-1,zone<0,16);
                for(int i=0;i<per && zoneOffset+i<count;i++){
                    int pick=zoneOffset+i;
                    Key(dock,(pick+1).ToString(),-120+i*56,220,49,45,()=>zone=pick,pick==zone,17);
                }
                if(count>per)Key(dock,">",215,220,40,45,()=>zoneOffset=zoneOffset+per>=count?0:zoneOffset+per);
                string area=subject==null?T("Cargando zonas...","Loading zones..."):zone<0?
                    T("Modelo completo","Entire model")+"  ·  "+count+T(" zonas"," zones"):
                    T("Zona ","Part ")+(zone+1)+"  ·  "+zones[zone].Name;
                Caption(dock,area,0,173,470,38,16).color=palette.TextCategoryColor;
                Key(dock,"Color",-120,126,231,44,()=>Change(6),group==6);
                Key(dock,T("Texturas","Textures"),120,126,231,44,()=>Change(7),group==7);
                if(group==7){
                    void Region(int d){GameSurfaces.Change(d);page=0;}
                    Key(dock,"<",-209,78,50,38,()=>Region(-1));
                    Key(dock,">",209,78,50,38,()=>Region(1));
                    Key(dock,GameSurfaces.Title+"   +",0,78,353,36,()=>{filterField=filterField==3?-1:3;filterPage=0;},filterField==3,16);
                    if(filterField==3){
                        var options=GameSurfaces.Regions;
                        int pages=Math.Max(1,(options.Count+7)/8);
                        for(int i=0;i<8 && filterPage*8+i<options.Count;i++){
                            var k=options[filterPage*8+i];
                            Key(dock,GameSurfaces.RegionLabel(k),i%2==0?-119:119,29-i/2*47,230,42,()=>{
                                GameSurfaces.Restore(k);page=0;filterField=-1;
                            },GameSurfaces.Region==k,15);
                        }
                        Key(dock,"<",-191,-178,85,43,()=>filterPage=(filterPage+pages-1)%pages);
                        Caption(dock,$"{filterPage+1} / {pages}",0,-178,221,42,18);
                        Key(dock,">",191,-178,85,43,()=>filterPage=(filterPage+1)%pages);
                        return;
                    }
                    if(!GameSurfaces.More)page=Math.Min(page,Math.Max(0,(GameSurfaces.Count-1)/8));
                    tiles.First=page*8;
                    for(int i=0;i<8;i++){
                        int index=page*8+i;
                        int x=-177+i%4*118,y=5-i/4*102;
                        var card=Key(dock,"",x,y,109,96,()=>{
                            var sample=GameSurfaces.Get(index);
                            if(sample!=null)PaintZone(true,sample.Source,0);
                        });
                        var image=new TextureUIBlueprintV01{Name="Material",Texture=Texture2D.whiteTexture,
                            CustomColor=Color.clear,Size=new(67,67),Position=new(0,10)}
                            .Render(palette,font,card).GetComponent<RawImage>();
                        tiles.Add(index,image,Caption(card,"...",0,-35,102,22,13));
                    }
                    Key(dock,"<",-191,-178,85,43,()=>page=Math.Max(0,page-1));
                    tiles.Counter=Caption(dock,"...",0,-178,221,42,18);
                    Key(dock,">",191,-178,85,43,()=>{if(GameSurfaces.Count>(page+1)*8)page++;});
                }else{
                    int tint=SceneFinish.Tint(target,ZoneId);
                    int rgb=tint==0?0xffffff:tint-1;
                    var image=new TextureUIBlueprintV01{Name="HSV",Texture=PaintTool.Wheel,CustomColor=Color.white,
                        Size=new(203,203),Position=new(-122,-11)}.Render(palette,font,dock);
                    wheel=image;
                    Accent(dock,118,62,213,57,13,SlimeLibrary.ColorOf(rgb));
                    Key(dock,typing?"#"+hex+" |":"#"+rgb.ToString("X6"),118,-11,214,55,()=>{typing=true;hex="";},typing,22);
                    Caption(dock,T("Clic para escribir HEX","Click to type HEX"),118,-57,226,29,14);
                    void Bright(float delta){
                        Color.RGBToHSV(SlimeLibrary.ColorOf(rgb),out float h,out float s,out float v);
                        var c=Color.HSVToRGB(h,s,Mathf.Clamp01(v+delta));
                        PaintZone(false,null,Convert.ToInt32(PaintTool.Hex(c),16)+1);
                    }
                    Key(dock,"-",48,-99,52,39,()=>Bright(-.05f));
                    Caption(dock,T("Brillo","Value"),118,-99,87,39,15);
                    Key(dock,"+",189,-99,52,39,()=>Bright(.05f));
                    for(int j=0;j<Swatches.Length;j++){
                        int color=Swatches[j];
                        var swatch=Key(dock,"",j*40-220,-172,36,47,()=>PaintZone(false,null,color+1),tint==color+1);
                        Accent(swatch,0,0,28,36,7,SlimeLibrary.ColorOf(color));
                    }
                }
                Key(dock,T("Original","Original"),-158,-237,151,49,()=>PaintZone(group==7,null,0),false,16);
                Key(dock,T("Guardar en favoritos","Save to favorites"),79,-237,312,49,SaveLook,true,17);
            }
            internal static Rect DockBounds{
                get{
                    if(dock==null || !dock.gameObject.activeInHierarchy)return default;
                    var p=dock.position;var s=dock.lossyScale;var rect=dock.rect;
                    return new Rect(p.x-4,Screen.height-p.y-rect.height*s.y*.5f-4,rect.width*s.x+8,rect.height*s.y+8);
                }
            }
            private static void ItemHeader(int y,int width){
                var model=target==null?null:SceneModelLibrary.FindModel(target.Zone,target.Key);
                string name=(model?.DisplayName??target?.Key??Tool.SelectedKey??"").Replace("LF_","").Replace("_"," ").Trim();
                int x=40;
                Accent(dock,0,y,width,84,18,Color.Lerp(palette.PrimaryColor,palette.TextCategoryColor,.09f));
                var img=new TextureUIBlueprintV01{Name="Selected",Size=new(73,73),Position=new(44-width/2,y),
                    Texture=Texture2D.whiteTexture,CustomColor=Color.clear}.Render(palette,font,dock).GetComponent<RawImage>();
                img.raycastTarget=false;
                if(model!=null)images.Add((img,model));
                Caption(dock,Tool.HasGhost?T("Colocar modelo","Place model"):T("Selección","Selection"),x,y+22,width-110,23,14,true).color=palette.TextCategoryColor;
                Caption(dock,name,x,y-10,width-110,46,name.Length>24?16:19,true);
            }
            private static void PlacementCard(){
                Key(dock,T("<   Modelos","<   Models"),-121,224,141,46,()=>Change(ModelTab),false,16);
                Key(dock,T("Ampliar","Expand"),39,224,154,46,()=>expanded=true,false,16);
                Key(dock,"X",166,224,50,46,Tool.CloseEditor);
                ItemHeader(145,388);
                void Mode(int n,string name,Tool.Mode m){
                    bool active=Tool.CurrentMode==m;
                    int x=(2*n-5)*49;
                    var k=Key(dock,"",x,45,89,80,()=>Tool.SetGizmoMode(m),active);
                    Accent(k,0,14,35,30,10,active?palette.TextCategoryColor:palette.PrimaryColor);
                    Caption(k,n.ToString(),0,14,34,29,17).color=active?palette.PrimaryColor:palette.TextCategoryColor;
                    Caption(k,name,0,-19,86,25,15);
                }
                Mode(1,T("Mover","Move"),Tool.Mode.Move);Mode(2,T("Girar","Rotate"),Tool.Mode.Rotate);
                Mode(3,T("Libre","Free"),Tool.Mode.Free);Mode(4,T("Escala","Scale"),Tool.Mode.Scale);
                Key(dock,Loc.T("st_snap"),-98,-31,186,45,Tool.ToggleSnap,Tool.SnapEnabled,16);
                Key(dock,Loc.T("st_continuous"),98,-31,186,45,Tool.ToggleContinuousMode,Tool.ContinuousMode,16);
                Caption(dock,T("Acabado","Appearance"),-121,-79,139,29,16,true).color=palette.TextCategoryColor;
                Caption(dock,zones.Count+T(zones.Count==1?" zona":" zonas",zones.Count==1?" part":" parts"),120,-79,134,29,15);
                Key(dock,"Color",-98,-118,186,43,()=>Change(6),false,16);
                Key(dock,T("Texturas","Textures"),98,-118,186,43,()=>Change(7),false,16);
                Key(dock,T("+   Guardar en favoritos","+   Save to favorites"),0,-175,382,47,SaveLook,true,17);
                Caption(dock,Tool.CurrentMode==Tool.Mode.Free?T("Clic  colocar     Q/Z  girar     Esc  cancelar","Click  place     Q/Z  rotate     Esc  cancel"):
                    T("Enter  colocar     3  libre     Esc  cancelar","Enter  place     3  free     Esc  cancel"),0,-218,404,26,14);
                Caption(dock,Tool.IsFreeCamActive?T("WASD volar · Mirá para subir o bajar · F salir","WASD fly · Look up or down · F exit"):
                    T("F  cámara     R  mirar     Ctrl Z/Y  historial","F  camera     R  look     Ctrl Z/Y  history"),0,-241,400,23,13).color=palette.TextCategoryColor;
            }
            private static int shelfPage;
            private static void ModelShelf(bool compact){
                var view=BrowserMemory.State.At("tool1");
                var regions=SceneModelLibrary.GetZones();
                var region=regions.Contains(view.Zone)?view.Zone:SceneModelLibrary.AllZones;
                int start=compact?5:-154;
                void Zone(int step){
                    if(regions.Count==0)return;
                    view.Zone=regions[(Math.Max(0,regions.IndexOf(region))+step+regions.Count)%regions.Count];
                    view.Category=view.Group=null;view.Search="";view.Page=shelfPage=0;revision++;
                }
                Accent(dock,0,start+35,467,2,1,palette.TextCategoryColor);
                Key(dock,"<",-209,start,50,46,()=>Zone(-1));
                Key(dock,">",209,start,50,46,()=>Zone(1));
                Key(dock,SceneModelLibrary.PrettyZone(region),0,start,352,46,()=>{Change(1);filterField=0;filterPage=0;},false,18);
                var list=SceneModelLibrary.GetModels(region,SceneModelLibrary.AllCategories);
                int per=compact?6:3;
                int pages=Math.Max(1,(list.Count+per-1)/per);
                shelfPage=Math.Clamp(shelfPage,0,pages-1);
                if(list.Count==0)Caption(dock,T("Buscando modelos…","Looking for models…"),0,start-84,435,55,18);
                for(int i=0;i<per && shelfPage*per+i<list.Count;i++){
                    var item=list[shelfPage*per+i];
                    if(item==null)continue;
                    int y=start-(compact?107:94)-(i/3)*145;
                    var card=Key(dock,"",(i%3-1)*160,y,151,compact?136:116,()=>{Tool.Start(item,false);Change(0);});
                    int size=compact?82:68;
                    var thumb=new TextureUIBlueprintV01{Name="Shelf",Size=new(size,size),Position=new(0,20),
                        Texture=Texture2D.whiteTexture,CustomColor=Color.clear}.Render(palette,font,card).GetComponent<RawImage>();
                    thumb.raycastTarget=false;images.Add((thumb,item));
                    Caption(card,ModelLabels.Get(item),0,compact?-40:-34,141,42,14);
                }
                int row=compact?-354:-346;
                Key(dock,"<",-208,row,54,43,()=>shelfPage=(shelfPage+pages-1)%pages);
                Key(dock,">",208,row,54,43,()=>shelfPage=(shelfPage+1)%pages);
                Key(dock,T("Modelos","Models")+"   "+(shelfPage+1)+" / "+pages,0,row,348,43,()=>{
                    Change(1);view.Category=view.Group=null;search="";page=shelfPage*per/6;
                },true,17);
            }
            private static void BuildDockPanel()
            {
                bool compact=group==0 && !Tool.HasGhost && !SceneSelection.HasAny;
                int top=CatalogOpen?482:group==0?539:400;
                void Wide(string label,int y,Action act,bool on=false)=>Key(dock,label,0,y,468,46,act,on);
                void Pair(string label,int side,int y,Action act,bool on=false)=>Key(dock,label,side*120,y,230,47,act,on,18);
                void Tab(string label,int side,int target,bool selected)
                {
                    var tab=Key(dock,label,side*(CatalogOpen?225:161),top-112,CatalogOpen?215:150,49,()=>Change(target==1?ModelTab:target),selected,18);
                    if(selected)Accent(tab,0,-19,54,4,2,palette.TextCategoryColor);
                }
                Art(dock,4,CatalogOpen?-294:-202,top-43,62);
                bool online=Starlight.Networking.Multiplayer.IsActive;
                Caption(dock,T("Editar escena","Edit scene"),-5,top-(online?29:43),305,online?36:56,online?24:27,true);
                if(online)toolNetwork=Caption(dock,SaveData.RanchNetwork.Status(Spanish),-5,top-60,303,27,15,true);
                else toolNetwork=null;
                Key(dock,"X",CatalogOpen?304:209,top-43,51,49,Tool.CloseEditor);
                Tab(T("Editar","Edit"),-1,0,group==0||group>=6);
                Tab(T("Modelos","Models"),0,1,group==1||group==3||group==5);
                Tab(T("Formas","Shapes"),1,2,group==2||group==4);
                int editStart=dock.childCount;
                if(compact){
                    var browse=Key(dock,"",0,102,466,95,()=>Change(ModelTab),true);
                    Art(browse,0,-122,1,86);
                    Caption(browse,T("Catálogo","Catalog"),21,14,179,34,23,true);
                    Caption(browse,T("Colocar modelos","Place models"),23,-15,185,27,15,true);
                    Caption(browse,">",145,0,32,48,25);
                    void Card(int id,int side,int y,string name,Action act,bool on=false)
                    {
                        var card=Key(dock,"",side*120,y,230,84,act,on);
                        Art(card,id,0,13,46);
                        Caption(card,name,0,-23,160,29,15);
                        if(on)Accent(card,0,-38,74,4,2,new Color(.95f,.39f,.35f,1f));
                    }
                    Card(11,-1,2,T("Agua y lava","Water & lava"),()=>Change(4));
                    Card(3,1,2,Loc.T("zone_solids"),()=>Change(2));
                    Card(13,-1,-92,T("Generadores","Spawners"),()=>RequestGroup(null));
                    Card(12,1,-92,Tool.DeleteMode?T("Terminar","Stop deleting"):T("Borrar","Delete"),Tool.ToggleDeleteMode,Tool.DeleteMode);
                    Caption(dock,Tool.DeleteMode?T("Clic en una pieza para borrarla","Click a piece to delete"):
                        T("Arrastrá para seleccionar  ·  Ctrl para sumar","Drag to select  ·  Ctrl to add"),0,-155,461,35,16).color=palette.TextCategoryColor;
                }
                else if(group==0){
                    if(target!=null)ItemHeader(213,470);else selectionCount=Caption(dock,target?.Key??(SceneSelection.Count>0?Loc.T("solid_selection")+"  "+SceneSelection.Count:Tool.SelectedKey),0,215,451,48,21);
                    void Mode(int n,string label,int x,Tool.Mode mode){
                        bool active=Tool.CurrentMode==mode;
                        var tile=Key(dock,"",x,125,109,78,()=>Tool.SetGizmoMode(mode),active);
                        Accent(tile,0,16,38,34,10,Color.Lerp(palette.PrimaryColor,palette.TextCategoryColor,.12f));
                        Caption(tile,n.ToString(),0,16,42,35,20);
                        Caption(tile,label,0,-20,104,34,16);
                    }
                    Mode(1,T("Mover","Move"),-180,Tool.Mode.Move);
                    Mode(2,T("Girar","Rotate"),-60,Tool.Mode.Rotate);
                    Mode(3,T("Libre","Free"),60,Tool.Mode.Free);
                    Mode(4,T("Escala","Scale"),180,Tool.Mode.Scale);
                    Pair(Loc.T("st_snap"),-1,50,Tool.ToggleSnap,Tool.SnapEnabled);
                    Pair(Loc.T("st_continuous"),1,50,Tool.ToggleContinuousMode,Tool.ContinuousMode);
                    if(target!=null){
                        Caption(dock,T("Acabado","Appearance"),-120,-12,228,38,19,true).color=palette.TextCategoryColor;
                        Caption(dock,zones.Count+" "+T("zonas","zones"),142,-12,168,38,16);
                        Pair(T("Color","Color"),-1,-64,()=>Change(6),true);
                        Pair(T("Texturas","Textures"),1,-64,()=>Change(7),true);
                        if(Tool.HasGhost)Wide(T("Guardar en favoritos","Save to favorites"),-124,SaveLook);
                        else{
                            Pair(T("Favoritos","Favorites"),-1,-124,SaveLook);
#if !WORLDS_ONLY
                            Pair(T("Tono  ·  Ctrl U","Hue  ·  Ctrl U"),1,-124,OpenTone,true);
#endif
                        }
                    }
#if !WORLDS_ONLY
                    else if(SceneSelection.Count>1){
                        Pair(T("Color","Color"),-1,-64,()=>Finish(false));
                        Pair(T("Texturas","Textures"),1,-64,()=>Finish(true));
                        Wide(T("Tono y saturación   ·   Ctrl U","Hue and saturation   ·   Ctrl U"),-124,OpenTone,true);
                    }
#endif
                    if(SceneSelection.HasAny){
                        Pair(T("Duplicar","Duplicate"),-1,-188,Tool.DuplicateNow);
                        Pair(Loc.T("st_delete"),1,-188,Tool.ToggleDeleteMode,Tool.DeleteMode);
                        Wide(T("Soltar selección","Deselect"),-244,SceneSelection.Clear);
                    }else{
                        Pair(T("< Modelos","< Models"),-1,-195,()=>Change(ModelTab));
                        Pair(T("Compactar","Compact"),1,-195,()=>expanded=false,true);
                    }
                }
                else if(group>=6)AppearanceDock();
                else if(group==2){
                    Pair(Loc.T("zone_solids"),-1,166,()=>Change(2),true);
                    Pair(T("Agua y lava","Water & lava"),1,166,()=>Change(4));
                    Wide(Loc.T("st_subtract_box"),107,()=>SceneSolidTool.PlaceShape(0));
                    Wide(Loc.T("st_subtract_cyl"),54,()=>SceneSolidTool.PlaceShape(1));
                    Pair(Loc.T("solid_sphere"),-1,1,()=>SceneSolidTool.PlaceShape(2));
                    Pair(T("Base de gadgets","Gadget pad"),1,1,()=>SceneSolidTool.PlaceShape(3));
                    Wide(Loc.T("solid_negative"),-57,SceneSolidTool.ToggleNegative,SceneSolidTool.SelectionNegative);
                    Wide(Loc.T(SceneSolidTool.Busy?"solid_work":"solid_apply"),-110,SceneSolidTool.Begin,true);
                    Caption(dock,Loc.T("solid_selection")+"  "+SceneSelection.Count+" / "+SceneSolidTool.NegativeCount,0,-167,342,52,17);
                }
                else if(group==4){
                    Pair(Loc.T("zone_solids"),-1,166,()=>Change(2));
                    Pair(T("Agua y lava","Water & lava"),1,166,()=>Change(4),true);
                    Wide(SceneLiquids.ShapeName(SceneLiquids.SelectedShape)+"    >",107,()=>SceneLiquids.SelectedShape=(SceneLiquids.Shape)(((int)SceneLiquids.SelectedShape+1)%4));
                    Wide(Loc.T("scb_water"),54,()=>SceneLiquids.Select(false),true);
                    Wide(Loc.T("scb_lava"),1,()=>SceneLiquids.Select(true));
                    Wide(T("Quitar agua","Remove water"),-57,()=>Tool.RemoveLiquid(false),Tool.LiquidFilter==1);
                    Wide(T("Quitar lava","Remove lava"),-110,()=>Tool.RemoveLiquid(true),Tool.LiquidFilter==2);
                    Caption(dock,Tool.LiquidFilter==0?T("Elegí la forma antes de colocar.","Choose a shape before placing."):
                        T("Hacé clic en el líquido para quitarlo.","Click a placed liquid to remove it."),0,-168,342,60,16);
                }
                else{
                    Grid();
                }
                if(group==0){
                    for(int i=editStart;i<dock.childCount;i++){
                        var rect=dock.GetChild(i).GetComponent<RectTransform>();
                        if(rect)rect.anchoredPosition+=Vector2.up*((compact?215:139)*UIBlueprint.ScaleFactor);
                    }
                    ModelShelf(compact);
                }
                int footer=CatalogOpen?-406:group==0?-433:-315;
                string tip=group>=6?T("Elegí zona arriba   ·   Editar para volver","Select a zone above   ·   Edit to return"):
                    Tool.LookLock?T("R   Volver al panel","R   Return to panel"):
                    Tool.HasGhost?Tool.CurrentMode==Tool.Mode.Free?
                        T("Clic colocar   ·   Q/Z girar   ·   Esc cancelar","Click place   ·   Q/Z rotate   ·   Esc cancel"):
                        T("Enter colocar   ·   3 libre   ·   Esc cancelar","Enter place   ·   3 free   ·   Esc cancel"):
                    Tool.DeleteMode?T("Clic borrar   ·   E terminar","Click delete   ·   E finish"):
                    T("Arrastrar  ·  Seleccionar      Ctrl U  ·  Tono","Drag  ·  Select      Ctrl U  ·  Hue");
                keyboardTip=tip;
                dockTip=Caption(dock,tip,0,footer-(CatalogOpen?57:58),479,29,16);
                dockTip.color=palette.TextCategoryColor;
                UpdateDockTip();
                if(!CatalogOpen)Caption(dock,group>=6?T("Los cambios se aplican al instante","Changes apply immediately"):Tool.IsFreeCamActive?T("WASD volar · Mirá hacia arriba o abajo","WASD fly · Look up or down"):
                    T("Mantener clic derecho para mirar","Hold right click to look"),0,footer-82,479,25,15);

                void Shortcut(int x,string label,string key,Action action,bool active=false)
                {
                    var button=Key(dock,"",CatalogOpen?x*7/5:x,footer,CatalogOpen?157:108,73,action,active);
                    Accent(button,0,12,61,28,9,Color.Lerp(palette.PrimaryColor,palette.TextCategoryColor,.13f));
                    Caption(button,key,0,12,65,27,14);
                    Caption(button,label,0,-17,104,28,15);
                }
                Shortcut(-180,T("Cámara","Camera"),"F",Tool.ToggleFreeCam,Tool.IsFreeCamActive);
                Shortcut(-60,!Tool.LookLock?T("Mirar","Look"):T("Panel","Panel"),"R",Tool.ToggleCursorUnlock);
                Shortcut(60,T("Deshacer","Undo"),"Ctrl Z",()=>UndoStack.UndoLast());
                Shortcut(180,T("Rehacer","Redo"),"Ctrl Y",()=>UndoStack.RedoLast());
            }
#if !WORLDS_ONLY
            private static void Finish(bool textures)
            {
                if(SceneSelection.HasAny && SceneBuilderManager.FindPlacedInternal(SceneSelection.Uids[0])!=null)OpenFinish(textures);
                else Tool.SetNotice(T("Seleccioná un modelo primero","Select a model first"));
            }
#endif
        }
    }
}
