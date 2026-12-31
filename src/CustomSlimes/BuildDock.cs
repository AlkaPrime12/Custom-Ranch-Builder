#if !WORLDS_ONLY
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Starlight.UI;
using Starlight.UI.Blueprints;
using SlimeCorralSpawn.UI;
using SlimeCorralSpawn.Placement;
using SlimeCorralSpawn.SceneBuilder;
using SlimeCorralSpawn.SaveData;
using Tab=SlimeCorralSpawn.UI.PlotsMenuUI.MenuTab;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class RanchScreen
    {
        private static readonly List<(RawImage image,Func<Texture2D> get)> DockImages=new();
        private static bool _placedView;
        private static string _confirm;
        private static float _previewDue;
        private static void Preview(RectTransform parent,int x,int y,int size,Func<Texture2D> fetch)
        {
            var image=new TextureUIBlueprintV01{Name="Object preview",Position=new(x,y),Size=new(size,size),
                Texture=Texture2D.whiteTexture,CustomColor=Color.clear}.Render(_theme,_font,parent).GetComponent<RawImage>();
            image.raycastTarget=false;
            image.enabled=false;
            DockImages.Add((image,fetch));
        }
        private static void TickDockImages()
        {
            if(DockImages.Count==0 || Time.unscaledTime<_previewDue)return;
            _previewDue=Time.unscaledTime+.05f;
            for(int i=DockImages.Count-1;i>=0;i--)
            {
                var (image,get)=DockImages[i];
                if(!image){DockImages.RemoveAt(i);continue;}
                var tex=get();
                if(tex==null)continue;
                image.texture=tex;image.color=Color.white;image.enabled=true;DockImages.RemoveAt(i);
            }
            SceneThumbnailRenderer.Tick();
        }

        private static void ChangeDock(bool placed)
        {
            _confirm=null;_placedView=placed;_offset=0;Render(Page.Tools);
        }
        private static void Pager(int count,int per,int y)
        {
            int pages=Math.Max(1,(count+per-1)/per);
            _offset=Math.Clamp(_offset,0,pages-1);
            if(count==0)Text(T("La lista está vacía","Nothing here yet"),0,0,458,70,21);
            if(pages<=1)return;
            void Advance(int step){_confirm=null;_offset=(_offset+step+pages)%pages;Render(Page.Tools);}
            PageArrow("<",-199,y,86,50,()=>Advance(-1),true);
            PageArrow(">",199,y,86,50,()=>Advance(1),true);
            PageNumber($"{_offset+1}  /  {pages}",0,y,230,49,21);
        }
        private static void DockRow(string name,string detail,int y,Action action)
        {
            var label=Label(name,405,43,21,true,UIColor.TextButton);
            label.Position=new(-6,15);
            var note=Label(detail,412,29,16,true,UIColor.TextCategory);
            note.Position=new(-6,-24);
            Place(new ButtonUIBlueprintV01 {Name="Row."+name,Position=new(0,y),Size=new(480,89),CornerRadius=15,
                ButtonColors=UIColorBlock.AlternativeButtons,Children=new(){label,note},
                OnClick=()=>{try{action();}catch(Exception ex){Error(ex);}}});
            Text(">",213,y,32,45,22);
        }
        private static void BuildDock()
        {
            _status=Text("",0,-469,483,44,17);
            switch(_tab)
            {
                case Tab.Plots:PlotDock();break;
                case Tab.Houses:PrefabDock();break;
                case Tab.Structures:PartsDock();break;
                case Tab.FreeBuild:DrawDock();break;
            }
        }
        private static void PlotDock()
        {
            Button(T("Comprar","Buy"),-122,368,229,54,()=>ChangeDock(false),_placedView);
            Button(T("Mis parcelas","My plots"),122,368,229,54,()=>ChangeDock(true),!_placedView);
            bool guest=Starlight.Networking.Multiplayer.IsClient;
            _status.text=guest?T("El anfitrión administra las parcelas","Plots are managed by the host"):EconomyHelper.GetNewbucks()+" NB";
            if(_placedView)
            {
                var owned=ModDataManager.GetAllPlots();
                if(owned.Count==0){
                    EmptyDock(1,T("Mis parcelas","My plots"),guest?_status.text:
                        T("Comprá una parcela y colocala en el rancho para moverla o mejorarla desde acá.",
                        "Buy a plot and place it on the ranch to move or upgrade it here."));
                    if(!guest)Button(T("Comprar","Buy"),0,-249,338,57,()=>ChangeDock(false));
                    return;
                }
                Pager(owned.Count,5,-402);
                for(int i=0;i<5 && _offset*5+i<owned.Count;i++)
                {
                    var item=owned[_offset*5+i];
                    int y=254-138*i;
                    var def=Enum.TryParse<PlotType>(item.PlotType,out var type)?PlotDefinitions.GetByType(type):null;
                    Text(def==null?item.PlotName:Loc.PlotName(type),-62,y+31,343,46,21,true);
                    Text("Lv. "+item.UpgradeLevel,172,y+31,130,43,18);
                    if(guest){Text(item.PlotName,-33,y-24,396,38,18,true,UIColor.TextCategory);continue;}
                    if(def!=null && item.UpgradeLevel<def.MaxUpgrades)
                        Button("+ "+PlotDefinitions.GetUpgradeCost(def)+" NB",-159,y-26,153,49,()=>{
                            int cost=PlotDefinitions.GetUpgradeCost(def);
                            if(!EconomyHelper.CanAfford(cost)){_status.text=string.Format(Loc.T("buy_no_money"),EconomyHelper.GetNewbucks(),cost);return;}
                            PlotsMenuUI.UpgradePlot(item.UniqueId);Render(Page.Tools);
                        });
                    Button(T("Mover","Move"),0,y-26,142,49,()=>Leave(()=>PlotsMenuUI.StartMovingPlot(item.UniqueId)),true);
                    Button(_confirm==item.UniqueId?T("¿Seguro?","Sure?"):T("Quitar","Remove"),159,y-26,151,49,()=>{
                        if(_confirm==item.UniqueId){PlotsMenuUI.DeletePlot(item.UniqueId,false);_confirm=null;}
                        else _confirm=item.UniqueId;
                        Render(Page.Tools);
                    },true);
                }
                return;
            }
            var options=Array.FindAll(PlotDefinitions.AllPlots,p=>!p.IsHouse);
            if(options.Length==0)return;
            _plot=Math.Clamp(_plot,0,options.Length-1);
            var plot=options[_plot];
            void Pick(int step){_plot=(_plot+step+options.Length)%options.Length;Render(Page.Tools);}
            Button("<",-203,285,70,55,()=>Pick(-1),true);
            Button(">",203,285,70,55,()=>Pick(1),true);
            Text(Loc.PlotName(plot.Type),0,285,322,62,24);
            Box(0,96,477,269,UIColor.AccentAlternate,24);
            Preview(_panel,0,96,263,()=>PlotPreview.Get(plot.Type));
            Text(T("Tamaño","Size"),-119,-83,223,46,21,true,UIColor.TextCategory);
            Text(T("Precio","Price"),150,-83,165,46,21,false,UIColor.TextCategory);
            for(int i=0;i<plot.Sizes.Length;i++)
            {
                var size=plot.Sizes[i];
                int cost=PlotDefinitions.GetCost(plot.Type,size),y=-139-64*i;
                string dimensions=size.ToString().Replace("Size","").Replace("05","0.5").Replace("x"," x ");
                Text(dimensions,-126,y,206,47,22,true);
                if(guest)Text(cost+" NB",127,y,219,51,20);else Button(cost+" NB",127,y,219,51,()=>Buy(cost,()=>PlotsMenuUI.PurchasePlot(plot,size)),i!=0);
            }
        }
        private static void EmptyDock(int art,string title,string hint)
        {
            _offset=0;
            Box(0,26,475,444,UIColor.AccentAlternate,24);
            LaterArt(_panel,art,0,144,124,124);
            Text(title,0,34,419,56,24);
            Text(hint,0,-80,388,138,19,false,UIColor.TextCategory);
        }
        private static void PrefabDock()
        {
            Button(T("+ Capturar plano","+ Capture build"),-56,366,364,59,()=>Leave(PrefabTool.StartSelection));
            Button(T("Guía","Tips"),190,366,96,59,()=>{PrefabTool.HintsHidden=!PrefabTool.HintsHidden;Render(Page.Tools);},PrefabTool.HintsHidden);
            var items=PrefabManager.List();
            if(items.Count==0){
                EmptyDock(2,T("Planos","Prefabs"),T("Capturá una construcción y guardala con un nombre para volver a colocarla.",
                    "Capture a build and give it a name to place another copy later."));
                return;
            }
            Pager(items.Count,6,-402);
            for(int i=0;i<6 && _offset*6+i<items.Count;i++)
            {
                var item=items[_offset*6+i]; int y=271-111*i;
                int count=item.TotalPieces;
                Text(item.Name,-67,y+19,338,49,21,true);
                Text(count+T(" piezas"," pieces")+"   /   "+item.Price+" NB",-67,y-23,337,33,18,true,UIColor.TextCategory);
                Button(T("Usar","Place"),176,y+23,129,43,()=>Leave(()=>PrefabTool.StartPlacement(item)));
                Button(_confirm==item.Name?T("¿Seguro?","Sure?"):T("Borrar","Delete"),176,y-25,129,41,()=>{
                    if(_confirm==item.Name){PrefabManager.Delete(item.Name);_confirm=null;}
                    else _confirm=item.Name;
                    Render(Page.Tools);
                },true);
            }
        }
        private static void PartsDock()
        {
            var groups=Enum.GetValues<StructureCategory>();
            void Change(int step){_pieceGroup=(_pieceGroup+step+groups.Length+1)%(groups.Length+1);_offset=0;Render(Page.Tools);}
            Button("<",-211,363,61,50,()=>Change(-1),true);
            Button(">",211,363,61,50,()=>Change(1),true);
            Text(_pieceGroup==0?Loc.T("st_filter_all"):Loc.T("cat_"+groups[_pieceGroup-1]),0,363,331,60,23);
            var list=StructureManager.StructureDefinitions.Where(p=>!p.Id.StartsWith("free_")&&
                (_pieceGroup==0||p.Category==groups[_pieceGroup-1])).ToList();
            Pager(list.Count,6,-406);
            for(int i=0;i<6 && _offset*6+i<list.Count;i++)
            {
                var piece=list[_offset*6+i];int cost=StructureManager.GetCost(piece);
                int x=i%2==0?-123:123,y=220-197*(i/2);
                var card=Place(new ButtonUIBlueprintV01{Name="Piece."+piece.Id,Position=new(x,y),Size=new(233,184),
                    CornerRadius=19,ButtonColors=UIColorBlock.AlternativeButtons,
                    OnClick=()=>Buy(cost,()=>PlotsMenuUI.PurchaseStructure(piece))});
                Preview(card,0,35,104,()=>SceneThumbnailRenderer.GetCustom("parts-v1/"+piece.Id,()=>StructureManager.CreateGhostById(piece.Id)));
                Text(Loc.StructName(piece.Id),x,y-30,216,52,18);
                Text(cost+" NB",x,y-68,215,30,17,false,UIColor.TextCategory);
            }
            Button(T("Material y color","Material & colour"),-80,-325,317,54,StartBrush);
            Button(T("Quitar","Remove"),164,-325,144,54,()=>Leave(RemoveTool.Start),true);
        }
        private static void StartBrush()=>Leave(()=>{
            PlacementManager.CancelIfPlacing();
            if(FreeDrawTool.Active)FreeDrawTool.Cancel();
            if(PolygonTool.Active)PolygonTool.Cancel();
            if(!PaintTool.Active)PaintTool.Toggle();
        });
        private static void DrawDock()
        {
            if(!PlotsMenuUI.FreeBuildUnlocked)
            {
                Text(Loc.T("fb_legacy_banner"),0,265,450,164,24);
                Text(Loc.T("fb_legacy_detail"),0,11,450,285,20);
                Button(Loc.T("fb_unlock"),0,-248,450,66,()=>{PlotsMenuUI.FreeBuildUnlocked=true;Render(Page.Tools);});
                return;
            }
            void Start(Action action)=>Leave(()=>{PlacementManager.CancelIfPlacing();action();});
            DockRow(Loc.T("btn_drawfloor"),T("Dibujá un rectángulo","Draw a rectangle"),341,()=>Start(FloorBuilder.Start));
            DockRow(Loc.T("btn_polygon"),T("Uní los vértices del suelo","Connect floor vertices"),240,()=>Start(PolygonTool.Start));
            DockRow(Loc.T("btn_freedraw"),T("Trazo libre en 3D","Freehand in 3D"),139,()=>Start(FreeDrawTool.Start));
            DockRow(T("Piezas","Parts"),T("Paredes, escaleras y puentes","Walls, stairs and bridges"),38,()=>OpenTools(Tab.Structures,"tab_struct"));
            DockRow(T("Pintar","Paint"),T("Materiales y colores","Materials and colours"),-63,StartBrush);
            DockRow(T("Quitar","Remove"),T("Elegí un objeto","Pick an object"),-164,()=>Start(()=>{FloorBuilder.Cancel();RemoveTool.Start();}));
            Button(_confirm=="erase"?T("Confirmar borrado","Confirm erase"):Loc.T("fb_erase_drawn"),0,-328,474,65,()=>{
                if(_confirm=="erase"){StructureManager.DeleteAllDrawn();_confirm=null;}else _confirm="erase";
                Render(Page.Tools);
            },true);
            if(_confirm=="erase")_status.text=Loc.T("fb_erase_confirm");
        }
    }
}
#endif
