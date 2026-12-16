using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Random = System.Random;

namespace FirstNight.Waterline
{
    public static partial class WaterlineSetup
    {
        const string IslandScene = Root + "FirstNight_Island_Demo.unity";
        const string IslandArt = Root + "Island/Scanned/";
        const float ShoreJoin = 6, LandWidth = 160, LandLength = 98, LandHeight = 38;
        static Terrain islandGround;

        [MenuItem("First Night/Island/Create or Open Demo")]
        public static void OpenIsland() => OpenDemo(true);
        [MenuItem("First Night/Island/Build Windows Demo")]
        public static void BuildIslandWindows() => BuildWindowsScene(IslandScene, "FirstNight-Island.exe");

        static void ValidateIslandAssets()
        {
            foreach(var file in new[]{"OvercastSky.hdr", "FernMesh.bytes", "FernColor.png", "ForestColor.jpg", "ForestNormal.jpg", "StoneColor.jpg", "StoneNormal.jpg", "BarkColor.jpg"})
                if (AssetDatabase.LoadMainAssetAtPath(IslandArt + file) == null)
                    throw new InvalidOperationException("Missing island asset: " + IslandArt + file);
            foreach (var clip in new[]{"IslandWakeBreath", "IslandRiseBreath", "Surf"})
                if (Clip(clip) == null) throw new InvalidOperationException("Missing island audio: " + clip);
        }

        static void SetIslandLighting()
        {
            string skyPath=IslandArt+"OvercastSky.hdr";
            if(AssetImporter.GetAtPath(skyPath) is TextureImporter imp && (imp.textureShape!=TextureImporterShape.Texture2D || imp.wrapMode!=TextureWrapMode.Repeat))
            { imp.textureShape=TextureImporterShape.Texture2D; imp.wrapMode=TextureWrapMode.Repeat; imp.SaveAndReimport(); }
            var panorama = AssetDatabase.LoadAssetAtPath<Texture2D>(skyPath);
            var sky=Mat("Overcast coast", "Skybox/Panoramic", Color.white, 0);
            sky.SetTexture("_MainTex",panorama); sky.SetFloat("_Exposure",.79f);
            EditorUtility.SetDirty(sky);
            RenderSettings.skybox=sky; RenderSettings.defaultReflectionMode=DefaultReflectionMode.Skybox;
            RenderSettings.defaultReflectionResolution=128; RenderSettings.reflectionIntensity=.62f;
            var sun=New("Diffused sunlight through clouds").gameObject.AddComponent<Light>();
            sun.type=LightType.Directional; sun.color=new Color(1,.94f,.88f); sun.intensity=.82f;
            sun.transform.rotation=Quaternion.Euler(29,142,0);
            sun.shadows=LightShadows.Soft; sun.shadowStrength=.54f; sun.shadowBias=.045f; sun.shadowNormalBias=.31f;
            RenderSettings.sun=sun; RenderSettings.ambientMode=AmbientMode.Trilight;
            RenderSettings.ambientSkyColor=new Color(.53f,.58f,.64f);
            RenderSettings.ambientEquatorColor=new Color(.39f,.43f,.44f);
            RenderSettings.ambientGroundColor=new Color(.245f,.25f,.22f);
            RenderSettings.fog=true; RenderSettings.fogMode=FogMode.ExponentialSquared;
            RenderSettings.fogColor=new Color(.51f,.56f,.60f); RenderSettings.fogDensity=.0108f;
            foreach(var m in new[]{sand,water})
            {
                m.SetFloat("_IslandLook",1); m.SetTexture("_SkyPanorama",panorama); EditorUtility.SetDirty(m);
            }
            var path=Gen+"Post-storm grading.asset";
            var profile=AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if(profile==null)
            {
                profile=ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(profile,path);
                var tone=profile.Add<Tonemapping>(); tone.mode.Override(TonemappingMode.Neutral); AssetDatabase.AddObjectToAsset(tone,profile);
                var grade=profile.Add<ColorAdjustments>(); grade.contrast.Override(4); grade.saturation.Override(-10);
                grade.postExposure.Override(.05f); AssetDatabase.AddObjectToAsset(grade,profile);
                var bloom=profile.Add<Bloom>(); bloom.threshold.Override(1.38f); bloom.intensity.Override(.11f);
                bloom.highQualityFiltering.Override(false); bloom.skipIterations.Override(2); AssetDatabase.AddObjectToAsset(bloom,profile);
                EditorUtility.SetDirty(profile);
            }
            var volume=New("Global restrained color grade").gameObject.AddComponent<Volume>(); volume.isGlobal=true; volume.sharedProfile=profile;
        }

        static void ConfigureIslandPlayer(WaterlinePlayer p)
        {
            p.islandExploration=true;
            var cameraData = p.eyes.GetUniversalAdditionalCameraData();
            cameraData.renderPostProcessing=true;
            p.eyes.allowMSAA=false;
            cameraData.antialiasing=AntialiasingMode.FastApproximateAntialiasing;
            p.heldTorch=New("First-person flashlight",p.eyes.transform,new Vector3(.27f,-.38f,.43f));
            TorchModel(p.heldTorch);
            p.torch.transform.SetParent(p.heldTorch,false);
            p.torch.transform.localPosition=new Vector3(0,0,.143f);
            p.heldTorch.gameObject.SetActive(false);
            p.torch.shadows=LightShadows.Hard; p.torch.shadowStrength=.57f; p.torch.shadowResolution=LightShadowResolution.Low;
            p.torch.intensity=3.1f; p.torch.range=19; p.torch.spotAngle=47; p.torch.innerSpotAngle=19;
        }

        static float TrailX(float z) => 1.9f + 3.4f*Mathf.Sin((z-6)*.109f) + (z-6)*.11f;
        static float Footing(float x,float z) => islandMode && z>=ShoreJoin && islandGround!=null
            ? islandGround.SampleHeight(new Vector3(x,0,z))+islandGround.transform.position.y
            : WaterlinePlayer.Ground(z);

        static void BuildIslandTerrain(Transform env)
        {
            const int r=257, a=256;
            var data=new TerrainData{heightmapResolution=r,alphamapResolution=a,size=new Vector3(LandWidth,LandHeight,LandLength)};
            var hs=new float[r,r];
            for(int j=0;j<r;j++) for(int i=0;i<r;i++)
            {
                float x=LandWidth*(i/(r-1f)-.5f), d=LandLength*j/(r-1f), z=d+ShoreJoin;
                float n=Mathf.PerlinNoise(x*.054f+61.3f,z*.059f+8)*.72f+Mathf.PerlinNoise(x*.128f+12,z*.113f+39)*.28f;
                float bluff=7.5f*Mathf.Exp(-Mathf.Pow((x+24)/16,2)-Mathf.Pow((z-48)/24,2))+
                            9.5f*Mathf.Exp(-Mathf.Pow((x-34)/21,2)-Mathf.Pow((z-58)/25,2));
                float trail=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.2f,7.8f,Mathf.Abs(x-TrailX(z))));
                float inland=Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,24,d));
                float edges=Mathf.SmoothStep(0,1,Mathf.InverseLerp(23,61,Mathf.Abs(x)));
                hs[j,i]=(WaterlinePlayer.Ground(ShoreJoin)+.115f*Mathf.Min(d,11)+inland*(.8f+n*3.65f+bluff+edges*6.4f)*(1-.60f*trail)+Mathf.Max(0,d-48)*.070f)/LandHeight;
            }
            data.SetHeights(0,0,hs);
            data.terrainLayers=new[]{
                MakeLayer("Upper beach",Root+"Textures/BeachAlbedo.jpg",null,1.87f,.15f),
                MakeLayer("Weathered woodland ground",IslandArt+"ForestColor.jpg",IslandArt+"ForestNormal.jpg",3.6f,.17f),
                MakeLayer("Exposed stone",IslandArt+"StoneColor.jpg",IslandArt+"StoneNormal.jpg",4.3f,.29f)};
            var weights=new float[a,a,3];
            for(int j=0;j<a;j++) for(int i=0;i<a;i++)
            {
                float u=i/(a-1f),v=j/(a-1f), x=(u-.5f)*LandWidth,z=ShoreJoin+v*LandLength;
                float patch=Mathf.PerlinNoise(x*.17f+57,z*.19f+29);
                float inland=Mathf.SmoothStep(0,1,Mathf.InverseLerp(7,17,z+(patch-.5f)*4));
                float path=Mathf.SmoothStep(0,1,Mathf.InverseLerp(1,2.4f,Mathf.Abs(x-TrailX(z))+(patch-.5f)*1.5f));
                float stone=inland*Mathf.SmoothStep(0,1,Mathf.InverseLerp(19,37,data.GetSteepness(u,v)+(patch-.5f)*18))*path;
                float soil=inland*(1-stone)*Mathf.Lerp(.44f,1,path);
                weights[j,i,0]=1-soil-stone; weights[j,i,1]=soil; weights[j,i,2]=stone;
            }
            data.SetAlphamaps(0,0,weights);
            string dataPath=Gen+"Island terrain.asset";
            var saved=AssetDatabase.LoadAssetAtPath<TerrainData>(dataPath);
            if(saved!=null){EditorUtility.CopySerialized(data,saved); UnityEngine.Object.DestroyImmediate(data); data=saved;}
            else AssetDatabase.CreateAsset(data,dataPath);
            var go=Terrain.CreateTerrainGameObject(data); go.name="Inland ridge, dunes and forest trail";
            go.transform.SetParent(env,false); go.transform.position=new Vector3(-LandWidth*.5f,0,ShoreJoin);
            islandGround=go.GetComponent<Terrain>(); islandGround.drawInstanced=true;
            islandGround.heightmapPixelError=6; islandGround.basemapDistance=55;
            var terrainMat=Mat("Island terrain URP", "Universal Render Pipeline/Terrain/Lit", Color.white,0);
            islandGround.materialTemplate=terrainMat;
        }

        static TerrainLayer MakeLayer(string name,string color,string normal,float size,float smooth)
        {
            string path=Gen+name+".terrainlayer";
            var l=AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if(l==null){ l=new TerrainLayer(); AssetDatabase.CreateAsset(l,path); }
            l.diffuseTexture=AssetDatabase.LoadAssetAtPath<Texture2D>(color);
            if(normal!=null)
            {
                if(AssetImporter.GetAtPath(normal) is TextureImporter n && n.textureType!=TextureImporterType.NormalMap)
                { n.textureType=TextureImporterType.NormalMap; n.SaveAndReimport(); }
                l.normalMapTexture=AssetDatabase.LoadAssetAtPath<Texture2D>(normal); l.normalScale=.85f;
            }
            l.tileSize=Vector2.one*size; l.smoothness=smooth;
            EditorUtility.SetDirty(l); return l;
        }

        sealed class IslandMesh
        {
            public readonly List<Vector3> V=new List<Vector3>();
            public readonly List<Vector2> UV=new List<Vector2>();
            public readonly List<int> I=new List<int>();
            public void Tube(Vector3[] centers,float[] radii,int sides,float uvScale=1)
            {
                int k=V.Count; float length=0;
                for(int j=0;j<centers.Length;j++)
                {
                    Vector3 axis=(centers[Mathf.Min(j+1,centers.Length-1)]-centers[Mathf.Max(j-1,0)]).normalized;
                    Vector3 right=Vector3.Cross(axis,Mathf.Abs(axis.y)>.90f?Vector3.forward:Vector3.up).normalized;
                    Vector3 up=Vector3.Cross(right,axis);
                    if(j>0) length+=Vector3.Distance(centers[j],centers[j-1]);
                    for(int i=0;i<=sides;i++)
                    {
                        float f=i/(float)sides, a=f*Mathf.PI*2;
                        V.Add(centers[j]+radii[j]*(right*Mathf.Cos(a)+up*Mathf.Sin(a))); UV.Add(new Vector2(f,length*uvScale));
                    }
                }
                foreach(int i in Quads(sides,centers.Length-1,false)) I.Add(k+i);
            }
            public void Blade(Vector3 start,Vector3 end,Vector3 side,float width,float bow,int spans)
            {
                int k=V.Count;
                for(int j=0;j<=spans;j++)
                {
                    float t=j/(float)spans;
                    Vector3 p=Vector3.Lerp(start,end,t)+Vector3.up*(bow*Mathf.Sin(t*Mathf.PI));
                    float w=.001f+width*Mathf.Pow(Mathf.Max(0,Mathf.Sin(t*Mathf.PI)),.65f);
                    for(int s=-1;s<=1;s++){ V.Add(p+side*(w*s)+(s==0 ? Vector3.up*w*.30f : Vector3.zero)); UV.Add(new Vector2((s+1)*.5f,t)); }
                }
                foreach(int i in Quads(2,spans,false)) I.Add(k+i);
            }
            public Mesh Save(string name)=>SaveMesh(name,V.ToArray(),I.ToArray(),UV.ToArray());
        }

        static Mesh[] Palm(int index,bool distant)
        {
            var barkMesh=new IslandMesh(); var leaves=new IslandMesh(); var rng=new Random(17+index*86);
            float h=4.0f+index*.74f;
            var c=new Vector3[8]; var rr=new float[8];
            for(int j=0;j<c.Length;j++)
            {
                float u=j/(c.Length-1f); c[j]=new Vector3((.79f+index*.19f)*u*u,h*u,.32f*u*u);
                rr[j]=Mathf.Lerp(.235f,.104f,u)+(j==0?.045f:0);
            }
            barkMesh.Tube(c,rr,distant?7:12,1.8f);
            for(int i=0;i<(distant?8:13);i++)
            {
                float angle=i*2.39996f+Range(rng,-.22f,.22f);
                Vector3 dir=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle)); Vector3 side=Vector3.Cross(Vector3.up,dir);
                float length=Range(rng,1.44f,2.84f), arch=Range(rng,.31f,.87f), drop=Range(rng,.16f,.94f);
                Vector3 Crown(float t)=>c[7]+dir*(t*length)+Vector3.up*(arch*Mathf.Sin(t*Mathf.PI)-drop*t*t);
                int count=distant?8:17;
                for(int j=0;j<count;j++)
                {
                    float t=Mathf.Lerp(.12f,.96f,j/(count-1f)); float w=(.13f+.36f*Mathf.Sin(t*Mathf.PI))*Mathf.Lerp(1,.74f,t);
                    Vector3 p=Crown(t);
                    for(int s=-1;s<=1;s+=2)
                        leaves.Blade(p,p+dir*w*.96f+side*(w*s)-Vector3.up*w*.48f,Vector3.Cross(Vector3.up,(dir*.96f+side*s).normalized),distant?.092f:.053f,w*.23f,distant?1:3);
                    if(j<count-1) leaves.Blade(p,Crown(Mathf.Lerp(.12f,.96f,(j+1)/(count-1f))),side,.016f,0,1);
                }
            }
            string key="Palm "+index+(distant?" distant":" detail");
            return new[]{barkMesh.Save(key+" trunk"),leaves.Save(key+" leaves")};
        }

        static Mesh[] ReadFerns()
        {
            var blob=AssetDatabase.LoadAssetAtPath<TextAsset>(IslandArt+"FernMesh.bytes");
            using(var input=new BinaryReader(new MemoryStream(blob.bytes)))
            {
                var result=new Mesh[input.ReadInt32()];
                for(int g=0;g<result.Length;g++)
                {
                    int n=input.ReadInt32(),m=input.ReadInt32(); var v=new Vector3[n]; var normals=new Vector3[n]; var uv=new Vector2[n]; var idx=new int[m];
                    for(int i=0;i<n;i++) v[i]=new Vector3(input.ReadSingle(),input.ReadSingle(),input.ReadSingle());
                    for(int i=0;i<n;i++) normals[i]=new Vector3(input.ReadSingle(),input.ReadSingle(),input.ReadSingle());
                    for(int i=0;i<n;i++) uv[i]=new Vector2(input.ReadSingle(),input.ReadSingle());
                    for(int i=0;i<m;i++) idx[i]=input.ReadInt32();
                    result[g]=SaveMesh("Fern scan "+g,v,idx,uv); result[g].normals=normals; EditorUtility.SetDirty(result[g]);
                }
                return result;
            }
        }

        static void PopulateIsland(Transform env)
        {
            var trees=New("Wind-shaped palm grove",env); var shrubs=New("Fern colonies",env);
            var bark=Lit("Scanned wet bark",new Color(.77f,.72f,.65f),.26f);
            bark.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(IslandArt+"BarkColor.jpg")); bark.enableInstancing=true;
            var leaf=Lit("Palm leaf - dark green",new Color(.255f,.36f,.19f),.34f);
            leaf.SetFloat("_Cull",0); leaf.doubleSidedGI=true; leaf.enableInstancing=true;
            var fern=Lit("Fern scan - cutout",new Color(.80f,.83f,.73f),.31f);
            fern.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(IslandArt+"FernColor.png"));
            fern.SetFloat("_Cull",0); fern.SetFloat("_AlphaClip",1); fern.SetFloat("_Cutoff",.46f);
            fern.EnableKeyword("_ALPHATEST_ON"); fern.SetOverrideTag("RenderType","TransparentCutout"); fern.renderQueue=(int)RenderQueue.AlphaTest; fern.enableInstancing=true;
            foreach(var mat in new[]{bark,leaf,fern}) EditorUtility.SetDirty(mat);
            var near=new Mesh[3][]; var far=new Mesh[3][];
            for(int i=0;i<3;i++) { near[i]=Palm(i,false); far[i]=Palm(i,true); }
            var ferns=ReadFerns(); var rng=new Random(49076); var positions=new List<Vector2>();
            for(int i=0;i<290 && positions.Count<73;i++)
            {
                float z=Range(rng,10,68),x=Range(rng,-44,46);
                if(Mathf.Abs(x-TrailX(z))<2.5f || (z<17 && Mathf.Abs(x)<9)) continue;
                var point=new Vector2(x,z); if(positions.Exists(old=>(old-point).sqrMagnitude<14))continue;
                positions.Add(point);
                int j=positions.Count%3;
                var tree=New("Palm "+positions.Count,trees,new Vector3(x,Footing(x,z)-.095f,z));
                tree.localRotation=Quaternion.Euler(0,Range(rng,0,360),0); tree.localScale=Vector3.one*Range(rng,.72f,1.38f);
                var n=new[]{MeshObject("Near bark",tree,near[j][0],bark).GetComponent<Renderer>(),MeshObject("Near crown",tree,near[j][1],leaf).GetComponent<Renderer>()};
                var f=new[]{MeshObject("Distant bark",tree,far[j][0],bark).GetComponent<Renderer>(),MeshObject("Distant crown",tree,far[j][1],leaf).GetComponent<Renderer>()};
                foreach(var r in f) r.shadowCastingMode=ShadowCastingMode.Off;
                var lod=tree.gameObject.AddComponent<LODGroup>(); lod.SetLODs(new[]{new LOD(.155f,n), new LOD(.016f,f)}); lod.RecalculateBounds();
                if(z<55 && Mathf.Abs(x)<30)
                { var c=tree.gameObject.AddComponent<CapsuleCollider>(); c.center=Vector3.up*.95f; c.height=2.15f; c.radius=.21f; }
            }
            for(int i=0;i<102;i++)
            {
                float z=Range(rng,7.6f,55),x=Range(rng,-29,32);
                if(Mathf.Abs(x-TrailX(z))<1.48f) continue;
                var t=MeshObject("Fern",shrubs,ferns[i%ferns.Length],fern);
                t.localPosition=new Vector3(x,Footing(x,z)-.006f,z); t.localRotation=Quaternion.Euler(0,Range(rng,0,360),0);
                t.localScale=Vector3.one*Range(rng,.75f,2.2f);
                var r=t.GetComponent<Renderer>(); r.shadowCastingMode=ShadowCastingMode.Off;
                var lod=t.gameObject.AddComponent<LODGroup>(); lod.SetLODs(new[]{new LOD(.018f,new[]{r})}); lod.RecalculateBounds();
            }
            BuildWreck(env,bark);
        }

        static void BuildWreck(Transform env,Material bark)
        {
            var rng=new Random(46893);
            var root=New("Storm debris | stranded hull fragment and wet cargo",env);
            var hull=New("Torn hull ribs above swash",root,new Vector3(9.6f,Footing(9.6f,1.58f)+.10f,1.58f));
            hull.rotation=Quaternion.Euler(-5,25,10);
            for(int row=0;row<6;row++)
            {
                float along=(row-2.5f)*.61f;
                var rib=new IslandMesh(); var c=new Vector3[7]; var r=new float[7];
                for(int j=0;j<c.Length;j++)
                { float u=j/6f; c[j]=new Vector3(along,.11f+1.45f*u*u,1.78f*u); r[j]=Mathf.Lerp(.122f,.053f,u); }
                rib.Tube(c,r,6,1.4f); MeshObject("Exposed broken rib",hull,rib.Save("Rib fragment "+row),bark);
            }
            for(int row=0;row<7;row++)
            {
                float u=row/7f, y=.09f+1.45f*u*u;
                var board=Block("Splintered hull strake",hull,new Vector3(Range(rng,-.44f,.42f),y,1.78f*u),new Vector3(Range(rng,2.0f,3.85f),.072f,.29f),bark);
                board.localRotation=Quaternion.Euler(-Mathf.Atan(1.55f*u)*Mathf.Rad2Deg,0,Range(rng,-4,4));
            }
            var cHull=hull.gameObject.AddComponent<BoxCollider>(); cHull.center=new Vector3(0,.34f,.82f); cHull.size=new Vector3(3.1f,.66f,1.5f);
            GameObjectUtility.SetStaticEditorFlags(hull.gameObject,StaticEditorFlags.OccludeeStatic);
            for(int i=0;i<23;i++)
            {
                float x=Range(rng,-15,18),z=Range(rng,-.4f,4.9f);
                if(Mathf.Abs(x)<1.6f || Mathf.Abs(x+7.6f)<2.8f || Mathf.Abs(x-9.6f)<2.5f) continue;
                var t=Block("Waterlogged plank",root,new Vector3(x,Footing(x,z)+.047f,z),new Vector3(Range(rng,.48f,1.85f),Range(rng,.043f,.095f),Range(rng,.102f,.25f)),bark);
                t.localRotation=Quaternion.Euler(4,Range(rng,-80,80),Range(rng,-7,7));
            }
            var rope=new IslandMesh(); var chain=new Vector3[60]; var radii=new float[60];
            for(int i=0;i<chain.Length;i++)
            {
                float t=i/59f, a=t*14.4f, radius=.12f+.30f*t;
                float x=12.4f+Mathf.Cos(a)*radius+(t>.89f?(t-.89f)*8:0),z=3.8f+Mathf.Sin(a)*radius;
                chain[i]=new Vector3(x,Footing(x,z)+.022f+.024f*t,z); radii[i]=.019f;
            }
            rope.Tube(chain,radii,6,2.8f); MeshObject("Salt-soaked loose rope",root,rope.Save("Coiled towline"),khaki);
            var log=new IslandMesh(); log.Tube(new[]{new Vector3(-1.6f,.03f,0),new Vector3(-.7f,.095f,.06f),new Vector3(.67f,.15f,.15f),new Vector3(1.61f,.08f,.39f)},new[]{.16f,.22f,.14f,.048f},10,1.2f);
            log.Tube(new[]{new Vector3(-.35f,.11f,.07f),new Vector3(.14f,.38f,-.28f),new Vector3(.54f,.43f,-.62f)},new[]{.10f,.072f,.018f},7,1);
            var fallen=MeshObject("Fallen tree beside forest entrance",root,log.Save("Broken coastal trunk"),bark);
            fallen.position=new Vector3(-4.8f,Footing(-4.8f,15.4f),15.4f); fallen.rotation=Quaternion.Euler(-3,23,0);
        }
    }
}
