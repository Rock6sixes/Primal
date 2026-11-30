using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using Menu;
using MoreSlugcats;

namespace Primal.Gimmicks
{
    // PRIMAL RIVULET PORTRAIT
    //
    // Replaces the character-select scene art of Rivulet, but ONLY while a Primal slot is mounted
    // (PrimalSlot.IsActive). Third character to get custom art, and still a near-copy of
    // PrimalArtificerScene.cs / PrimalSpearmasterScene.cs rather than a shared generalisation.
    // Those two files carry a note saying the third character is the point to factor all three
    // into one table-driven reskin; that was put to the user when this one was written
    // (2026-11-30) and they chose to copy the pattern once more, to keep two portraits already
    // confirmed working in-game at zero risk. The note stands for whoever adds a fourth.
    //
    // HOW THE GAME BUILDS THESE SCENES (read off reference/GameSource/Menu/MenuScene.cs, not guessed):
    //  - BuildRivuletScene (sceneIDs Slugcat_Rivulet and Slugcat_Rivulet_Cell, folder
    //    "Scenes\Slugcat - Rivulet") builds 4 MenuDepthIllustrations: "Rivulet Background - 4"
    //    (depth 3.6), "Rivulet WaterPipes - 3" (3.1), "Rivulet BkgPlants - 2" (2.8), then the
    //    character layer at 2.7 -- which is "Rivulet Slugcat - 1 - Dark" while the character is
    //    locked, "Rivulet Slugcat - 1b" for the _Cell scene, else "Rivulet Slugcat - 1" -- and
    //    finally "Rivulet FgPlants - 0" (2.1). In flat mode (medium/low quality) it builds one
    //    MenuIllustration instead: "Slugcat - Rivulet Dark - Flat" / "Slugcat - Rivulet - Flat 2"
    //    / "Slugcat - Rivulet - Flat", chosen by the same three-way test.
    //  - BuildRivuletEndScene (End_Rivulet, "Slugcat End - Rivulet") builds 3: "Rivulet Bkg"
    //    (4.5), "Rivulet A" (2.85), "Rivulet B" (2.7, Overlay). Flat: "Rivulet - Flat".
    //  - BuildRivuletAltEndScene (AltEnd_Rivulet, "Slugcat End_B - Rivulet") builds 4: "Rivulet
    //    End Bkg" (4.5), "Rivulet End Rocks" (3.1), "Rivulet End Moon" (3.1, Basic), "Rivulet End
    //    Neurons" (1.8). Flat: "Rivulet End B - Flat".
    //  - BuildRivuletAltEndRobeScene (AltEnd_Rivulet_Robe) shares that same End_B folder and layer
    //    set, but swaps "Rivulet End Moon" for "Rivulet End Moon 2" and the flat for "Rivulet End
    //    B - Flat 2". Both variants are mapped below, which is why two scene IDs point at one folder.
    //  - Every one of those goes through the MenuIllustration constructor, which loads
    //    <folderName>\<fileName>.png via AssetManager.ResolveFilePath (lowercased, searched across
    //    all active mod folders). So this file only has to rewrite (folderName, fileName) on the way
    //    in, and the layer count, depths and parallax all stay exactly as vanilla.
    //  - MenuScene.RefreshPositions then reads positions_ims.txt (positions.txt for non-interactive
    //    scenes) from scene.sceneFolder, one "x, y" line per depth layer. We redirect sceneFolder to
    //    our folder first so OUR positions file is the one applied (all "0, 0": the art is
    //    pre-composed on a 1366x768 canvas). Edit those lines to nudge a layer without touching PNGs.
    //  - MenuDepthIllustration picks its on-screen size by SHADER (its constructor does
    //    size = (texture.width, texture.height / 2) and then, for Basic/Rain only, doubles size.y
    //    back and resets scaleY to 1). So Basic = a plain image drawn 1:1; every other shader
    //    (Normal, Overlay, ...) = a STACKED image, colour over a depth/mask map, drawn at half the
    //    file height. Our art has no depth maps, so PrimalRivuletShaderHook forces Basic on every
    //    Primal layer and every PNG is a plain 1366x768. Shipping doubled 1366x1536 files instead
    //    is what stretched the Artificer portrait 2x once -- don't repeat it.
    //
    // ASSET LAYOUT (inside the installed mod folder):
    //    mods\Primal\scenes\primal rivulet\primal rivulet *.png, positions_ims.txt, positions.txt
    // Regenerate those from the 1024x1024 sources via scripts/build-rivulet-scene.py, which in turn
    // consumes what scripts/kra-extract-layers.py pulls out of the "primal rivulet.kra" master.
    //
    // Gotcha #1 note: the two scene fields read here (sceneID, sceneFolder) go through AccessTools
    // rather than direct access, since the publicized reference DLL can't be trusted about
    // accessibility. The patched methods are resolved by Harmony (not subject to that problem).
    internal static class PrimalRivuletScene
    {
        internal static readonly ManualLogSource Log =
            BepInEx.Logging.Logger.CreateLogSource("PrimalRivuletScene");

        // Vanilla scene folders that belong to the Rivulet portrait.
        private const string VanillaFolderSuffix = "Slugcat - Rivulet";
        private const string VanillaEndFolderSuffix = "Slugcat End - Rivulet";
        private const string VanillaAltEndFolderSuffix = "Slugcat End_B - Rivulet";
        private const string Prefix = "primal rivulet ";

        // scenes\primal rivulet  (AssetManager lowercases the whole path anyway)
        internal static readonly string PrimalFolder =
            "scenes" + Path.DirectorySeparatorChar + "primal rivulet";

        // vanilla layer name -> our file name (no extension). Keys must match vanilla exactly, and
        // together they are an exact bijection with every name the four Build*Scene methods above
        // pass -- no extras, none missed.
        internal static readonly Dictionary<string, string> FileMap = new Dictionary<string, string>
        {
            // Select screen (BuildRivuletScene). The source art's rain is given the WaterPipes slot
            // so it keeps its own parallax depth between the backdrop and the plants, rather than
            // being flattened into the backdrop.
            { "Rivulet Background - 4",       Prefix + "background - 4" },
            { "Rivulet WaterPipes - 3",       Prefix + "waterpipes - 3" },
            { "Rivulet BkgPlants - 2",        Prefix + "bkgplants - 2" },
            { "Rivulet Slugcat - 1",          Prefix + "slugcat - 1" },
            { "Rivulet Slugcat - 1b",         Prefix + "slugcat - 1b" },      // _Cell variant
            { "Rivulet Slugcat - 1 - Dark",   Prefix + "slugcat - 1 - dark" },
            { "Rivulet FgPlants - 0",         Prefix + "fgplants - 0" },
            { "Slugcat - Rivulet - Flat",      Prefix + "flat" },
            { "Slugcat - Rivulet - Flat 2",    Prefix + "flat 2" },
            { "Slugcat - Rivulet Dark - Flat", Prefix + "dark flat" },

            // Story ending (BuildRivuletEndScene). Only 3 layers, so everything in front of the
            // backdrop merges into the single "A" plate; "B" is an Overlay blend layer, left empty.
            { "Rivulet Bkg",                  Prefix + "background - 4" },
            { "Rivulet A",                    Prefix + "end a" },
            { "Rivulet B",                    Prefix + "empty" },
            { "Rivulet - Flat",               Prefix + "flat" },

            // Alt ending (BuildRivuletAltEndScene + ...RobeScene). 4 layers, deep enough to keep the
            // character on its own plate: backdrop, rain+plants as the mid plate, character, foreground.
            { "Rivulet End Bkg",              Prefix + "background - 4" },
            { "Rivulet End Rocks",            Prefix + "midground" },
            { "Rivulet End Moon",             Prefix + "slugcat - 1" },
            { "Rivulet End Moon 2",           Prefix + "slugcat - 1b" },      // Robe variant
            { "Rivulet End Neurons",          Prefix + "fgplants - 0" },
            { "Rivulet End B - Flat",         Prefix + "flat" },
            { "Rivulet End B - Flat 2",       Prefix + "flat 2" },
        };

        private static readonly FieldInfo SceneIdField = AccessTools.Field(typeof(MenuScene), "sceneID");
        private static readonly FieldInfo SceneFolderField = AccessTools.Field(typeof(MenuScene), "sceneFolder");

        private static bool? _assetsPresent;
        private static bool _loggedFirstUse;

        // True if our PNGs are actually installed. Derived from this DLL's own location
        // (...\mods\Primal\plugins\Primal.dll -> ...\mods\Primal). If the location can't be
        // determined we assume present; if it can and the file is missing we fall back to vanilla art.
        private static bool AssetsPresent()
        {
            if (_assetsPresent.HasValue) return _assetsPresent.Value;
            try
            {
                string dll = typeof(PrimalRivuletScene).Assembly.Location;
                if (string.IsNullOrEmpty(dll)) { _assetsPresent = true; return true; }
                string root = Directory.GetParent(Path.GetDirectoryName(dll)).FullName;
                string probe = Path.Combine(Path.Combine(root, PrimalFolder), Prefix + "slugcat - 1.png");
                _assetsPresent = File.Exists(probe);
                if (!_assetsPresent.Value)
                    Log.LogWarning("Primal Rivulet art not found at '" + probe + "'. Falling back to vanilla Rivulet art.");
            }
            catch (Exception e)
            {
                Log.LogError("AssetsPresent check failed, assuming present: " + e);
                _assetsPresent = true;
            }
            return _assetsPresent.Value;
        }

        // Is this scene one of the Rivulet portrait scenes, on a Primal slot?
        internal static bool ShouldReskin(MenuScene scene, Menu.Menu menu)
        {
            if (scene == null || menu == null) return false;
            RainWorld rw = menu.manager != null ? menu.manager.rainWorld : null;
            if (rw == null || !PrimalSlot.IsActive(rw)) return false;
            if (SceneIdField == null) return false;
            MenuScene.SceneID id = SceneIdField.GetValue(scene) as MenuScene.SceneID;
            if (id == null) return false;
            bool isRivuletPortrait =
                id == MoreSlugcatsEnums.MenuSceneID.Slugcat_Rivulet ||
                id == MoreSlugcatsEnums.MenuSceneID.Slugcat_Rivulet_Cell ||
                id == MoreSlugcatsEnums.MenuSceneID.End_Rivulet ||
                id == MoreSlugcatsEnums.MenuSceneID.AltEnd_Rivulet ||
                id == MoreSlugcatsEnums.MenuSceneID.AltEnd_Rivulet_Robe;
            if (!isRivuletPortrait)
            {
                NoteSkippedScene(id.ToString());
                return false;
            }
            return AssetsPresent();
        }

        private static readonly HashSet<string> _loggedUnmapped = new HashSet<string>();
        internal static void NoteUnmapped(string folder, string file)
        {
            string key = folder + "|" + file;
            if (_loggedUnmapped.Add(key))
                Log.LogWarning("Rivulet scene layer has no Primal mapping, vanilla art will show for it: '" + key + "'");
        }

        private static readonly HashSet<string> _loggedSkipped = new HashSet<string>();
        // A Rivulet-folder scene on a Primal slot that we deliberately do not reskin: say so once.
        internal static void NoteSkippedScene(string sceneId)
        {
            if (_loggedSkipped.Add(sceneId))
                Log.LogWarning("Rivulet-folder scene with unlisted sceneID '" + sceneId + "' was NOT reskinned.");
        }

        internal static void NoteFirstUse()
        {
            if (_loggedFirstUse) return;
            _loggedFirstUse = true;
            Log.LogInfo("Using Primal Rivulet scene art from '" + PrimalFolder + "'.");
        }

        internal static string GetSceneFolder(MenuScene scene)
        {
            return SceneFolderField != null ? SceneFolderField.GetValue(scene) as string : null;
        }

        internal static void SetSceneFolder(MenuScene scene, string value)
        {
            if (SceneFolderField != null) SceneFolderField.SetValue(scene, value);
        }

        internal static bool IsVanillaRivuletFolder(string folder)
        {
            return !string.IsNullOrEmpty(folder) &&
                   (folder.EndsWith(VanillaFolderSuffix, StringComparison.OrdinalIgnoreCase) ||
                    folder.EndsWith(VanillaEndFolderSuffix, StringComparison.OrdinalIgnoreCase) ||
                    folder.EndsWith(VanillaAltEndFolderSuffix, StringComparison.OrdinalIgnoreCase));
        }
    }

    // Rewrites (folderName, fileName) of every MenuIllustration (and so MenuDepthIllustration, which
    // calls this base constructor) that belongs to Primal's Rivulet scenes.
    // Bare [HarmonyPatch] on purpose: Harmony throws "You cannot combine TargetMethod ... with
    // individual annotations" if a type/method is also given here (that crashed PatchAll once).
    [HarmonyPatch]
    internal static class PrimalRivuletIllustrationHook
    {
        // MenuIllustration has exactly one instance constructor; resolve it explicitly because
        // Harmony can't infer a constructor overload from a bare type.
        private static MethodBase TargetMethod()
        {
            foreach (ConstructorInfo c in AccessTools.GetDeclaredConstructors(typeof(MenuIllustration)))
                if (!c.IsStatic) return c;
            return null;
        }

        // Parameter names (menu, owner, folderName, fileName) match the real constructor's, which is
        // how Harmony binds them.
        private static void Prefix(Menu.Menu menu, MenuObject owner, ref string folderName, ref string fileName)
        {
            try
            {
                MenuScene scene = owner as MenuScene;
                if (scene == null) return;
                if (!PrimalRivuletScene.IsVanillaRivuletFolder(folderName)) return;

                string mapped;
                if (fileName == null) return;
                if (!PrimalRivuletScene.ShouldReskin(scene, menu)) return;
                if (!PrimalRivuletScene.FileMap.TryGetValue(fileName, out mapped))
                {
                    PrimalRivuletScene.NoteUnmapped(folderName, fileName);
                    return;
                }

                folderName = PrimalRivuletScene.PrimalFolder;
                fileName = mapped;
                PrimalRivuletScene.NoteFirstUse();
            }
            catch (Exception e)
            {
                PrimalRivuletScene.Log.LogError("Illustration redirect failed (vanilla art will load): " + e);
            }
        }
    }

    // Forces the Basic shader on every Primal Rivulet depth layer. Our PNGs are plain images (no
    // depth map), and MenuDepthIllustration's constructor only draws a texture 1:1 for Basic/Rain;
    // any other shader treats it as a half-height stacked colour+depth image. Runs BEFORE the base
    // constructor, so folder/file are still the vanilla names here.
    [HarmonyPatch]
    internal static class PrimalRivuletShaderHook
    {
        private static MethodBase TargetMethod()
        {
            foreach (ConstructorInfo c in AccessTools.GetDeclaredConstructors(typeof(MenuDepthIllustration)))
                if (!c.IsStatic) return c;
            return null;
        }

        // Parameter names (menu, owner, folderName, fileName, pos, depth, shader) match the real constructor.
        private static void Prefix(Menu.Menu menu, MenuObject owner, string folderName, string fileName,
                                   ref MenuDepthIllustration.MenuShader shader)
        {
            try
            {
                MenuScene scene = owner as MenuScene;
                if (scene == null || fileName == null) return;
                if (!PrimalRivuletScene.IsVanillaRivuletFolder(folderName)) return;
                if (!PrimalRivuletScene.FileMap.ContainsKey(fileName)) return;
                if (!PrimalRivuletScene.ShouldReskin(scene, menu)) return;
                shader = MenuDepthIllustration.MenuShader.Basic;
            }
            catch (Exception e)
            {
                PrimalRivuletScene.Log.LogError("Shader override failed: " + e);
            }
        }
    }

    // Points the scene at our folder just before it applies layer positions, so our
    // positions_ims.txt (not vanilla's) is the one read.
    [HarmonyPatch(typeof(MenuScene), nameof(MenuScene.RefreshPositions))]
    internal static class PrimalRivuletPositionsHook
    {
        private static void Prefix(MenuScene __instance)
        {
            try
            {
                if (!PrimalRivuletScene.IsVanillaRivuletFolder(PrimalRivuletScene.GetSceneFolder(__instance))) return;
                if (!PrimalRivuletScene.ShouldReskin(__instance, __instance.menu)) return;
                PrimalRivuletScene.SetSceneFolder(__instance, PrimalRivuletScene.PrimalFolder);
            }
            catch (Exception e)
            {
                PrimalRivuletScene.Log.LogError("Positions redirect failed: " + e);
            }
        }
    }
}
