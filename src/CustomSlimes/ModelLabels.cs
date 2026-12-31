using System;
using System.Collections.Generic;
using SlimeCorralSpawn.SceneBuilder;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static class ModelLabels
    {
        static readonly Dictionary<SceneModelInfo,string> names=new();
        static readonly Dictionary<SceneModelInfo,AsyncOperationHandle<string>> waiting=new();
        static Loc.Lang? language;
        static Locale locale;
        internal static void Clear(){names.Clear();waiting.Clear();locale=null;language=null;}
        internal static string Get(SceneModelInfo model){
            string fallback=model.DisplayName;
            try{
                if(language!=Loc.Current){
                    Clear();
                    string code=Loc.Current.ToString().ToLowerInvariant();
                    foreach(var candidate in LocalizationSettings.AvailableLocales.Locales){
                        string id=candidate.Identifier.Code;
                        if(id.Equals(code,StringComparison.OrdinalIgnoreCase) || id.StartsWith(code+"-",StringComparison.OrdinalIgnoreCase)){
                            locale=candidate;break;
                        }
                    }
                    language=Loc.Current;
                }
                if(!locale)return fallback;
                if(names.TryGetValue(model,out var known))return known??fallback;
                if(!waiting.TryGetValue(model,out var op)){
                    var sample=model.Sample;
                    if(sample==null)return fallback;
                    var type=sample.GetComponent<Il2Cpp.Identifiable>()?.identType;
                    var label=type?.LocalizedName;
                    if(label==null){names[model]=null;return fallback;}
                    op=LocalizationSettings.StringDatabase.GetLocalizedStringAsync(label.TableReference,
                        label.TableEntryReference,locale,FallbackBehavior.DontUseFallback,Array.Empty<Il2CppSystem.Object>());
                    waiting[model]=op;
                }
                if(!op.IsValid()){waiting.Remove(model);return fallback;}
                if(!op.IsDone)return fallback;
                waiting.Remove(model);
                string s=op.Result;
                if(string.IsNullOrWhiteSpace(s) || s.StartsWith("No translation",StringComparison.OrdinalIgnoreCase))s=null;
                names[model]=s;
                return s??fallback;
            }catch(Exception ex){
                waiting.Remove(model);names[model]=null;
                ModEntry.LogErrorOnce("Models.Locale",ex);
                return fallback;
            }
        }
    }
}
