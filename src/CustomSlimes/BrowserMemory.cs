using System;
using System.IO;
using System.Text.Json;
using System.Collections.Generic;
using SlimeCorralSpawn.UI;
using Tab=SlimeCorralSpawn.UI.PlotsMenuUI.MenuTab;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal sealed class BrowserMemory
    {
        public sealed class View
        {
            public int Page {get;set;}
            public string Search {get;set;}="";
            public string Zone {get;set;}
            public string Group {get;set;}
            public string Category {get;set;}
            public string Anchor {get;set;}
        }
        public string Screen {get;set;}
        public string TabName {get;set;}
        public int Offset {get;set;}
        public int Section {get;set;}
        public int Creatures {get;set;}
        public int Species {get;set;}
        public bool Placed {get;set;}
        public bool Animals {get;set;}
        public bool Custom {get;set;}
        public bool Largos {get;set;}
        public bool Providers {get;set;}
        public bool Favorites {get;set;}
        public bool Advanced {get;set;}
        public int Mode {get;set;}=1;
        public int Models {get;set;}=1;
        public Dictionary<string,View> Views {get;set;}=new();
        internal View At(string key){
            Views??=new();
            if(!Views.TryGetValue(key,out var v)||v==null)Views[key]=v=new();
            v.Search??="";v.Page=Math.Clamp(v.Page,0,100000);
            return v;
        }
        private static string FileName=>Path.Combine(SlimeLibrary.DirectoryPath,"UI","navigation.json");
        private static BrowserMemory Load(){
            try{if(File.Exists(FileName))return JsonSerializer.Deserialize<BrowserMemory>(File.ReadAllText(FileName))??new();}
            catch(Exception e){ModEntry.LogErrorOnce("Navigation.Read",e);}
            return new();
        }
        internal static readonly BrowserMemory State=Load();
        private static string written;
        internal void Save(){
            try{
                var value=JsonSerializer.Serialize(this);
                if(value==written)return;
                string file=FileName;
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(file+".tmp",value);
                File.Move(file+".tmp",file,true);
                written=value;
            }catch(Exception e){ModEntry.LogErrorOnce("Navigation.Save",e);}
        }
    }
#if !WORLDS_ONLY
    internal static partial class RanchScreen
    {
        private static BrowserMemory memory=>BrowserMemory.State;
        private static bool restoring;
        private static string focusModel;
        private static void SaveBrowser(){
            var view=memory.At(_favorites?"stars":"catalog");
            view.Zone=_zone;view.Group=_group;view.Category=_category;
            view.Page=_first;view.Search=_query;
            view.Anchor=_first>=0 && _first<Results.Count?SceneBuilder.SceneFinish.Id(Results[_first]):focusModel;
        }
        private static void ReadBrowser(bool stars){
            _favorites=stars;
            var v=memory.At(stars?"stars":"catalog");
            _zone=v.Zone;_group=v.Group;_category=v.Category;
            _first=v.Page;_query=v.Search;focusModel=v.Anchor;
        }
        private static void RememberF5(){
            if(RanchNavigation.From!=RanchNavigation.Source.Home)return;
            memory.Screen=(_page is Page.Journal or Page.Product or Page.Largo?Page.Editor:_page).ToString();
            memory.Creatures=_catalogPage;memory.Animals=_animals;memory.Custom=_customOnly;
            memory.Species=_pageIndex;memory.Largos=showLargos;memory.Providers=_external;
            if(_page==Page.Tools){
                memory.TabName=_tab.ToString();memory.Placed=_placedView;
                memory.Offset=_music==null?_offset:_parentOffset;
                memory.Section=_section;
                if(_tab==Tab.Scene){SaveBrowser();memory.Favorites=_favorites;memory.Advanced=_advancedScene;}
            }
            memory.Save();
        }
        private static void ResumeF5(){
            _catalogPage=memory.Creatures;_animals=memory.Animals;_customOnly=memory.Custom;
            _pageIndex=memory.Species;showLargos=memory.Largos;_external=memory.Providers;
            if(memory.Screen==nameof(Page.Tools)){
                foreach(var item in PlotsMenuUI.MenuTabs)if(item.Page.ToString()==memory.TabName){
                    restoring=true;
                    try{OpenTools(item.Page,item.Key);}finally{restoring=false;}
                    return;
                }
            }
            if(memory.Screen==nameof(Page.Editor)){OpenEditor();return;}
            if(memory.Screen==nameof(Page.Worlds)){OpenWorlds();return;}
            if(memory.Screen==nameof(Page.Catalog)){Render(Page.Catalog);return;}
            Render(Page.Home);
        }
    }
#endif
}