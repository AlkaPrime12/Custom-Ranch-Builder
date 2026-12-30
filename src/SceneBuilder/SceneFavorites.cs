using System;
using System.Collections.Generic;
using System.IO;
using MelonLoader;

namespace SlimeCorralSpawn.SceneBuilder
{
    /// <summary>Modelos marcados como FAVORITOS (corazón) en SceneBuilder. Persisten en disco (favorites.txt),
    /// una clave "zona/key" por línea.</summary>
    public static class SceneFavorites
    {
        private static HashSet<string> _favs;
        private static List<SceneModelInfo> _view;
        private static int _viewRevision = -1;
        internal static int Revision { get; private set; }

        private static string FilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "SlimeRancher2", "SlimeCorralSpawn", "scenebuilder_store", "favorites.txt");

        private static void EnsureLoaded()
        {
            if (_favs != null) return;
            _favs = new HashSet<string>();
            try
            {
                if (File.Exists(FilePath))
                    foreach (var l in File.ReadAllLines(FilePath))
                    { var s = l.Trim(); if (s.Length > 0) _favs.Add(s); }
            }
            catch (Exception ex) { MelonLogger.Warning("[SceneFavorites] load: " + ex.Message); }
        }

        public static bool Is(string zone, string key)
        { EnsureLoaded(); return _favs.Contains(zone + "/" + key); }

        public static bool Is(SceneModelInfo m) =>
            m != null && IsVisibleFavorite(SceneModelLibrary.Representative(m));

        private static bool IsVisibleFavorite(SceneModelInfo model)
        {
            View();
            return _view.Contains(model);
        }

        /// <summary>Marca/desmarca un modelo como favorito y persiste.</summary>
        public static void Toggle(SceneModelInfo m)
        {
            if (m == null) return;
            EnsureLoaded();
            m = SceneModelLibrary.Representative(m);
            if (!Is(m)) _favs.Add(m.Zone + "/" + m.Key);
            else {WritePreset(m,null);_favs.RemoveWhere(key =>
            {
                int i = key.IndexOf('/');
                return i > 0 && SceneModelLibrary.Representative(
                    SceneModelLibrary.FindExactModel(key.Substring(0, i), key.Substring(i + 1))) == m;
            });}
            Revision++;
            _view = null;
            Save();
        }

        private static string PresetKey(SceneModelInfo m)=>"crb.finish."+SceneFinish.Id(SceneModelLibrary.Representative(m));
        private static Dictionary<string,SceneFinish.Style> _looks;
        private static string LooksPath=>Path.ChangeExtension(FilePath,"styles.json");
        private static Dictionary<string,SceneFinish.Style> Looks
        {
            get{
                if(_looks!=null)return _looks;
                try{
                    if(File.Exists(LooksPath))_looks=System.Text.Json.JsonSerializer.Deserialize<Dictionary<string,SceneFinish.Style>>(File.ReadAllText(LooksPath));
                }catch(Exception e){ModEntry.LogErrorOnce("Favorites.Read",e);}
                return _looks??=new();
            }
        }
        private static void WritePreset(SceneModelInfo m,SceneFinish.Style style)
        {
            var copy=new Dictionary<string,SceneFinish.Style>(Looks){[PresetKey(m)]=style};
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllText(LooksPath+".tmp",System.Text.Json.JsonSerializer.Serialize(copy));
            File.Move(LooksPath+".tmp",LooksPath,true);
            _looks=copy;
        }
        internal static SceneFinish.Style Preset(SceneModelInfo m)
        {
            if(m==null || !Is(m))return null;
            string key=PresetKey(m);
            if(Looks.TryGetValue(key,out var style))return style;
            // Migrate a legacy appearance once. An explicit null marks a removed favorite.
            Looks[key]=null;
            try{
                var saved=UnityEngine.PlayerPrefs.GetString(key,"");
                if(saved.Length>0)Looks[key]=System.Text.Json.JsonSerializer.Deserialize<SceneFinish.Style>(saved);
            }catch(Exception e){ModEntry.LogErrorOnce("Favorites.Legacy",e);}
            return Looks[key];
        }
        internal static bool Remember(PlacedSceneModel p)
        {
            var m=SceneModelLibrary.FindExactModel(p.Zone,p.Key)??SceneModelLibrary.FindModel(p.Zone,p.Key);
            if(m==null)return false;
            WritePreset(m,new SceneFinish.Style(p.Finish,p.TintRgb));
            if(!Is(m))Toggle(m);
            Revision++;
            return true;
        }
        public static int Count => View().Count;

        /// <summary>Todos los modelos favoritos que existen en el catálogo (ordenados).</summary>
        public static List<SceneModelInfo> All() => new List<SceneModelInfo>(View());

        internal static IReadOnlyList<SceneModelInfo> View()
        {
            EnsureLoaded();
            int revision = SceneModelLibrary.AggregateRevision;
            if (_view != null && revision == _viewRevision) return _view;
            var list = new List<SceneModelInfo>();
            foreach (var ck in _favs)
            {
                int i = ck.IndexOf('/');
                if (i <= 0) continue;
                var info = SceneModelLibrary.FindModel(ck.Substring(0, i), ck.Substring(i + 1));
                info = SceneModelLibrary.Representative(info);
                if (info != null && !list.Contains(info)) list.Add(info);
            }
            list.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            _view = list;
            _viewRevision = revision;
            return _view;
        }

        private static void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllLines(FilePath+".tmp", new List<string>(_favs).ToArray());
                File.Move(FilePath+".tmp",FilePath,true);
            }
            catch (Exception ex) { _favs=null;_view=null;MelonLogger.Warning("[SceneFavorites] save: " + ex.Message);throw; }
        }
    }
}
