using System;
using System.Linq;
using SlimeCorralSpawn.AreaMaps;
using SlimeCorralSpawn.SaveData;
using Starlight.Networking;
using Starlight.UI;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class RanchScreen
    {
        static string publishZone,authorName="",worldSummary="";
        static System.Threading.Tasks.Task<string> worldExport;

        static void CheckPublication(){
            if(worldExport==null || !worldExport.IsCompleted)return;
            var task=worldExport;
            worldExport=null;
            try{
                string path=task.GetAwaiter().GetResult();
                OpenWorlds();
                _status.text="Mods / "+System.IO.Path.GetFileName(path);
            }catch(Exception ex){Error(ex);}
        }

        static void WorldDetails(AreaZoneSaveEntry z)
        {
            var story=z.Story;
            Box(0,47,1080,402,UIColor.AccentAlternate,24);
            Text(z.Name,0,193,1000,60,32,true);
            Text(z.EditionDescription??story?.Description??"",0,102,1000,118,21,true);
            string credit=z.Published?T("Creación original","Original creator")+"   /   "+(story?.Creator??"—"):
                T("El anfitrión edita este mundo","The host edits this world");
            Text(credit,0,12,1000,45,21,true,UIColor.TextCategory);
            if(story?.Contributors?.Count>0)
                Text(T("Versiones","Revisions")+"   /   "+string.Join("  ·  ",story.Contributors),0,-33,1000,44,18,true);
            Text(z.Published?T("Podés jugar, construir y compartir una versión con tus añadidos.",
                "You can play, build and share a version with your additions."):
                T("El progreso de las misiones es compartido.","Mission progress is shared."),0,-99,1000,62,19,true);
            if(story?.Missions.Count>0)
                Button(T("Misiones","Missions")+"    "+z.FinishedCount+" / "+story.Missions.Count+
                    (z.Pending!=null?"     "+z.Pending.Subject:""),0,-201,1080,61,OpenJournal,true);
        }

        static void BeginPublication()
        {
            var z=OceanWorlds.Environment;
            if(z==null || Multiplayer.IsClient)return;
            if(worldExport!=null){_status.text=T("Exportando…","Exporting…");return;}
            if(z.Published && z.Story==null){
                if(_worlds?.IsCompletedSuccessfully!=true){
                    _status.text=T("Actualizá la lista de mundos","Refresh the world list");return;
                }
                var original=_worlds.Result.FirstOrDefault(m=>m.Id==z.PackageId);
                if(original==null){
                    _status.text=T("Falta la DLL original para recuperar los créditos","Original DLL needed to recover credits");return;
                }
                z.Story=WorldStory.From(original);
                ModDataManager.ForceSave();
            }
            if(publishZone!=z.Id){
                _worldName=z.Published?(z.Name.Length>54?z.Name.Substring(0,54):z.Name)+" 2":z.PackageId==OceanWorlds.Starter?"":z.Name;
                worldSummary=z.EditionDescription??z.Story?.Description??"";
                if(worldSummary.Length>320)worldSummary=worldSummary.Substring(0,320);
                publishZone=z.Id;
            }
            Render(Page.PublishWorld);
        }

        static bool PublicationReady(out AreaZoneSaveEntry z){
            z=OceanWorlds.Environment;
            if(z!=null && z.Id==publishZone && !Multiplayer.IsClient && !ModDataManager.IsGuest)return true;
            Text(T("Volvé al mundo como anfitrión","Return as host"),0,0,1000,65);return false;
        }

        static void PublicationPanel()
        {
            if(!PublicationReady(out var z))return;
            Text(z.Published?T("Nueva versión","New version"):T("Primera publicación","First publication"),0,297,1081,50,25,true,UIColor.TextCategory);
            Field(T("Nombre del mundo","World name"),_worldName,207,67,64,v=>_worldName=v);
            Field(z.Published?T("Descripción de versión","Revision description"):T("Descripción","Description"),worldSummary,63,162,320,v=>worldSummary=v);
            Field(z.Published?T("Autor de la versión","Revision by"):T("Creador original","Original creator"),authorName,-86,67,80,v=>authorName=v);
            string info=z.Published?T("Crédito original","Original credit")+"   /   "+z.Story.Creator+"   ·   "+z.Story.OriginalName:
                T("Al publicar se fijan el autor, el entorno y las misiones. El estudio sigue editable.",
                  "Publishing locks the author, environment and missions. The studio remains editable.");
            Text(info,0,-193,1060,90,20,true,UIColor.TextCategory);
            _status=Text("",0,-279,1060,54,19,true);
            Button(T("Cancelar","Cancel"),-355,-369,374,70,OpenWorlds,true);
            Button(T("Revisar créditos","Review credits"),201,-369,678,70,()=>{
                _worldName=_worldName.Trim();authorName=authorName.Trim();worldSummary=worldSummary.Trim();
                if(!WorldStory.Valid(_worldName,64)||_worldName.Length<3 || !WorldStory.Valid(authorName,80)){
                    _status.text=T("Escribí el nombre del mundo y tu nombre","Enter a world name and your name");return;
                }
                Render(Page.WorldTerms);
            });
        }

        static void PublicationTerms()
        {
            if(!PublicationReady(out var z))return;
            Text(_worldName,0,284,1074,68,31,true);
            Text(T("Creación original","Original creator")+"   /   "+(z.Published?z.Story.Creator:authorName),0,218,1074,51,21,true,UIColor.TextCategory);
            if(z.Published)Text(T("Versión de","Revision by")+"   /   "+authorName,0,162,1074,48,20,true);
            Box(0,-34,1080,298,UIColor.AccentAlternate,25);
            Text("Slime Rancher 2 © Monomi Park",0,63,994,49,24,true);
            Text(T("Condiciones de Custom Ranch Builder\nLos mods creados con CRB no se pueden vender. Al exportar aceptás acreditar al creador original al compartir este mapa, una expansión o una versión modificada.",
                   "Custom Ranch Builder terms\nMods made with CRB may not be sold. By exporting you agree to credit the original creator when sharing this map, an expansion or a rework."),
                   0,-60,994,169,21,true);
            _status=Text(T("Se creará una DLL nueva en Mods.","A new DLL will be created in Mods."),0,-249,1070,84,19,true);
            Button(T("Volver","Back"),-354,-364,376,71,Back,true);
            Button(T("Acepto y exporto la DLL","Accept and export DLL"),202,-364,676,71,()=>{
                if(worldExport!=null || _page!=Page.WorldTerms || !PublicationReady(out var current) || current!=z)return;
                var map=OceanWorlds.Capture(_worldName);
                map.Story=map.Story.Publish(map.Id,map.Name,authorName,worldSummary,z.Published);
                map.Author=map.Story.Creator;
                map.Description=worldSummary;
                map.TermsAccepted=true;
                _status.text=T("Exportando…","Exporting…");
                worldExport=System.Threading.Tasks.Task.Run(()=>AreaMapService.SaveExpansion(map,map.Name));
            });
        }
    }
}
