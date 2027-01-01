#if !WORLDS_ONLY
using System;
using System.Threading.Tasks;
using SlimeCorralSpawn.AreaMaps;
using SlimeCorralSpawn.SceneBuilder;
using SectionGrid = SlimeCorralSpawn.AreaMaps.AreaMapService.ExpansionParts;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class RanchScreen
    {
        private static SectionGrid _parts;
        private static int partGroup,partMask;
        private static void OpenParts(AreaMapPackage map)
        {
            if(GuestSession)return;
            var build=Task.Run(()=>new SectionGrid(map));
            MapTask(build,()=>{
                if(GuestSession || _map!=map)return;
                _parts=build.GetAwaiter().GetResult();
                partMask=partGroup=0;
                Render(Page.Tools);
            });
        }

        private static void PlaceParts(bool original)
        {
            if(GuestSession || _parts==null || _mapWork!=null || partMask==0)return;
            var grid=_parts;
            int group=partGroup,mask=partMask;
            _mapMsg="";
            var build=Task.Run(()=>grid.Create(group,mask));
            MapTask(build,()=>{
                if(GuestSession || _parts!=grid)return;
                var part=build.GetAwaiter().GetResult();
                if(original)PrepareMap(part);
                else Leave(()=>SectionStampTool.BeginMapPlacement(part));
            });
        }

        private static void PartsPanel()
        {
            _status.text=string.IsNullOrEmpty(_mapMsg)?_map.Name:_mapMsg;
            var tabs=new[]{T("Todo","All"),T("Terreno","Terrain"),T("Objetos","Scenery"),T("Actividad","Gameplay")};
            for(int i=0;i<tabs.Length;i++){
                int group=i;
                Button(tabs[i],-411+274*i,167,259,60,()=>{
                    partGroup=group;partMask=0;Render(Page.Tools);
                },partGroup!=i);
            }
            int total=0;
            for(int i=0;i<SectionGrid.Cells;i++){
                int cell=i,bit=1<<cell,n=_parts.Count(partGroup,cell);
                float x=-458+136*(i%SectionGrid.Columns),y=69-76*(i/SectionGrid.Columns);
                if(n==0){Text("·",x,y,115,58,25);continue;}
                bool selected=(partMask&bit)!=0;
                if(selected)total+=n;
                string sample=_parts.Example(partGroup,cell)??"";
                int suffix=sample.IndexOf(" · ",StringComparison.Ordinal);
                if(suffix>0)sample=sample.Substring(0,suffix);
                if(sample.Length>12)sample=sample.Substring(0,11)+"…";
                Button((selected?"+ ":"")+n+"\n"+sample,x,y,130,69,()=>{
                    partMask^=bit;Render(Page.Tools);
                },!selected);
            }
            Text(T("Norte arriba · Elegí una o varias celdas","North up · Select one or more cells"),-118,-299,800,50,19);
            Text(total+T(" piezas"," pieces"),405,78,263,58,25,true);
            Button(T("Todas","Select all"),405,4,264,58,()=>{partMask=_parts.Mask(partGroup);Render(Page.Tools);},true);
            Button(T("Limpiar","Clear"),405,-66,264,58,()=>{partMask=0;Render(Page.Tools);},true);
            Text(T("Las misiones y sus recompensas quedan en la expansión completa.",
                "Missions and their linked rewards stay in the full expansion."),405,-192,261,172,18);
            Button(T("Atrás","Back"),-368,-385,324,60,()=>{_parts=null;Render(Page.Tools);},true);
            if(total==0)return;
            if(_map.HasWorldOrigin)Button(T("Lugar original","Original location"),-10,-385,351,60,()=>PlaceParts(true));
            Button(T("Elegir ubicación","Choose location"),358,-385,352,60,()=>PlaceParts(false));
        }
    }
}
#endif
