using System;
using System.IO;
using Starlight.UI;
using Il2CppTMPro;
using UnityEngine.TextCore.LowLevel;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static class MenuFonts
    {
        static readonly FontTheme[] themes=new FontTheme[6];
        static FontTheme Extend(FontTheme native,TMP_FontAsset face){
            if(native?.DefaultFont==null)return new FontTheme{DefaultFont=face};
            var copy=UnityEngine.Object.Instantiate(native.DefaultFont);
            copy.hideFlags=UnityEngine.HideFlags.HideAndDontSave;
            var fallbacks=new Il2CppSystem.Collections.Generic.List<TMP_FontAsset>();
            fallbacks.Add(face);
            if(copy.fallbackFontAssetTable!=null)foreach(var font in copy.fallbackFontAssetTable)
                if(font!=null)fallbacks.Add(font);
            copy.fallbackFontAssetTable=fallbacks;
            return new FontTheme{DefaultFont=copy};
        }
        internal static FontTheme ForLanguage(FontTheme native){
            var lang=Loc.Current;
            if(lang==Loc.Lang.EN)return native;
            int i=(int)lang;
            if(themes[i]?.DefaultFont)return themes[i];
            string probe=lang switch{
                Loc.Lang.RU=>"ЯяёЖЩьы",Loc.Lang.ZH=>"模型设置世界",
                Loc.Lang.ES=>"áéíñú¿",Loc.Lang.PT=>"ãçêõ",_=>"éàçèœ"
            };
            try{
                if(native?.DefaultFont && native.DefaultFont.HasCharacters(probe))return native;
                var dir=Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
                string[] choices=lang==Loc.Lang.ZH?new[]{"msyhbd.ttc","msyh.ttc","simsun.ttc"}:
                    lang==Loc.Lang.RU?new[]{"ariblk.ttf","segoeuib.ttf","arialbd.ttf"}:
                    new[]{"seguisb.ttf","arialbd.ttf","segoeui.ttf"};
                foreach(var file in choices){
                    var path=Path.Combine(dir,file);
                    if(!File.Exists(path))continue;
                    TMP_FontAsset face=null;
                    try{face=TMP_FontAsset.CreateFontAsset(path,0,48,6,GlyphRenderMode.SDFAA,1024,1024,AtlasPopulationMode.DynamicOS,true);}
                    catch(Exception e){ModEntry.LogErrorOnce("Menu.OSFont."+lang,e);}
                    if(!face)continue;
                    if(face.HasCharacter(probe[0],false,true) && face.HasCharacter('A',false,true)){
                        face.hideFlags=UnityEngine.HideFlags.HideAndDontSave;
                        return themes[i]=Extend(native,face);
                    }
                    UnityEngine.Object.Destroy(face);
                }
            }catch(Exception e){ModEntry.LogErrorOnce("Menu.Font."+lang,e);}
            try{
                var os=UnityEngine.Font.CreateDynamicFontFromOSFont(lang==Loc.Lang.ZH?"Microsoft YaHei":"Segoe UI",48);
                if(os){
                    var face=TMP_FontAsset.CreateFontAsset(os);
                    if(face && face.HasCharacter(probe[0],false,true) && face.HasCharacter('A',false,true)){
                        os.hideFlags=face.hideFlags=UnityEngine.HideFlags.HideAndDontSave;
                        return themes[i]=Extend(native,face);
                    }
                    if(face)UnityEngine.Object.Destroy(face);
                    UnityEngine.Object.Destroy(os);
                }
            }catch(Exception e){ModEntry.LogErrorOnce("Menu.DynamicFont."+lang,e);}
            return native;
        }
    }
}
