using UnityEngine;
using HD = UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData;
using Object = UnityEngine.Object;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class WorldPortals
    {
        private static Camera _view;
        private static HD _viewHd;
        private static RenderTexture _surface;
        private static Material _glass;
        private static float _nextView;
        private static bool _failed;

        private static void ReleaseView()
        {
            if (_view != null) { _view.targetTexture=null; Object.Destroy(_view.gameObject); }
            if (_surface != null) { _surface.Release(); Object.Destroy(_surface); }
            if (_glass != null) Object.Destroy(_glass);
            _glass=null; _view=null; _viewHd=null; _surface=null; _failed=false;
        }

        private static void View(Door entry, Door exit, float now)
        {
            if (SaveData.StartupTrace.Warming || _failed || now < _nextView) return;
            _nextView=now+.1f;
            var cam=ModEntry.GetMainCamera();
            if(cam==null)return;
            var eye=cam.transform.position;
            var local=entry.Face.InverseTransformPoint(eye);
            if(local.z<.08f || local.sqrMagnitude>22f*22f ||
                Vector3.Dot(cam.transform.forward,entry.Anchor+Vector3.up*(Height*.5f)-eye)<0f) return;
            try
            {
                if(_view==null)
                {
                    var shader=Shader.Find("HDRP/Unlit") ?? Shader.Find("Unlit/Texture");
                    if(shader==null)throw new System.InvalidOperationException("No portal shader.");
                    _glass=new Material(shader);
                    if(_glass.HasProperty("_UnlitExposureWeight"))_glass.SetFloat("_UnlitExposureWeight",0);
                    _surface=new RenderTexture(576,800,24);
                    _surface.filterMode=FilterMode.Bilinear;
                    _surface.wrapMode=TextureWrapMode.Clamp;
                    _surface.Create();
                    _glass.mainTexture=_surface;
                    if(_glass.HasProperty("_UnlitColorMap"))_glass.SetTexture("_UnlitColorMap",_surface);
                    if(_glass.HasProperty("_UnlitColor"))_glass.SetColor("_UnlitColor",Color.white);
                    _view=new GameObject("CRB.PortalView").AddComponent<Camera>();
                    _view.enabled=false;
                    _viewHd=_view.gameObject.AddComponent<HD>();
                    _viewHd.volumeAnchorOverride=_view.transform;
                    _view.targetTexture=_surface;
                    _view.useOcclusionCulling=false;
                    _view.allowMSAA=false;
                }
                _view.cullingMask=cam.cullingMask & ~(1<<5);
                _view.clearFlags=cam.clearFlags;
                _view.backgroundColor=cam.backgroundColor;
                var mainHd=cam.GetComponent<HD>();
                if(mainHd!=null){_viewHd.clearColorMode=mainHd.clearColorMode;_viewHd.backgroundColorHDR=mainHd.backgroundColorHDR;}
                // Project through the exit rectangle. The near plane clips the reverse screen.
                var point=new Vector3(-local.x,local.y,-local.z);
                _view.transform.SetPositionAndRotation(exit.Face.TransformPoint(point),exit.Face.rotation);
                float near=local.z+.11f, scale=near/local.z;
                _view.nearClipPlane=near;
                _view.farClipPlane=900f;
                _view.projectionMatrix=Matrix4x4.Frustum((-Width*.5f-point.x)*scale,(Width*.5f-point.x)*scale,
                    -point.y*scale,(Height-point.y)*scale,near,900f);
                WorldSky.RenderPreview(_view,_viewHd,mainHd,_target.WorldSky);
                entry.Screen.sharedMaterial=_glass;
                entry.Screen.SetPropertyBlock(null);
                _nextView=now+(Time.unscaledDeltaTime>.025f ? .15f : .066f);
            }
            catch(System.Exception ex)
            {
                _failed=true;
                ModEntry.LogErrorOnce("Portal.View",ex);
            }
        }
    }
}
