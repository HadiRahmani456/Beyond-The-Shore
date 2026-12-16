using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace FirstNight.Waterline
{
    public static partial class WaterlineSetup
    {
        const string IslandArmsName = "Local FPS arms | grip offset";

        [MenuItem("First Night/Island/Use Selected FPS Arms")]
        static void UseSelectedFpsArms()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var scene = SceneManager.GetActiveScene();
            var model = Selection.activeObject as GameObject;
            if (scene.path != IslandScene || model == null ||
                !(AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(model)) is ModelImporter))
            {
                ArmsMessage("Open the Island Demo, then select arms.fbx in the Project window.");
                return;
            }

            var player = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<WaterlinePlayer>(true)).FirstOrDefault();
            var mount = player != null ? player.heldTorch : null;
            if (mount == null) { ArmsMessage("The Island Demo flashlight mount was not found."); return; }

            var instance = PrefabUtility.InstantiatePrefab(model, scene) as GameObject;
            if (instance == null) return;
            var skins = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.sharedMesh != null).ToArray();
            var index = IslandFingerRoot(instance.transform, "index");
            var pinky = IslandFingerRoot(instance.transform, "pinky");
            var skin = skins.FirstOrDefault(r => string.Equals(r.name, "arms", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(r.sharedMesh.name, "arms", StringComparison.OrdinalIgnoreCase));
            if (skin == null && index != null && pinky != null)
                skin = skins.FirstOrDefault(r => r.bones.Any(b => b != null && b.IsChildOf(index)) &&
                    r.bones.Any(b => b != null && b.IsChildOf(pinky)));
            string problem = null;
            if (skins.Length == 0) problem = "No SkinnedMeshRenderer was imported.";
            else if (index == null || pinky == null) problem = "Right finger roots missing: index=" + (index != null) + ", pinky=" + (pinky != null);
            else if (skin == null) problem = "Could not identify the arms renderer.";
            else if (index.parent == null || pinky.parent == null) problem = "Right finger roots have no parent.";
            if (problem != null)
            {
                var nodes = instance.GetComponentsInChildren<Transform>(true).Where(t =>
                    t.name.IndexOf("index", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    t.name.IndexOf("pinky", StringComparison.OrdinalIgnoreCase) >= 0).Select(t => t.name).Take(18);
                string report = problem + "\nSkinned meshes: " + string.Join(", ", skins.Select(r => r.name + "/" + r.sharedMesh.name)) +
                    "\nFinger nodes: " + string.Join(", ", nodes);
                UnityEngine.Object.DestroyImmediate(instance);
                Debug.LogWarning("[First Night FPS Arms] " + report);
                ArmsMessage(report + "\nNo scene changes were made.");
                return;
            }

            var rootTransform = instance.transform;
            var i = rootTransform.InverseTransformPoint(index.position);
            var p = rootTransform.InverseTransformPoint(pinky.position);
            var wrist = rootTransform.InverseTransformPoint(index.parent.position);
            var across = i - p;
            var knuckles = (i + p) * .5f;
            var along = Vector3.ProjectOnPlane(knuckles - wrist, across);
            if (across.sqrMagnitude < 1e-10f || along.sqrMagnitude < 1e-10f)
            {
                UnityEngine.Object.DestroyImmediate(instance);
                ArmsMessage("The grip bones have degenerate positions. No scene changes were made.");
                return;
            }

            foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true)) renderer.enabled = renderer == skin;
            foreach (var camera in instance.GetComponentsInChildren<Camera>(true)) camera.enabled = false;
            foreach (var light in instance.GetComponentsInChildren<Light>(true)) light.enabled = false;
            foreach (var listener in instance.GetComponentsInChildren<AudioListener>(true)) listener.enabled = false;
            foreach (var collider in instance.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            foreach (var animator in instance.GetComponentsInChildren<Animator>(true)) animator.enabled = false;
            foreach (var animation in instance.GetComponentsInChildren<Animation>(true)) animation.enabled = false;
            skin.shadowCastingMode = ShadowCastingMode.Off;
            skin.updateWhenOffscreen = true;

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Mount local FPS arms");
            var previous = mount.Find(IslandArmsName);
            if (previous != null) Undo.DestroyObjectImmediate(previous.gameObject);
            var pivot = New(IslandArmsName, mount);
            rootTransform.SetParent(pivot, false);
            var rotation = Quaternion.Inverse(Quaternion.LookRotation(across, along));
            float scale = .056f / across.magnitude;
            rootTransform.localRotation = rotation;
            rootTransform.localScale = Vector3.one * scale;
            rootTransform.localPosition = new Vector3(.023f, -.012f, -.028f) - rotation * ((knuckles - along * .25f) * scale);
            Undo.RegisterCreatedObjectUndo(pivot.gameObject, "Mount local FPS arms");
            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = pivot.gameObject;
        }

        static Transform IslandFingerRoot(Transform root, string finger)
        {
            var bones = root.GetComponentsInChildren<Transform>(true);
            var first = bones.FirstOrDefault(t => IslandBoneName(t).EndsWith(finger + "1r", StringComparison.Ordinal) ||
                IslandBoneName(t).EndsWith(finger + "01r", StringComparison.Ordinal) ||
                IslandBoneName(t).EndsWith("r" + finger + "1", StringComparison.Ordinal) ||
                IslandBoneName(t).EndsWith("r" + finger + "01", StringComparison.Ordinal));
            if (first != null) return first;
            var end = bones.FirstOrDefault(t => IslandBoneName(t).EndsWith(finger + "3rend", StringComparison.Ordinal));
            return end?.parent?.parent?.parent;
        }

        static string IslandBoneName(Transform bone) => new string(bone.name.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

        static void ArmsMessage(string message) => EditorUtility.DisplayDialog("First Night", message, "OK");
    }
}
