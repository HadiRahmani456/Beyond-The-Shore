using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FirstNight.Waterline
{
    public static partial class WaterlineSetup
    {
        const string IslandBoatRoot = "Stranded lifeboat | visual anchor";
        const string IslandBoatFallback = "Procedural lifeboat";
        const string IslandBoatImported = "Imported lifeboat | pivot and collision";

        [MenuItem("First Night/Island/Use Selected Boat Model")]
        static void UseSelectedBoat()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var scene = SceneManager.GetActiveScene();
            var model = Selection.activeObject as GameObject;
            string modelPath = AssetDatabase.GetAssetPath(model);
            if (scene.path != IslandScene || model == null || !(AssetImporter.GetAtPath(modelPath) is ModelImporter))
            {
                EditorUtility.DisplayDialog("First Night", "Open the Island Demo and select the imported FBX or OBJ in the Project window.", "OK");
                return;
            }

            Transform fallback = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                var anchor = root.transform.Find(IslandBoatRoot);
                if (anchor != null) { fallback = anchor.Find(IslandBoatFallback); break; }
            }
            if (fallback == null || fallback.parent.Find(IslandBoatImported) != null)
            {
                EditorUtility.DisplayDialog("First Night", "The boat anchor is missing or a local boat is already placed. To replace a local boat, remove its imported pivot and re-enable the procedural lifeboat first.", "OK");
                return;
            }

            var pivot = New(IslandBoatImported,fallback.parent);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model,scene);
            if (instance == null) { Object.DestroyImmediate(pivot.gameObject); return; }
            instance.transform.SetParent(pivot,false);
            var meshFilters = instance.GetComponentsInChildren<MeshFilter>();
            var bounds = BoatBounds(pivot,meshFilters);
            if (bounds.size.x > bounds.size.z)
            {
                instance.transform.localRotation = Quaternion.Euler(0,90,0)*instance.transform.localRotation;
                bounds = BoatBounds(pivot,meshFilters);
            }
            if (!(bounds.size.z > .001f) || bounds.size.y > bounds.size.z || float.IsInfinity(bounds.size.z))
            {
                Object.DestroyImmediate(pivot.gameObject);
                EditorUtility.DisplayDialog("First Night", "No usable horizontal hull was found. Check the import axis and select only the lifeboat model, without cranes, davits or other distant geometry. The fallback is unchanged.", "OK");
                return;
            }

            instance.transform.localPosition -= new Vector3(bounds.center.x,bounds.min.y-.035f,bounds.center.z);
            foreach (var importedCollider in instance.GetComponentsInChildren<Collider>(true)) importedCollider.enabled = false;
            var hullCollider = pivot.gameObject.AddComponent<BoxCollider>();
            hullCollider.size = new Vector3(bounds.size.x*.82f, Mathf.Clamp(bounds.size.y*.53f,bounds.size.z*.045f,bounds.size.z*.22f),bounds.size.z*.83f);
            hullCollider.center = new Vector3(0,.035f+hullCollider.size.y*.5f,0);
            pivot.localScale = Vector3.one*(3.66f/bounds.size.z);

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Swap island boat visual");
            Undo.RegisterCreatedObjectUndo(pivot.gameObject,"Place local boat");
            Undo.RegisterCompleteObjectUndo(fallback.gameObject,"Hide fallback boat");
            fallback.gameObject.SetActive(false);
            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = pivot.gameObject;
        }

        static Bounds BoatBounds(Transform pivot, MeshFilter[] filters)
        {
            Bounds bounds = default;
            bool first = true;
            foreach (var filter in filters)
            {
                if (filter.sharedMesh == null || !filter.TryGetComponent<MeshRenderer>(out var renderer) || !renderer.enabled) continue;
                var b = filter.sharedMesh.bounds;
                var toPivot = pivot.worldToLocalMatrix*filter.transform.localToWorldMatrix;
                for (int i=0;i<8;i++)
                {
                    var corner = new Vector3((i&1)==0?b.min.x:b.max.x,(i&2)==0?b.min.y:b.max.y,(i&4)==0?b.min.z:b.max.z);
                    var point = toPivot.MultiplyPoint3x4(corner);
                    if (first) { bounds = new Bounds(point,Vector3.zero); first=false; }
                    else bounds.Encapsulate(point);
                }
            }
            return bounds;
        }
    }
}
