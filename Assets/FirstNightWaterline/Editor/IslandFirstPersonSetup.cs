using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FirstNight.Waterline
{
    static class IslandFirstPersonSetup
    {
        const string MaterialPath = "Assets/FirstNightWaterline/Island_FP_Hidden.mat";
        static readonly string[] HiddenParts = { "Buzz_Cut", "CC_Base_Eye", "CC_Base_EyeOcclusion",
            "CC_Base_TearLine", "CC_Base_Teeth", "CC_Base_Tongue", "Vest", "Jacket" };

        [MenuItem("First Night/Island/Install First-Person Body")]
        static void Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Fail("Exit Play mode first."); return; }
            var scene = SceneManager.GetActiveScene();
            var player = Selection.activeGameObject ? Selection.activeGameObject.GetComponentInParent<WaterlinePlayer>() : null;
            if (!player)
            {
                var players = UnityEngine.Object.FindObjectsOfType<WaterlinePlayer>(true)
                    .Where(p => p.gameObject.scene == scene && p.islandExploration).ToArray();
                if (players.Length == 1) player = players[0];
            }
            if (!player || player.gameObject.scene != scene || !player.islandExploration || !player.eyes || !player.heldTorch)
            {
                Fail("Open the Island Demo scene with its original Waterline controller, camera and held flashlight.");
                return;
            }
            var body = player.GetComponentsInChildren<Animator>(true)
                .FirstOrDefault(a => a.gameObject.name == "Realistic man" && a.avatar && a.avatar.isValid && a.isHuman);
            if (!body || body.transform.parent != player.transform)
            {
                Fail("A humanoid Animator named Realistic man must be a direct child of 02 | First-person controller.");
                return;
            }
            var skin = body.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.name == "CC_Base_Body");
            if (!skin) { Fail("CC_Base_Body was not found. No scene changes made."); return; }
            var slots = skin.sharedMaterials;
            int head = Array.FindIndex(slots, m => m && m.name == "Std_Skin_Head");
            int lash = Array.FindIndex(slots, m => m && m.name == "Std_Eyelash");
            // Accept the already configured layout visible in the user's scene, not arbitrary missing slots.
            if (slots.Length == 6 && slots[2] && slots[2].name == "Std_Skin_Arm" && slots[4] && slots[4].name == "Std_Nails")
            {
                if (head < 0 && IsHidden(slots[5])) head = 5;
                if (lash < 0 && IsHidden(slots[0])) lash = 0;
            }
            if (head < 0 || lash < 0) { Fail("Could not identify the head and eyelash material slots. No scene changes made."); return; }
            var shader = Shader.Find("FirstNight/Invisible First Person");
            if (!shader) { Fail("FirstPersonInvisible.shader was not imported."); return; }
            var hidden = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (!hidden)
            {
                hidden = new Material(shader);
                AssetDatabase.CreateAsset(hidden, MaterialPath);
                AssetDatabase.SaveAssets();
            }
            else if (hidden.shader != shader) { Fail("A different material already exists at " + MaterialPath); return; }

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Install Island first-person body");
            Undo.RecordObjects(new UnityEngine.Object[] { body, skin }, "Configure first-person visibility");
            body.applyRootMotion = false;
            body.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            skin.enabled = true;
            if (skin.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly)
                skin.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            slots[head] = slots[lash] = hidden;
            skin.sharedMaterials = slots;
            SaveOverride(body);
            SaveOverride(skin);
            foreach (var renderer in body.GetComponentsInChildren<Renderer>(true))
            {
                if (!HiddenParts.Contains(renderer.name)) continue;
                Undo.RecordObject(renderer, "Hide first-person obstruction");
                renderer.enabled = false;
                SaveOverride(renderer);
            }
            foreach (var behaviour in player.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (!behaviour || behaviour.GetType().Name != "HumanoidTorchMount") continue;
                Undo.RecordObject(behaviour, "Disable old torch mount");
                behaviour.enabled = false;
                SaveOverride(behaviour);
            }
            var pose = player.GetComponent<IslandFirstPersonBody>();
            if (!pose) pose = Undo.AddComponent<IslandFirstPersonBody>(player.gameObject);
            Undo.RecordObject(pose, "Assign first-person rig");
            pose.player = player;
            pose.body = body;
            pose.enabled = true;
            SaveOverride(pose);
            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = player.gameObject;
            EditorUtility.DisplayDialog("Island first-person body", "Installed. Save the scene and press Play. The body appears as the opening finishes. The original E/F controls still work.", "OK");
        }
        static bool IsHidden(Material m) => m && (m.name == "FP_Hidden" || m.name == "Island_FP_Hidden");
        static void SaveOverride(UnityEngine.Object obj) => PrefabUtility.RecordPrefabInstancePropertyModifications(obj);
        static void Fail(string message) => EditorUtility.DisplayDialog("Island first-person body", message, "OK");
    }
}
