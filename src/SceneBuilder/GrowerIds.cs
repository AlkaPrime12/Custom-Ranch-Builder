#nullable disable
using System;

namespace SlimeCorralSpawn.SceneBuilder
{
    internal static class GrowerIds
    {
        // Prefabs completos en Assets/Actor/Resource del catálogo instalado.
        // Cada variante se coloca por separado, con todos sus hijos y joints vanilla.
        internal static readonly (string Key, string Address)[] Vanilla =
        {
            ("patchBeet01", "78506aad63de44ca38bc6a274813d776"),
            ("patchBeet02", "06a283f1c23a44c05862f16a9e003a23"),
            ("patchBeet02Onion", "8e72c700e4d6c47ce8ee411dd6db4512"),
            ("patchBeet03", "a44975792eadd4fb2ad91f0d94f82631"),
            ("patchBeet03Onion", "cffeebb0cd71640ef901752e768d2b10"),
            ("patchBeet04", "8e15e71e1dfc41f4abfef6a17d4e5e62"),
            ("patchCarrot01", "f4ecfb9e4ed9040da9398b3f31e2f52c"),
            ("patchCarrot02", "21df69c81d3d6402886bfda193142bd2"),
            ("patchCarrot02Onion", "e5e76dd47bbd84d4ba00e47fd863d143"),
            ("patchCarrot03", "e970493e4a1d1407d9ba64b641cf4526"),
            ("patchCarrot03Onion", "668076165bc2840c9aa00ade612b7d25"),
            ("patchCarrot04", "4ae899c705d86384c95c74f9d3e50a52"),
            ("patchLettuce01", "a70acf00d12bc4a4bba4cf443e54bd36"),
            ("patchLettuce02", "3410795fbc0ca9e469d0e6f6f19bec8a"),
            ("patchLettuce03", "97a3914928319a04f89c3b2f5516c8e0"),
            ("patchLettuce04", "8bc86c6e62c14f449965aaf5bba782a3"),
            ("patchOcaoca01", "e25bcaa886c0945a28208236d02dae8d"),
            ("patchOcaoca04", "6f8911ad3cb303b429cec143dd4b6ebd"),
            ("patchOnion01", "041cc00525d523a479c8b46ec2b624b7"),
            ("patchOnion04", "6fb6f3cc5b08006498fc46b5f351fbc4"),
            ("patchParsnip01", "be61ac4eb6e21445f99f57e6f70aeb3c"),
            ("patchParsnip04", "4851e1c92f18d1d4e801253d9380ca99"),
            ("treeCuberry01", "b11fdfa14378b45de81a4aeada44b197"),
            ("treeCuberry02", "70d207d59155c4dcaa418f8d34ed13ab"),
            ("treeCuberry03", "fbbed8ca661de4697ac1612cade97578"),
            ("treeCuberry04", "abec0d43ca2152d4f91104693b361c35"),
            ("treeLemon01", "0658e493196f1db4bb4cf3ae43a8ad6b"),
            ("treeLemon04", "93d1c4a54e733d84a89721981cc431b4"),
            ("treeMango01", "18ba13d7ba4f5467baa5bbec0d1ad082"),
            ("treeMango02", "41c2c76c8e80a4bba823b5544dc6d3ba"),
            ("treeMango03", "081937ad69ae34ecc8142ed37575386a"),
            ("treeMango04", "b5a5ded9b41decd4dba82c62b6a154d0"),
            ("treeMoonflower01", "b469e595643cc3b4b85bfd3c99edb20c"),
            ("treePear01", "79acd91a1b3964347bf90f03264cef07"),
            ("treePear04", "6ed285152373fd040915e21ab8fdbbb0"),
            ("treePogo01", "1db9c366aa340437d959aad7d66477b3"),
            ("treePogo02", "1b42fdffb7bdf430192afb9cbba1b5cd"),
            ("treePogo03", "b504752e519c64a919f8c14a43b2a042"),
            ("treePogo04", "9d72670e267715640925a41762d7f175"),
            ("treePomegranite01", "22823ee7ee7d44a44932ac8c5b6749f8"),
            ("treePomegranite02", "aa6a9359ee5d54c44a5506d21c2580c4"),
            ("treePomegranite03", "e974651e21f390a4789eaf5da731bdd0"),
            ("treePomegranite04", "ac4ff493c418d2643b84760f3115eb13"),
        };

        // Variantes cuyo prefab llega como dependencia de ResourceGrowerList.
        internal static readonly string[] DefinitionOnly =
        {
            "patchOcaoca02",
            "patchOcaoca02Onion",
            "patchOcaoca03",
            "patchOcaoca03Onion",
            "patchParsnip02",
            "patchParsnip03",
            "patchTater01",
            "patchTater02",
            "patchTater02Onion",
            "patchTater03",
            "patchTater03Onion",
            "patchTater04",
            "treeLemon02",
            "treeLemon03",
            "treePear02",
            "treePear03",
            "treePolaricherry01",
            "treePolaricherry02",
            "treePolaricherry03",
            "treePolaricherry04",
        };

        internal const string GrowerListAddress = "efecc4066eed0614ca0a991ec98cb663";

        // Resource nodes are resolved by the game's definition list. They do not
        // have a grower address and must never be baked to a decorative mesh.
        internal const string NodePrefix="node_";
        internal static bool IsNode(string key)=>key!=null && key.Length>NodePrefix.Length &&
            key.StartsWith(NodePrefix,StringComparison.Ordinal);
        internal static string For(string key)
        {
            if(IsNode(key))return key.Length<=64?key:null;
            foreach (var variant in Vanilla)
                if (string.Equals(variant.Key, key, StringComparison.OrdinalIgnoreCase)) return variant.Address;
            return Array.Exists(DefinitionOnly, x => string.Equals(x, key, StringComparison.OrdinalIgnoreCase))
                ? GrowerListAddress : null;
        }
    }
}
