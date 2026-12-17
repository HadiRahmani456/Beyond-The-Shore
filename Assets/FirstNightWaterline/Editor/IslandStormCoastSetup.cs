using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Random = System.Random;

namespace FirstNight.Waterline
{
    public static partial class WaterlineSetup
    {
        const string StormArt = Root + "Island/StormCoast/";
        const string StormScenery = "Storm coast | conifers and driftwood";

        [MenuItem("First Night/Island/Apply Storm Coast Upgrade")]
        public static void ApplyStormCoast()
        {
            var scene = SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.name != "FirstNight_Island_Demo")
            {
                EditorUtility.DisplayDialog("Storm Coast", "Open FirstNight_Island_Demo and leave Play mode before applying.", "OK");
                return;
            }
            Transform env = null;
            foreach (var g in scene.GetRootGameObjects()) if (g.name == "01 | Waterline environment") env = g.transform;
            if (!env)
                foreach (var g in scene.GetRootGameObjects())
                    if (g.transform.Find("Sloping shore") && g.transform.Find("Moving nearshore swash and horizon")) env = g.transform;
            var shore = env ? env.Find("Sloping shore")?.GetComponent<MeshRenderer>() : null;
            var sea = env ? env.Find("Moving nearshore swash and horizon")?.GetComponent<MeshRenderer>() : null;
            var terrain = env ? env.GetComponentInChildren<Terrain>() : null;
            var terrainCollider = terrain ? terrain.GetComponent<TerrainCollider>() : null;
            var seaFilter = sea ? sea.GetComponent<MeshFilter>() : null;
            string pebblePath = StormArt + "BasaltShingle.png";
            var pebble = AssetDatabase.LoadAssetAtPath<Texture2D>(pebblePath);
            if (!shore || !sea || !seaFilter || !terrain || !terrainCollider || !terrain.terrainData || !shore.sharedMaterial || !sea.sharedMaterial || !pebble ||
                !shore.sharedMaterial.HasProperty("_StormCoast") || !sea.sharedMaterial.HasProperty("_StormCoast"))
            {
                EditorUtility.DisplayDialog("Storm Coast", "Could not find the Island shore, sea, terrain, updated shader, or BasaltShingle.png. No scene changes applied.", "OK");
                return;
            }
            if (!EditorUtility.DisplayDialog("Storm Coast", "Upgrade the current Island scene in place? The player, lighting objects, wreck, and supplies are preserved. Save the scene after checking the result.", "Apply", "Cancel")) return;

            if (AssetImporter.GetAtPath(pebblePath) is TextureImporter imp &&
                (!imp.mipmapEnabled || imp.wrapMode != TextureWrapMode.Repeat || imp.anisoLevel != 4 || imp.alphaIsTransparency || imp.alphaSource != TextureImporterAlphaSource.FromInput))
            {
                imp.mipmapEnabled = true; imp.wrapMode = TextureWrapMode.Repeat; imp.anisoLevel = 4;
                imp.alphaIsTransparency = false; imp.alphaSource = TextureImporterAlphaSource.FromInput;
                imp.SaveAndReimport();
                pebble = AssetDatabase.LoadAssetAtPath<Texture2D>(pebblePath);
            }

            bool previousMode = islandMode;
            islandMode = true;
            try
            {
                if (!AssetDatabase.IsValidFolder(Gen.TrimEnd('/'))) AssetDatabase.CreateFolder(Root.TrimEnd('/'), "GeneratedIsland");
                Undo.IncrementCurrentGroup();
                int undo = Undo.GetCurrentGroup();
                Undo.SetCurrentGroupName("Storm Coast Upgrade");
                Undo.RecordObjects(new UnityEngine.Object[] { shore, sea, seaFilter, terrain, terrainCollider }, "Storm coast");
                shore.sharedMaterial = StormMaterial("Storm shore", shore.sharedMaterial, pebble, false);
                sea.sharedMaterial = StormMaterial("Storm sea", sea.sharedMaterial, pebble, true);
                seaFilter.sharedMesh = StormSeaGrid();

                // Clone terrain data once, preserving sculpting and splat maps and avoiding edits to other scenes.
                var tPath = Gen + "Storm coast terrain.asset";
                var data = terrain.terrainData;
                if (AssetDatabase.GetAssetPath(data) != tPath)
                {
                    var copy = UnityEngine.Object.Instantiate(data);
                    var saved = AssetDatabase.LoadAssetAtPath<TerrainData>(tPath);
                    if (!saved) { AssetDatabase.CreateAsset(copy, tPath); saved = copy; }
                    else { EditorUtility.CopySerialized(copy, saved); UnityEngine.Object.DestroyImmediate(copy); }
                    terrain.terrainData = data = saved;
                    terrainCollider.terrainData = data;
                }
                var layers = data.terrainLayers;
                if (layers.Length > 0)
                {
                    var lPath = Gen + "Storm upper shingle.terrainlayer";
                    var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(lPath);
                    if (!layer) { layer = new TerrainLayer(); AssetDatabase.CreateAsset(layer, lPath); }
                    layer.diffuseTexture = pebble; layer.tileSize = Vector2.one / .96f; layer.smoothness = .17f;
                    layers[0] = layer; data.terrainLayers = layers;
                    EditorUtility.SetDirty(layer); EditorUtility.SetDirty(data);
                }

                var old = env.Find(StormScenery);
                if (old) Undo.DestroyObjectImmediate(old.gameObject);
                var scenery = New(StormScenery, env);
                Undo.RegisterCreatedObjectUndo(scenery.gameObject, "Storm scenery");
                BuildStormForest(scenery, terrain);
                BuildStormDriftwood(scenery);
                var palms = env.Find("Wind-shaped palm grove");
                if (palms) { Undo.RecordObject(palms.gameObject, "Hide original palms"); palms.gameObject.SetActive(false); }

                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.ExponentialSquared;
                RenderSettings.fogColor = new Color(.44f,.52f,.59f);
                RenderSettings.fogDensity = .014f;
                if (RenderSettings.sun)
                {
                    Undo.RecordObject(RenderSettings.sun, "Storm lighting");
                    RenderSettings.sun.color = new Color(.82f,.89f,1);
                    RenderSettings.sun.intensity = .72f;
                    RenderSettings.sun.shadowStrength = .59f;
                }
                EditorSceneManager.MarkSceneDirty(scene);
                Undo.CollapseUndoOperations(undo);
                AssetDatabase.SaveAssets();
                Debug.Log("Storm Coast installed. Inspect the wake-up and shore in Play mode, then save the scene.");
            }
            finally { islandMode = previousMode; }
        }

        static Material StormMaterial(string name, Material source, Texture2D gravel, bool sea)
        {
            string path = Gen + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(source) { name = name }; AssetDatabase.CreateAsset(m, path); }
            else if (m != source) m.CopyPropertiesFromMaterial(source);
            m.SetFloat("_StormCoast", 1); m.SetFloat("_IslandLook", 1);
            m.SetFloat("_DepthWrite", sea ? 0 : 1);
            if (sea) { m.renderQueue = (int)RenderQueue.Transparent; m.SetOverrideTag("RenderType", "Transparent"); }
            else { m.renderQueue = (int)RenderQueue.Geometry; m.SetTexture("_Shingle", gravel); }
            EditorUtility.SetDirty(m);
            return m;
        }

        static Mesh StormSeaGrid()
        {
            const int nx = 224, nz = 196;
            var v = new Vector3[(nx+1)*(nz+1)];
            for (int j=0;j<=nz;j++) for (int i=0;i<=nx;i++)
            {
                float row = j/(float)nz, col=2f*i/nx-1, a=Mathf.Abs(col);
                float z = row < .40f ? Mathf.Lerp(-260,-16,Mathf.Pow(row/.40f,.48f)) : Mathf.Lerp(-16,2,(row-.40f)/.60f);
                float x = Mathf.Sign(col)*(a<.57f ? a*36 : Mathf.Lerp(.57f*36,215,(a-.57f)/.43f));
                v[j*(nx+1)+i] = new Vector3(x,0,z);
            }
            var mesh=SaveMesh("Storm sea grid",v,Quads(nx,nz,false));
            mesh.bounds=new Bounds(new Vector3(0,0,-129),new Vector3(430,4,262));
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        static Mesh[] StormConifer(int variant, bool far)
        {
            var wood = new IslandMesh(); var green = new IslandMesh();
            var random = new Random(1836 + 179*variant);
            var detail = new Random(6901 + 271*variant);
            float height = 9.4f + 1.82f*variant;
            Vector3 At(float u) => new Vector3(.30f*u*u, height*u, -.24f*u*u);
            wood.Tube(new[]{At(0), At(.28f), At(.60f), At(.86f), At(1)}, new[]{.205f,.145f,.087f,.042f,.012f}, far?5:8);
            const int tiers = 13;
            for (int j=0;j<tiers;j++)
            {
                float u=Mathf.Lerp(.23f,.96f,j/(tiers-1f));
                float radius=(.17f+2.65f*Mathf.Pow((1-u)/.77f,.83f))*(.9f+variant*.09f);
                float azimuth=j*2.39996f;
                for (int k=0;k<5;k++)
                {
                    float theta=azimuth+k*1.25664f+Range(random,-.26f,.26f);
                    var d=new Vector3(Mathf.Cos(theta),0,Mathf.Sin(theta));
                    var s=Vector3.Cross(Vector3.up,d);
                    float len=radius*Range(random,.70f,1.19f);
                    float dip=Range(random,.14f,.42f)*len;
                    var start=At(u)+Vector3.up*Range(random,-.16f,.16f);
                    var mid=start+d*len*.50f-Vector3.up*dip;
                    var end=start+d*len-Vector3.up*dip*.66f;
                    if (!far && j<10) wood.Tube(new[]{start,mid,end},new[]{.025f+len*.01f,.021f,.005f},4);
                    green.Blade(Vector3.Lerp(start,mid,.30f),end+d*.06f,s,len*.22f,len*.13f,far?2:4);
                    green.Blade(Vector3.Lerp(start,mid,.18f),end,Vector3.up,len*.11f,len*.04f,2);
                    if (far) continue;
                    for (int b=0;b<5;b++)
                    {
                        float t=.20f+.14f*b;
                        for (int sign=-1;sign<=1;sign+=2)
                        {
                            var anchor = Vector3.Lerp(mid,end,t);
                            float fan = len*(1-t)*Range(detail,.26f,.53f);
                            var direction=(s*sign*.77f+d*.65f).normalized;
                            var tip=anchor+direction*fan+Vector3.up*fan*Range(detail,-.23f,.31f);
                            green.Blade(anchor,tip,Vector3.Cross(Vector3.up,direction),fan*.31f,fan*.08f,3);
                        }
                    }
                }
            }
            string key="Storm spruce "+variant+(far?" low":" high");
            return new[]{wood.Save(key+" bark"),green.Save(key+" needles")};
        }

        static void BuildStormForest(Transform root, Terrain terrain)
        {
            var bark=Lit("Storm spruce bark",new Color(.43f,.42f,.39f),.21f);
            bark.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(IslandArt+"BarkColor.jpg"));
            bark.enableInstancing=true;
            var foliage=Lit("Storm spruce crown",new Color(.19f,.27f,.235f),.21f);
            foliage.SetFloat("_Cull",0); foliage.doubleSidedGI=true; foliage.enableInstancing=true;
            EditorUtility.SetDirty(bark); EditorUtility.SetDirty(foliage);
            var hi=new Mesh[3][]; var lo=new Mesh[3][];
            for (int i=0;i<3;i++) { hi[i]=StormConifer(i,false); lo[i]=StormConifer(i,true); }
            var rng=new Random(534926);
            var points=new List<Vector2>();
            for (int j=0;j<720 && points.Count<121;j++)
            {
                float x=Range(rng,-73,73), z=Range(rng,10,90);
                float forestEdge=14 + 6*Mathf.Sin(x*.065f) + 2*Mathf.Cos(x*.21f);
                if (z<forestEdge || Mathf.Abs(x-TrailX(z))<3.4f || (z<23 && Mathf.Abs(x)<13)) continue;
                var p=new Vector2(x,z);
                if (points.Exists(q=>(p-q).sqrMagnitude<15.5f)) continue;
                points.Add(p);
                int i=points.Count%3;
                float y=terrain.SampleHeight(new Vector3(x,0,z))+terrain.transform.position.y;
                var tree=New("Coastal spruce",root,new Vector3(x,y-.13f,z));
                tree.localRotation=Quaternion.Euler(0,Range(rng,0,360),0);
                tree.localScale=new Vector3(Range(rng,.80f,1.13f),Range(rng,.72f,1.42f),Range(rng,.80f,1.13f));
                Renderer Make(string n, Mesh mesh, Material mat) => MeshObject(n,tree,mesh,mat).GetComponent<Renderer>();
                var near=new[]{Make("Trunk",hi[i][0],bark),Make("Canopy",hi[i][1],foliage)};
                var far=new[]{Make("Trunk LOD",lo[i][0],bark),Make("Canopy LOD",lo[i][1],foliage)};
                foreach (var r in far) r.shadowCastingMode=ShadowCastingMode.Off;
                var lod=tree.gameObject.AddComponent<LODGroup>();
                lod.SetLODs(new[]{new LOD(.19f,near),new LOD(.021f,far)}); lod.RecalculateBounds();
                if (z<49 && Mathf.Abs(x)<40)
                { var collider=tree.gameObject.AddComponent<CapsuleCollider>(); collider.center=Vector3.up*1.05f; collider.height=2.2f; collider.radius=.205f; }
            }
        }

        static void BuildStormDriftwood(Transform root)
        {
            var mat=Lit("Salt-bleached driftwood",new Color(.75f,.72f,.67f),.22f);
            mat.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(IslandArt+"BarkColor.jpg"));
            mat.enableInstancing=true; EditorUtility.SetDirty(mat);
            var rng=new Random(6159);
            var shapes=new Mesh[4];
            for (int j=0;j<shapes.Length;j++)
            {
                var mesh=new IslandMesh();
                float len=1.7f+j*.61f;
                mesh.Tube(new[]{new Vector3(-.14f,0,0),new Vector3(0,.12f,0),new Vector3(len*.51f,.18f,.12f),new Vector3(len,.12f,-.07f),new Vector3(len+.12f,.11f,-.08f)},new[]{.004f,.19f,.145f,.10f,.004f},10,1.5f);
                for (int k=0;k<4;k++)
                {
                    float x=Range(rng,.06f,len*.82f), sign=k%2==0?-1:1;
                    mesh.Tube(new[]{new Vector3(x,.17f,.03f),new Vector3(x+.29f,.28f,sign*.26f),new Vector3(x+.54f,.21f,sign*Range(rng,.39f,.77f))},new[]{.084f,.049f,.005f},6,1.5f);
                }
                shapes[j]=mesh.Save("Storm driftwood "+j);
            }
            for (int j=0;j<36;j++)
            {
                float x=Range(rng,-62,62), z=Range(rng,1.5f,5.2f);
                if (Mathf.Abs(x)<14 || Mathf.Abs(x-WaterlineSetup.TrailX(z))<4) continue;
                var log=MeshObject("Bleached driftwood | scenery only",root,shapes[j%4],mat);
                log.localPosition=new Vector3(x,WaterlinePlayer.Ground(z)-.022f,z);
                log.localRotation=Quaternion.Euler(0,Range(rng,-36,36)+(j%2)*180,Range(rng,-7,7));
                log.localScale=Vector3.one*Range(rng,.59f,1.23f);
            }
        }
    }
}
