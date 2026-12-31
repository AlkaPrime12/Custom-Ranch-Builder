using System;
using SlimeCorralSpawn.SceneBuilder;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class WorldChart
    {
        // Source biomes travel with a placed model, including in a mixed custom world.
        internal static int BiomeColor(string zone,string material,bool turf){
            string key=(material+" "+zone).ToLowerInvariant();
            if(key.Contains("glacier")||key.Contains("powderfall")||key.Contains("snow")||key.Contains("boreal"))
                return turf?0x9ad9d4:0xb8c9e2;
            if(key.Contains("magma")||key.Contains("ember")||key.Contains("volcan"))
                return turf?0xafbe71:0xa77889;
            if(key.Contains("gorge")||key.Contains("bluffs")||key.Contains("desert"))
                return turf?0xc1cf80:0xc49a91;
            if(key.Contains("strand")||key.Contains("starlight"))
                return turf?0x46b5b4:0x9995c3;
            if(key.Contains("jungle")||key.Contains("moss"))
                return turf?0x58bb91:0x948eb0;
            if(key.Contains("labyrinth")||key.Contains("dreamland"))
                return turf?0x63c6b5:0x9e99c1;
            if(key.Contains("conservatory"))return turf?0x8ecf89:0xb4a6bf;
            return turf?0x77cf97:0xb1acce;
        }
        internal enum Surface { Normal, Snow, Ice, Prism, Aurora, Carousel, Slab, CoolRock, Sand, SandTransition, WetSand, WetTransition, Moss, Flower }
        internal static int Bloom(string name,int[] samples){
            if(name.Contains("gold")||name.Contains("yellow")||name.Contains("sunflower"))return 0xffd36b;
            if(name.Contains("indigo")||name.Contains("purple"))return 0xb398ff;
            if(name.Contains("pink")||name.Contains("coral"))return 0xff92ba;
            if(name.Contains("blue")||name.Contains("starbloom"))return 0x74dafa;
            if(name.Contains("magma")||name.Contains("fire")||name.Contains("orange"))return 0xff9162;
            int best=0,petal=0xffadc4;
            if(samples!=null)foreach(int c in samples){
                int r=c>>16,g=c>>8&255,b=c&255;
                int score=Math.Max(r,b)-g+Math.Max(r,b)/2;
                if(score>best && Math.Max(r,b)>128 && Math.Max(r,b)>g+12){best=score;petal=c;}
            }
            return Blend(petal,0xfff5cf,.14f);
        }
        internal static bool Sandy(Surface s)=>s is Surface.Sand or Surface.SandTransition or Surface.WetSand or Surface.WetTransition;
        internal static bool Transition(Surface s)=>s is Surface.SandTransition or Surface.WetTransition;
        internal static Surface SandKind(string key){
            if(string.IsNullOrEmpty(key))return Surface.Normal;
            if(!(key.Contains("sand")||key.Contains("dune")||key.Contains("beach")||key.Contains("shoreline")))return Surface.Normal;
            if(key.Contains("sandstone")||key.Contains("sand_stone")||key.Contains("coral")||key.Contains("fencesand")||
                key.Contains("spout")||key.Contains("splash")||key.Contains("tree")||key.Contains("palm")||
                key.Contains("flower")||key.Contains("bush")||key.Contains("tuft")||key.Contains("crystal"))return Surface.Normal;
            bool fade=key.Contains("transit")||key.Contains("blend")||key.Contains("_trans")||key.Contains("border");
            if(key.Contains("wet"))return fade?Surface.WetTransition:Surface.WetSand;
            return fade?Surface.SandTransition:Surface.Sand;
        }
        internal static Surface TerrainKind(string zone,string key){
            // Strand shares rockLayered meshes with Fields. Only the beach variant is sand.
            if(zone?.Contains("Strand",StringComparison.OrdinalIgnoreCase)==true &&
                key.Contains("rocklayered",StringComparison.OrdinalIgnoreCase))
                return key.Contains("wet",StringComparison.OrdinalIgnoreCase)?Surface.WetSand:Surface.Sand;
            return Identify(key);
        }
        internal static Surface Identify(string key){
            if(key.Contains("aurora")&&(key.Contains("tree")||key.Contains("pine")))return Surface.Aurora;
            if(key.Contains("carousel")&&key.Contains("prism"))return Surface.Carousel;
            if(key.Contains("shardpile")||key.Contains("prismaticcrystal"))return Surface.Prism;
            if(key.Contains("snow")||key.Contains("powdercap")||key.Contains("frostpile"))return Surface.Snow;
            if(key.Contains("iceshard")||key.Contains("ice_shard")||key.Contains("icecube")||
                key.Contains("icicle")||key.Contains("icecrystal")||key.Contains("crystalice"))return Surface.Ice;
            if(key.Contains("labyblock_block")||key.Contains("labyblock_cube")||key.Contains("labyrinthplatform"))return Surface.Slab;
            if(key.Contains("bluerock")||key.Contains("rockblue")||key.Contains("icerock")||key.Contains("rockice"))return Surface.CoolRock;
            var sand=SandKind(key);
            if(Sandy(sand))return sand;
            if(key.Contains("moss")&&!key.Contains("statue"))return Surface.Moss;
            if((key.Contains("flower")||key.Contains("blossom")||key.Contains("bloom")||key.Contains("daisy")||
                key.Contains("tulip")||key.Contains("orchid")||key.Contains("lily"))&&!key.Contains("tree")&&
                !key.Contains("pillow")&&!key.Contains("lamp")&&!key.Contains("standie"))return Surface.Flower;
            return Surface.Normal;
        }
        internal static bool IsCrystal(string key)=>key.Contains("crystal") || key.Contains("iceshard") || key.Contains("icicle") ||
            key.Contains("ice_shard") || key.Contains("icecube") || key.Contains("radiantshard") ||
            key.Contains("prismshard") || key.Contains("quartz") || key.Contains("ice_shatter");
        internal static bool IceCrown(string key)=>!key.Contains("aurora") && (key.Contains("icetree") ||
            key.Contains("boreal") || key.Contains("bluepine"));
        internal static int MineralColor(string key){
            if(key.Contains("shardpile"))return 0x77defb;
            if(key.Contains("amber"))return 0xffc16f;
            if(key.Contains("amethyst")||key.Contains("purple"))return 0xb299f7;
            if(key.Contains("pink")||key.Contains("rose"))return 0xf18cbe;
            if(key.Contains("emerald")||key.Contains("green"))return 0x5fe2bc;
            return 0x56d4ff;
        }
        internal static int SurfaceTint(Surface type,int sample){
            int r=sample>>16&255,g=sample>>8&255,b=sample&255;
            return type switch {
                Surface.Moss=>Blend(0x499f79,g>r&&g>b?sample:0x74bb78,.36f),
                Surface.Sand or Surface.SandTransition=>Blend(0xffc887,r>g&&g>b&&r>155?sample:0xffdeaa,.23f),
                Surface.WetSand or Surface.WetTransition=>Blend(0xd99772,r>g&&g>b&&r>115?sample:0xe6ac81,.26f),
                Surface.Snow=>Blend(0xe7f5ff,b>=r?sample:0xbad3ff,.14f),
                Surface.Ice=>Blend(0x49d4ff,b>r+32?sample:0xa4f6ff,.22f),
                Surface.Prism=>0x77defb,
                Surface.Carousel=>Blend(0x6961c9,b>g+12?sample:0xa69eff,.27f),
                Surface.Slab=>0x8996b8,
                Surface.CoolRock=>Blend(0x658acb,b>r?sample:0xa2b9de,.36f),
                _=>sample
            };
        }

        // Hill overlays are often grey masks over a separate meadow ramp.
        internal static int MeadowTone(int biome,int sample){
            int r=sample>>16&255,g=sample>>8&255,b=sample&255;
            if(g<72 || g-r<24 || b>g+12)return biome;
            return Blend(biome,sample,.58f);
        }

        // SceneFinish grades the albedo and the shader ramp separately. Applying
        // full lightness to both clips every mineral tint at either slider end.
        internal static int MineralTone(int sample,int pigment,ToneShift shift,bool summit){
            int r=sample>>16&255,g=sample>>8&255,b=sample&255;
            if(Math.Max(r,Math.Max(g,b))-Math.Min(r,Math.Min(g,b))<18)
                sample=Blend(sample,pigment,.72f);
            int ramp=(shift with{Lightness=0}).Rgb(sample);
            if(shift.Lightness==0)return ramp;
            int albedo=shift.Rgb(sample);
            return Blend(ramp,albedo,summit?.12f:shift.Lightness>0?.68f:.24f);
        }

        internal static int[] MineralPattern(int[] original,int pigment,ToneShift shift,bool summit){
            if(original==null)return null;
            // A source texture may also be in use by an unpainted placement.
            var samples=new int[original.Length];
            for(int i=0;i<samples.Length;i++)samples[i]=MineralTone(original[i],pigment,shift,summit);
            return samples;
        }

        // A warm secondary tint is common on two-tone rock shaders. Prefer
        // the blue albedo only when it dominates the usable color samples.
        internal static int RockAlbedo(int shade,int[] pattern){
            if(pattern==null || (shade>>16)<=(shade&255)+20)return shade;
            int count=0,cool=0,r=0,g=0,b=0;
            foreach(int color in pattern){
                int red=color>>16&255,green=color>>8&255,blue=color&255;
                if(Math.Max(red,Math.Max(green,blue))<36)continue;
                count++;
                if(blue<red+22 || blue<green-10)continue;
                cool++;r+=red;g+=green;b+=blue;
            }
            if(cool<4 || cool*2<=count)return shade;
            return Blend(0x99a2cc,(r/cool)<<16|(g/cool)<<8|b/cool,.78f);
        }

        // Average the visible crown by elevation, not by the trunk's color.
        internal static int AuroraColor(float height){
            float t=Math.Clamp(height,0,1);
            return t<.5f?Blend(0x62d997,0xe2f7c2,t*2):Blend(0xe2f7c2,0xf473bb,t*2-1);
        }

        // Keep colored shader/texture signals. A mixed trunk/leaves atlas often averages
        // to brown, and an ice shader can carry a nearly grey base texture.
        internal static int NaturalColor(int basis,int sampled,bool iceTree,bool crystal,bool turf){
            int r=sampled>>16&255,g=sampled>>8&255,b=sampled&255;
            int high=Math.Max(r,Math.Max(g,b)),low=Math.Min(r,Math.Min(g,b));
            if(iceTree){
                if(b<=r+16||b<g-12)return basis;
                return Blend(basis,sampled,.48f);
            }
            if(crystal)return high-low<35||high<100?basis:Blend(basis,sampled,.6f);
            if(turf)return high-low<24||high<72?basis:Blend(basis,sampled,.78f);
            return sampled;
        }
    }
}
