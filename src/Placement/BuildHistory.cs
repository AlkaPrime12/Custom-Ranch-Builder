using System;
using System.Collections.Generic;
using SlimeCorralSpawn.Plots;
using SlimeCorralSpawn.SceneBuilder;
using SlimeCorralSpawn.SaveData;
using SlimeCorralSpawn.UI;
using UnityEngine;

namespace SlimeCorralSpawn.Placement
{
    // Scope only synchronous player actions. Loads, expansion imports and retries never enter history.
    internal sealed class BuildHistory : IDisposable
    {
        private static BuildHistory active;
        private readonly ModSaveData save;
        private readonly string label;
        private readonly int plots,structures,polygons,strokes,models;
        private BuildHistory(string name)
        {
            save=ModDataManager.GetCurrentData();label=name;
            plots=save.Plots.Count;structures=save.Structures.Count;polygons=save.Polygons.Count;
            strokes=save.Strokes.Count;models=save.SceneModels.Count;
        }
        internal static BuildHistory Begin(string label)
        {
            if(active!=null || !ModDataManager.HasLoadedSlot())return null;
            return active=new BuildHistory(label);
        }
        private static List<T> Added<T>(List<T> items,int from)=>items.Count>from?items.GetRange(from,items.Count-from):new();
        public void Dispose()
        {
            if(active!=this)return;
            active=null;
            var delta=new ModSaveData{
                Plots=Added(save.Plots,plots),Structures=Added(save.Structures,structures),
                Polygons=Added(save.Polygons,polygons),Strokes=Added(save.Strokes,strokes),SceneModels=Added(save.SceneModels,models)
            };
            if(delta.Plots.Count+delta.Structures.Count+delta.Polygons.Count+delta.Strokes.Count+delta.SceneModels.Count==0)return;
            Record(label,delta,false);
        }
        internal static void Removed(PlotSaveEntry plot)
        {
            if(plot!=null)Record(Loc.Native("Quitar parcela","Remove plot"),new ModSaveData{Plots=new(){plot}},true);
        }
        internal static void Removed(StructureSaveEntry part)
        {
            if(part!=null)Record(Loc.Native("Quitar pieza","Remove part"),new ModSaveData{Structures=new(){part}},true);
        }
        internal static void RemoveGroup(IEnumerable<string> ids, string label = null)
        {
            if (!ModDataManager.HasLoadedSlot()) return;
            using var edit = ModDataManager.BeginSceneEdit();
            var removed = ModDataManager.TakeSelection(new HashSet<string>(ids, StringComparer.Ordinal));
            foreach (var e in removed.Structures) StructureManager.DeleteStructure(e.UniqueId, false);
            foreach (var e in removed.SceneModels) SceneBuilderManager.RemoveFromWorld(e.UniqueId);
            SceneSelection.Clear();
            if (label != null && removed.Structures.Count + removed.SceneModels.Count > 0)
                Record(label, removed, true);
        }

        private static void Record(string name,ModSaveData delta,bool deleted)
        {
            var slot=ModDataManager.CurrentSlotId;
            bool Valid()=>ModDataManager.HasLoadedSlot() && slot==ModDataManager.CurrentSlotId;
            void Remove()
            {
                if(!Valid())return;
                using var edit = ModDataManager.BeginSceneEdit();
                var current=ModDataManager.GetCurrentData();
                foreach(var e in delta.Plots){
                    var plot=PlotData.Find(e.UniqueId);
                    if(plot?.LinkedObject!=null){
                        GrassHider.RestoreFor(plot.LinkedObject);
                        GrassFlatten.RemoveFor(plot.LinkedObject);
                        UnityEngine.Object.Destroy(plot.LinkedObject);
                    }
                    PlotData.Unregister(e.UniqueId);
                    current.Plots.RemoveAll(x=>x.UniqueId==e.UniqueId);
                }
                var ids = new HashSet<string>(StringComparer.Ordinal);
                if (delta.Polygons.Count > 0) {
                    foreach (var e in delta.Polygons) ids.Add(e.UniqueId);
                    PolygonTool.RemoveFromWorld(ids);
                    current.Polygons.RemoveAll(x => x != null && ids.Contains(x.UniqueId));
                    ids.Clear();
                }
                if (delta.Strokes.Count > 0) {
                    foreach (var e in delta.Strokes) ids.Add(e.UniqueId);
                    FreeDrawTool.RemoveFromWorld(ids);
                    current.Strokes.RemoveAll(x => x != null && ids.Contains(x.UniqueId));
                    ids.Clear();
                }
                foreach (var e in delta.Structures) ids.Add(e.UniqueId);
                foreach (var e in delta.SceneModels) ids.Add(e.UniqueId);
                RemoveGroup(ids);
                ModDataManager.QueueSceneSave();
            }
            void Restore()
            {
                if(!Valid())return;
                using var edit = ModDataManager.BeginSceneEdit();
                var current=ModDataManager.GetCurrentData();
                foreach(var e in delta.Plots)
                    if(!current.Plots.Exists(x=>x.UniqueId==e.UniqueId)){current.Plots.Add(e);PlotData.RegisterFromSave(e);}
                foreach(var e in delta.Structures)
                    if(StructureManager.GetSnapshot(e.UniqueId)==null){ModDataManager.SaveStructure(e, true);StructureManager.RegisterFromSave(e);}
                foreach(var e in delta.Polygons)
                    if(!current.Polygons.Exists(x=>x.UniqueId==e.UniqueId)){current.Polygons.Add(e);PolygonTool.RegisterFromSave(e);}
                foreach(var e in delta.Strokes)
                    if(!current.Strokes.Exists(x=>x.UniqueId==e.UniqueId)){current.Strokes.Add(e);FreeDrawTool.RegisterFromSave(e);}
                foreach(var e in delta.SceneModels)
                    if(SceneBuilderManager.FindPlacedInternal(e.UniqueId)==null){ModDataManager.SaveSceneModel(e.Copy());SceneBuilderManager.RegisterFromSave(e);}
                if(delta.SceneModels.Count>0)SceneBuilderManager.RequestSpawnRebuild();
                ModDataManager.QueueSceneSave();
            }
            if(deleted)UndoStack.PushCustom(name,Restore,Remove);
            else UndoStack.PushCustom(name,Remove,Restore);
            ModDataManager.QueueSceneSave();
        }
    }
}
