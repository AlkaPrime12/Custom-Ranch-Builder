#if !WORLDS_ONLY
using System;
using System.Collections.Generic;
using Il2CppTMPro;
using SlimeCorralSpawn.SceneBuilder;
using SlimeCorralSpawn.UI;
using Starlight.UI;
using Starlight.UI.Blueprints;
using UnityEngine;
using UnityEngine.UI;
using Library = SlimeCorralSpawn.SceneBuilder.SceneModelLibrary;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class RanchScreen
    {
        private sealed class Cell
        {
            internal RectTransform Root;
            internal TextMeshProUGUI Caption, Star, Loading;
            internal RawImage Preview;
            internal SceneModelInfo Model;
        }
        private const int Columns=3;
        private static readonly Cell[] Cells = new Cell[Columns*2];
        private static float _wheelAfter, _inspectAfter;
        private static string _range;
        private static Vector2 lastMouse;
        private static bool preferFocus;
        private static TextMeshProUGUI browserCount;
        private static string FriendlyName(string raw)
        {
            if(string.IsNullOrWhiteSpace(raw))return "";
            var result=new System.Text.StringBuilder(raw.Length+12);
            for(int i=0;i<raw.Length;i++)
            {
                char ch=raw[i];
                if(i>0 && char.IsUpper(ch) && char.IsLower(raw[i-1]))result.Append(' ');
                result.Append(ch=='_'?' ':ch);
            }
            return result.ToString().Trim();
        }
        private static readonly List<SceneModelInfo> Results = new();
        private static string _query = "";
        private static bool _favorites, _advancedScene;
        private static int _sceneDialog;
        private static TextMeshProUGUI _cacheProgress;
        private static int _lastProcessed;
        private static void SceneDialog(int page)
        {
            _sceneDialog=page;
            Render(Page.Tools);
        }
        private static int _first;
        private static float _searchDue = -1;
        private static TextMeshProUGUI _zoneLabel, _groupLabel, _catLabel, _resultLabel, _favLabel;

        private static void OpenNaturalResources(){
            NaturalNodes.Discover();
            _zone=ConsumableCatalog.MenuZoneId;_group="Vegetacion";_category=ConsumableCatalog.NaturalCategory;
            _favorites=false;_advancedScene=false;_query="";_first=0;focusModel=null;
            Render(Page.Tools);
        }
        private static int BrowserTab=>_advancedScene?3:_favorites?1:_category==ConsumableCatalog.NaturalCategory?2:0;
        private static void SelectBrowserTab(int tab){
            if(tab==BrowserTab)return;
            if(tab==3){_libraryTools=false;_advancedScene=true;_searchDue=-1;Render(Page.Tools);return;}
            SaveBrowser();
            if(tab==2){OpenNaturalResources();return;}
            _advancedScene=false;
            ReadBrowser(tab==1);
            if(tab==0 && _category==ConsumableCatalog.NaturalCategory){
                _zone=Library.AllZones;_group=_category=null;_first=0;
            }
            Render(Page.Tools);
        }
        private static void SceneTools()
        {
            _cacheProgress=null;
            if(listField>=0){
                var values=listField==0?Library.GetZones():listField==1?Library.GetGroups(_zone):Library.CategoriesIn(_zone,_group,Array.Empty<string>());
                OptionList(values,k=>listField==0?Library.PrettyZone(k):listField==1?PlotsMenuUI.ScbGroupDisplay(k):PlotsMenuUI.ScbCatDisplay(k),
                    k=>{
                        if(k!=null){
                            if(listField==0){_zone=k;_group=null;}
                            if(listField==1)_group=k;
                            _category=listField==2?k:null;_first=0;
                        }
                        listField=-1;Render(Page.Tools);
                    },()=>Render(Page.Tools),356,-371,480);
                return;
            }
            if(_sceneDialog!=0)
            {
                DockDialog();
                return;
            }

            bool natural=!_favorites&&!_advancedScene&&_category==ConsumableCatalog.NaturalCategory;
            Button(T("Modelos","Models"),-188,373,111,50,()=>SelectBrowserTab(0),BrowserTab!=0);
            _favLabel=Button(T("Favoritos","Favorites"),-65,373,121,50,()=>SelectBrowserTab(1),BrowserTab!=1);
            var nodes=Button(T("Recursos\nnaturales","Natural\nresources"),60,373,114,50,()=>SelectBrowserTab(2),!natural);
            nodes.enableWordWrapping=true;nodes.fontSize=15;nodes.fontSizeMax=15;nodes.fontSizeMin=14;
            Button(T("Herramientas","Tools"),187,373,126,50,()=>SelectBrowserTab(3),!_advancedScene);
            if(_advancedScene){DockActions();return;}
            var input=Place(new InputUIBlueprintV01{
                Name="Search",Position=new(-34,304),Size=new(419,51),FontSize=20,CornerRadius=15,
                PlaceHolderContent=T("Buscar modelos","Find models"),DefaultValue=_query,
                DisablePlaceHolderAutoTranslation=true,BackgroundColor=UIColor.AccentAlternate,
                OnValueChanged=v=>{if(v==_query)return;_query=v;focusModel=null;_first=0;_searchDue=Time.unscaledTime+.16f;}
            }).GetComponentInChildren<TMP_InputField>(true);
            input.characterLimit=64;
            Button("X",217,304,53,51,()=>{input.text=_query="";Filter(true);},true);
            _zoneLabel=Picker(T("Zona","Zone"),244,d=>{_zone=Step(Library.GetZones(),_zone,d);_group=_category=null;Filter(true);});
            _groupLabel=Picker(T("Grupo","Group"),186,d=>{_group=Step(Library.GetGroups(_zone),_group,d);_category=null;Filter(true);});
            _catLabel=Picker(T("Tipo","Type"),128,d=>{_category=Step(Library.CategoriesIn(_zone,_group,Array.Empty<string>()),_category,d);Filter(true);});
            Button(T("Scene Tool   /   Editar y volar","Scene Tool   /   Build and fly"),0,58,483,53,()=>Leave(()=>SceneBuilderTool.StartSceneTool()));
            for(int i=0;i<Cells.Length;i++)
            {
                int x=-166+166*(i%Columns), y=-65-178*(i/Columns);
                var cell=Cells[i]=new Cell();
                cell.Root=Place(new ButtonUIBlueprintV01 {
                    Name="Model"+i,Position=new(x,y),Size=new(155,152),CornerRadius=16,
                    ButtonColors=UIColorBlock.AlternativeButtons,
                    OnClick=()=>{var chosen=cell.Model;if(chosen!=null)Leave(()=>{SceneBuilderTool.StartSceneTool();SceneBuilderTool.Start(chosen,_favorites);});}
                });

                var pending=Label("...",126,46,16,false,UIColor.TextCategory);
                pending.Position=new(0,11);
                cell.Loading=pending.Render(_theme,_font,cell.Root).GetComponent<TextMeshProUGUI>();
                cell.Preview=new TextureUIBlueprintV01 {Name="Preview",Position=new(-10,23),Size=new(92,92),
                    Texture=Texture2D.whiteTexture,CustomColor=Color.clear}.Render(_theme,_font,cell.Root).GetComponent<RawImage>();
                cell.Preview.raycastTarget=false;
                var caption=Label("",144,46,16,false,UIColor.TextButton);
                caption.Position=new(0,-48);
                cell.Caption=caption.Render(_theme,_font,cell.Root).GetComponent<TextMeshProUGUI>();
                cell.Caption.raycastTarget=false;
                cell.Star=Button("+",x+56,y+54,34,34,()=>{
                    if(cell.Model==null)return;
                    SceneFavorites.Toggle(cell.Model); Filter(false);
                });
                var starRect=cell.Star.transform.parent.GetComponent<RectTransform>();
                starRect.SetParent(cell.Root,false);
                starRect.anchoredPosition=new Vector2(56,54)*UIBlueprint.ScaleFactor;
            }
            browserCount=Text("",0,-382,465,42,18,false,UIColor.TextCategory);
            _resultLabel=PageNumber("",0,-442,310,65,18);
            PageArrow("<",-204,-442,76,56,()=>Scroll(-Cells.Length),true);
            PageArrow(">",204,-442,76,56,()=>Scroll(Cells.Length),true);
            _searchDue=Time.unscaledTime+.055f;initialFilter=true;
        }
        private static bool initialFilter;
        private static (string zone,string category,string group,string query,bool favorites,int catalog,int stars) lastFilter;
        private static SceneModelInfo[] filtered;
        internal static void InvalidateBrowser(){filtered=null;lastFilter=default;}

        private static int listField=-1,listPage;
        private static void OptionList(IReadOnlyList<string> items,Func<string,string> label,Action<string> choose,Action refresh,int top,int bottom,int span){
            int rows=(top-bottom)/61,per=rows*2,pages=Math.Max(1,(items.Count+per-1)/per);
            listPage=Math.Clamp(listPage,0,pages-1);
            for(int i=0;i<per && listPage*per+i<items.Count;i++){
                string item=items[listPage*per+i];
                Button(label(item),(i%2==0?-1:1)*span/4,top-i/2*61,span/2-8,52,()=>choose(item),true);
            }
            PageArrow("<",-span/2+30,bottom,58,46,()=>{listPage=(listPage+pages-1)%pages;refresh();});
            Button(T("Volver","Back")+"   "+(listPage+1)+" / "+pages,0,bottom,span-148,46,()=>choose(null),role:Starlight.Enums.ControllerRole.ShownPage);
            PageArrow(">",span/2-30,bottom,58,46,()=>{listPage=(listPage+1)%pages;refresh();});
        }
        private static TextMeshProUGUI Picker(string field,int y,Action<int> change)
        {
            Text(field,-198,y,91,42,17,true,UIColor.TextCategory);
            Button("<",-127,y,46,46,()=>change(-1),true);
            Button(">",215,y,54,46,()=>change(1),true);
            Button("+",166,y,42,46,()=>{listField=(244-y)/58;listPage=0;_searchDue=-1;Render(Page.Tools);});
            return Text("",21,y,239,54,18);
        }

        private static string Step(List<string> values,string value,int delta)
        {
            if(values.Count==0)return null;
            return values[(Math.Max(0,values.IndexOf(value))+delta+values.Count)%values.Count];
        }

        private static void Filter(bool reset)
        {
            _searchDue=-1;
            var zones=Library.GetZones();
            if(zones.Count==0){initialFilter=true;_searchDue=Time.unscaledTime+.5f;return;}
            if(_zone==null || !zones.Contains(_zone))_zone=zones.Contains(Library.AllZones)?Library.AllZones:zones[0];
            if(_group==null||!Library.GetGroups(_zone).Contains(_group))_group=Library.AllCategories;
            var categories=Library.CategoriesIn(_zone,_group,Array.Empty<string>());
            if(!categories.Contains(_category)) _category=categories.Count>0?categories[0]:Library.AllCategories;
            if(_advancedScene)
            {
                _advancedScene=false;
                Render(Page.Tools);return;
            }
            {
            _zoneLabel.text=Library.PrettyZone(_zone);
            _groupLabel.text=PlotsMenuUI.ScbGroupDisplay(_group);
            _catLabel.text=PlotsMenuUI.ScbCatDisplay(_category);
            }
            _favLabel.text=T("Favoritos","Favorites");
            Results.Clear();
            var q=_query.Trim();
            var tag=(_zone,_category,_group,q,_favorites,Library.AggregateRevision,SceneFavorites.Revision);
            if(filtered!=null && tag==lastFilter)Results.AddRange(filtered);
            else{
            foreach(var model in Library.GetModels(_zone,_category))
            {
                if(_group!=Library.AllCategories && Library.GroupOf(model.Category)!=_group)continue;
                if(q.Length>0 && !model.DisplayName.Contains(q,StringComparison.OrdinalIgnoreCase) &&
                   !model.Key.Contains(q,StringComparison.OrdinalIgnoreCase))continue;
                if(!_favorites || SceneFavorites.Is(model)) Results.Add(model);
            }
            filtered=Results.ToArray();lastFilter=tag;
            }
            if(reset)_first=0;
            else if(!string.IsNullOrEmpty(focusModel)){
                int index=_first>=0&&_first<Results.Count&&SceneFinish.Id(Results[_first])==focusModel?_first:-1;
                if(index<0){
                    int split=focusModel.IndexOf((char)10);
                    if(split>=0){
                        string z=focusModel[..split],key=focusModel[(split+1)..];
                        index=Results.FindIndex(x=>x.Zone==z&&x.Key==key);
                    }
                }
                if(index>=0)_first=index;
            }
            focusModel=null;
            Scroll(0);
        }

        private static void Scroll(int by)
        {
            int last=((Math.Max(1,Results.Count)-1)/Cells.Length)*Cells.Length;
            int next=Math.Clamp(_first+by,0,last);
            if(next==_first && by!=0)return;
            _first=next;
            Previews.Clear();
            for(int i=0;i<Cells.Length;i++)
            {
                var c=Cells[i];
                var m=_first+i<Results.Count?Results[_first+i]:null;
                c.Root.gameObject.SetActive(m!=null);
                var previous=c.Model;
                c.Model=m;
                if(m==null)continue;
                c.Caption.text=FriendlyName(ModelLabels.Get(m));
                bool fav=SceneFavorites.Is(m);
                c.Star.text=fav?"-":"+";
                var star=c.Star.GetComponentInParent<UnityEngine.UI.Button>();
                if(star!=null)star.colors=fav?_theme.ButtonColors:_theme.AlternativeButtonColors;
                if(previous==m && c.Preview.texture!=null && c.Preview.color.a>0)continue;
                var cached=_favorites?SceneThumbnailRenderer.Favorite(m):SceneThumbnailRenderer.Get(m);
                c.Preview.texture=cached;
                c.Preview.enabled=cached!=null;
                c.Preview.color=cached!=null?Color.white:Color.clear;
                c.Loading.text=cached!=null?"":"...";
                if(cached==null)Previews.Add((m,c.Preview));
            }
            browserCount.text=Results.Count==0?T("Probá con otro filtro","Try another filter"):
                T("Página ","Page ")+(1+_first/Cells.Length)+" / "+((Results.Count+Cells.Length-1)/Cells.Length);
            _resultLabel.text=_range=Results.Count==0?T("Sin coincidencias","No matches"):
                $"{_first+1} – {Math.Min(_first+Cells.Length,Results.Count)}   /   {Results.Count}";
        }

        private static void UpdateBrowser()
        {
            if(_sceneDialog!=0 || listField>=0)return;
            if(_cacheProgress!=null && _lastProcessed!=NativeSceneLoader.Processed)
            {
                _lastProcessed=NativeSceneLoader.Processed;
                _cacheProgress.text=NativeSceneLoader.Saving?_lastProcessed+" / "+NativeSceneLoader.Total:
                    T("Construidos","Built")+"  "+SceneBuilderManager.Count;
            }
            if(_advancedScene && _searchDue>=0 && Time.unscaledTime>=_searchDue){_advancedScene=false;Render(Page.Tools);return;}
            if(_advancedScene)return;
            if(_searchDue>=0 && Time.unscaledTime>=_searchDue){bool keep=initialFilter;initialFilter=false;Filter(!keep);}
            var mouse=UnityEngine.InputSystem.Mouse.current;
            if(GamepadHelper.Available && (GamepadHelper.LeftStick.sqrMagnitude>.15f || GamepadHelper.DPadDown()!=Vector2.zero))preferFocus=true;
            if(Time.unscaledTime>=_inspectAfter && _resultLabel!=null)
            {
                _inspectAfter=Time.unscaledTime+.1f;
                var point=mouse!=null?mouse.position.ReadValue():Vector2.zero;
                if(point!=lastMouse){preferFocus=false;lastMouse=point;}
                Cell focused=null;
                foreach(var cell in Cells)
                {
                    if(cell?.Model==null)continue;
                    string translated=FriendlyName(ModelLabels.Get(cell.Model));
                    if(cell.Caption.text!=translated)cell.Caption.text=translated;
                    if(_focus==cell.Root)focused=cell;
                    if(!preferFocus && mouse!=null && RectTransformUtility.RectangleContainsScreenPoint(cell.Root,point,null))
                    {focused=cell;}
                }
                var caption=focused?.Model!=null?focused.Caption.text:_range;
                if(_resultLabel.text!=caption)_resultLabel.text=caption;
            }
            if(mouse==null)return;
            float wheel=mouse.scroll.ReadValue().y;
            if(Mathf.Abs(wheel)>.01f && Time.unscaledTime>=_wheelAfter)
            {
                _wheelAfter=Time.unscaledTime+.075f;
                Scroll(wheel>0?-Columns:Columns);
            }
        }
    }
}
#endif
