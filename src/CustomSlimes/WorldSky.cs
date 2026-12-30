using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using HD = UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static class WorldSky
    {
        private static Camera _camera;
        private static HD _hd;
        private static Volume _volume;
        private static VolumeProfile _profile;
        private static SRSky _sky;

        private static int _mask;
        private static (int,int,int,int,int,int,int)? _last;
        private static HDAdditionalLightData _sun,_moon;
        private static float _sunBase,_moonBase;
        private static Color _cloudBase,_cloud;
        private static bool _cloudActive;
        private static int CloudId=>Il2CppMonomiPark.SlimeRancher.VFX.Weather.CloudVFXControl.cloudTintPropertyID;
        internal static void LateClouds()
        {
            if(_cloudActive)Shader.SetGlobalColor(CloudId,_cloud);
        }
        private static void SetCloud(int rgb)
        {
            if(rgb!=0)
            {
                if(!_cloudActive)_cloudBase=Shader.GetGlobalColor(CloudId);
                _cloudActive=true;
                var tint=SlimeLibrary.ColorOf(rgb).linear;
                // Preserve hue when the weather shader attenuates the global tint.
                _cloud=new Color(tint.r*1.65f,tint.g*1.65f,tint.b*1.65f,1);
                LateClouds();
            }
            else if(_cloudActive){Shader.SetGlobalColor(CloudId,_cloudBase);_cloudActive=false;}
        }
        private static void Diameter(ref HDAdditionalLightData light,ref float initial,HDAdditionalLightData current,int percent)
        {
            if(light!=current || percent<=0)
            {
                if(light!=null)light.angularDiameter=initial;
                light=null;
            }
            if(current==null || percent<=0)return;
            if(light==null){light=current;initial=light.angularDiameter;}
            float target=Mathf.Max(.01f,initial)*Mathf.Clamp(percent,25,300)/100f;
            if(Mathf.Abs(light.angularDiameter-target)>.0001f)light.angularDiameter=target;
        }
        private const int Layer = 29;

        internal static void Apply(Camera cam, int rgb)
        {
            if (cam == null) return;
            if (_camera != cam)
            {
                Restore();
                _camera=cam;

                _hd=cam.GetComponent<HD>();
                if(_hd!=null) _mask=_hd.volumeLayerMask;
            }
            var z=OceanWorlds.Environment;
            if(_hd!=null)_hd.volumeLayerMask=_mask|(1<<Layer);
            var controller=Il2CppMonomiPark.SlimeRancher.VFX.World.SunMoonController.Instance;
            Diameter(ref _sun,ref _sunBase,controller?._sunLightData,z?.SunSize??0);
            Diameter(ref _moon,ref _moonBase,controller?._moonLightData,z?.MoonSize??0);
            SetCloud(z?.CloudTint??0);
            Configure(rgb);
        }

        private static void Configure(int rgb)
        {
            var env=OceanWorlds.Environment;
            int sea=env?.WorldSea??0,sun=env?.SunTint??0,moon=env?.MoonTint??0,cloud=env?.CloudTint??0;
            var key=(rgb,sea,sun,moon,cloud,env?.SunSize??0,env?.MoonSize??0);
            bool active=key!=default;
            if(_volume!=null)_volume.enabled=active;
            if(!active){_last=null;return;}
            if(_last==key && _volume!=null)return;
            if(_volume==null)
            {
                var root=new GameObject("CRB.WorldSky");
                root.layer=Layer;
                _volume=root.AddComponent<Volume>();
                _profile=ScriptableObject.CreateInstance<VolumeProfile>();
                _sky=_profile.Add<SRSky>(false);
                _volume.sharedProfile=_profile;
                _volume.priority=5000;
                _volume.isGlobal=true;
            }
            _volume.enabled=true;
            static void Paint(ColorParameter p,int value)
            {
                p.overrideState=value!=0;
                if(value!=0)p.Override(SlimeLibrary.ColorOf(value).linear);
            }
            Paint(_sky.SunSkyColor,sun);Paint(_sky.SunGlowColor,sun);
            Paint(_sky.MoonColor,moon);Paint(_sky.MoonGlowColor,moon);
            _sky.TopColor.overrideState=_sky.MiddleColor.overrideState=_sky.BottomColor.overrideState=_sky.DistantColor.overrideState=rgb!=0;
            _sky.SunGlowSize.overrideState=key.Item6>0;
            _sky.MoonGlowSize.overrideState=key.Item7>0;
            if(key.Item6>0)_sky.SunGlowSize.Override(Mathf.Lerp(_sky.SunGlowSize.min,_sky.SunGlowSize.max,key.Item6/300f));
            if(key.Item7>0)_sky.MoonGlowSize.Override(Mathf.Lerp(_sky.MoonGlowSize.min,_sky.MoonGlowSize.max,key.Item7/300f));
            _sky._hashCodeCached=false;
            if(_ocean==null && sea!=0)_ocean=_profile.Add<Il2CppMonomiPark.SlimeRancher.VFX.OceanColor>(false);
            if(_ocean!=null){
                Paint(_ocean.colorNear,sea);Paint(_ocean.colorFar,sea);Paint(_ocean.colorWave,sea);
                _ocean._hashCodeCached=false;
            }
            if(rgb!=0)
            {
                var color=SlimeLibrary.ColorOf(rgb).linear;
                _sky.TopColor.Override(color*.75f);
                _sky.MiddleColor.Override(Color.Lerp(color,Color.white,.14f));
                _sky.BottomColor.Override(Color.Lerp(color,Color.white,.46f));
                _sky.DistantColor.Override(Color.Lerp(color,Color.white,.38f));
            }
            _last=key;
        }

        internal static void RenderPreview(Camera view,HD hd,HD main,int rgb)
        {
            bool ranch=OceanWorlds.InWorld;
            int mask=main==null?1:(int)main.volumeLayerMask;
            hd.volumeLayerMask=ranch?(_mask & ~(1<<Layer)):mask|(1<<Layer);
            try
            {
                if(!ranch)Configure(rgb);
                OceanWorlds.ShowSea(!ranch);
                view.Render();
            }
            finally
            {
                OceanWorlds.ShowSea(ranch);
                if(!ranch && _volume!=null)_volume.enabled=false;
            }
        }

        private static Il2CppMonomiPark.SlimeRancher.VFX.OceanColor _ocean;
        internal static void Restore()
        {
            SetCloud(0);
            Diameter(ref _sun,ref _sunBase,null,0);
            Diameter(ref _moon,ref _moonBase,null,0);
            if(_ocean!=null)Object.Destroy(_ocean);
            _ocean=null;
            if(_hd!=null)_hd.volumeLayerMask=_mask;
            if(_volume!=null){_volume.enabled=false;Object.Destroy(_volume.gameObject);}
            if(_sky!=null)Object.Destroy(_sky);
            if(_profile!=null)Object.Destroy(_profile);
            _sky=null;_profile=null;_volume=null;_last=null;
            _hd = null;
            _camera = null;
        }
    }
}
