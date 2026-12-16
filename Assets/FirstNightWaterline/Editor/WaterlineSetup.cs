using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Random = System.Random;

namespace FirstNight.Waterline
{
    public static partial class WaterlineSetup
    {
        const string Root = "Assets/FirstNightWaterline/";
        const string Path = Root + "WaterlineV3.unity";
        static bool islandMode;
        static string Gen => Root + (islandMode ? "GeneratedIsland/" : "GeneratedV3/");
        static Mesh scannedRock;
        static Material scannedStone;
        static Material sand, water, orange, darkOrange, steel, rubber, fabric, denim, skin, cuff, rock, foam, khaki;
        static Mesh ball;

        [MenuItem("First Night/Waterline/Create or Open Demo")]
        public static void Open() => OpenDemo(false);

        static void OpenDemo(bool island)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            islandMode = island;
            string path = island ? IslandScene : Path;
            if (GraphicsSettings.currentRenderPipeline == null || !GraphicsSettings.currentRenderPipeline.GetType().Name.Contains("Universal"))
            { EditorUtility.DisplayDialog("Waterline", "Open or create a Universal 3D (URP) project first. This demo does not change your render pipeline.", "OK"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) != null)
            {
                var scene = EditorSceneManager.OpenScene(path);
                ConfigureSand(AssetDatabase.LoadAssetAtPath<Material>(Gen + "Sand - procedural.mat"));
                foreach (var root in scene.GetRootGameObjects())
                    if (root.TryGetComponent<WaterlinePlayer>(out var player) && ConfigureFoley(player))
                    {
                        EditorSceneManager.MarkSceneDirty(scene);
                        EditorSceneManager.SaveScene(scene);
                    }
                AssetDatabase.SaveAssets();
                return;
            }
            Build(path);
        }

        [MenuItem("First Night/Waterline/Build Windows Demo")]
        public static void BuildWindows() => BuildWindowsScene(Path, "FirstNight-Waterline.exe");

        static void BuildWindowsScene(string path, string executable)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null)
            { EditorUtility.DisplayDialog("Waterline", "Create or open the demo scene first.", "OK"); return; }
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64))
            { EditorUtility.DisplayDialog("Waterline", "Install Windows Build Support in Unity Hub.", "OK"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            string exe = EditorUtility.SaveFilePanel("Build only the demo scene", "", executable, "exe");
            if (string.IsNullOrEmpty(exe)) return;
            var options = new BuildPlayerOptions { scenes = new[] { path }, locationPathName = exe, target = BuildTarget.StandaloneWindows64, options = BuildOptions.None };
            var report = BuildPipeline.BuildPlayer(options);
            Debug.Log("Waterline Windows build: " + report.summary.result);
        }

        static void Build(string path)
        {
            if (islandMode) ValidateIslandAssets();
            string generatedFolder = Gen.TrimEnd('/');
            if (!AssetDatabase.IsValidFolder(generatedFolder))
            {
                AssetDatabase.CreateFolder(Root.TrimEnd('/'), System.IO.Path.GetFileName(generatedFolder));
                if (!AssetDatabase.IsValidFolder(generatedFolder))
                {
                    Debug.LogError("Waterline could not create the asset folder: " + generatedFolder);
                    return;
                }
            }
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sample = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball = sample.GetComponent<MeshFilter>().sharedMesh; UnityEngine.Object.DestroyImmediate(sample);
            sand = Mat("Sand - procedural", "FirstNight/Waterline Shore", Color.white, 0);
            ConfigureSand(sand);
            water = Mat("Sea - procedural", "FirstNight/Waterline Shore", Color.white, 0);
            water.SetFloat("_Water", 1); water.renderQueue = 2890; EditorUtility.SetDirty(water);
            orange = Lit("Weathered rescue orange", new Color(.64f,.237f,.08f), .33f);
            darkOrange = Lit("Dirty machinery orange", new Color(.31f,.102f,.041f), .26f);
            steel = Lit("Worn fittings", new Color(.29f,.32f,.31f), .55f); steel.SetFloat("_Metallic", .48f); EditorUtility.SetDirty(steel);
            rubber = Lit("Black rubber", new Color(.083f,.090f,.083f), .28f);
            fabric = Lit("Wet field jacket", new Color(.21f,.255f,.222f), .39f);
            cuff = Lit("Stitched hem", new Color(.13f,.166f,.147f), .29f);
            denim = Lit("Wet charcoal trousers", new Color(.139f,.168f,.181f), .34f);
            skin = Lit("Hands", new Color(.66f,.433f,.325f), .35f);
            rock = Lit("Dark sandstone", new Color(.295f,.278f,.246f), .26f);
            foam = Lit("Lifeboat interior", new Color(.46f,.48f,.427f), .28f);
            khaki = Lit("Driftwood", new Color(.265f,.195f,.143f), .22f);
            Coat(rock,"RockTone",new Vector2(2,2)); Coat(fabric,"ClothTone",new Vector2(3,2)); Coat(denim,"ClothTone",new Vector2(2,2));

            ConfigureScans();
            var env = New("01 | Waterline environment");
            var seaGO = MeshObject("Moving nearshore swash and horizon", env, Grid("SeaGrid", -215, 215, -260, 2, 150, 144, true), water);
            seaGO.GetComponent<MeshRenderer>().receiveShadows = false;
            var ground = MeshObject("Sloping shore",env, Grid("BeachGrid",islandMode?-80:-220,islandMode?80:220,-19,islandMode?ShoreJoin:63,1,1,false),sand);
            ground.gameObject.AddComponent<MeshCollider>().sharedMesh = ground.GetComponent<MeshFilter>().sharedMesh;
            if(islandMode) { SetIslandLighting(); BuildIslandTerrain(env); }
            else SetLighting();

            var rng = new Random(5712);
            Mesh[] stones = new Mesh[6];
            for (int i=0;i<stones.Length;i++) stones[i] = Stone("Stone-"+i, rng);
            for (int i=0;i<54;i++)
            {
                float x = Range(rng, -48, 53), z = Range(rng, -1.5f, 28);
                if (Mathf.Abs(x) < 2 && z < 2 || Mathf.Abs(x+7)<2.5f && z < 3) continue;
                float size = Range(rng,.045f,.29f);
                PlaceRock(env,stones[i%6],x,z,size,Range(rng,0,360),.55f);
            }
            PlaceRock(env,stones[0],-11.8f,3.7f,2.35f,197,1,true);
            PlaceRock(env,stones[1],-12.95f,4.58f,1.53f,41,1,true);
            PlaceRock(env,stones[2],4.8f,2.2f,1.12f,114,1,true);
            for (int i=0;i<35;i++)
            {
                float x = i < 26 ? Range(rng, 13, 48) : Range(rng, -49, -27);
                float z = Range(rng, 6, 30);
                PlaceRock(env,stones[i%6],x,z,Range(rng,.9f,5.2f),Range(rng,0,360),Range(rng,.8f,1.45f),i%7==0);
            }
            for (int i=0;i<16;i++)
            {
                float x=Range(rng,-37,39), z=Range(rng,1.2f,15);
                if (Vector2.Distance(new Vector2(x,z),new Vector2(-7,1)) < 3) continue;
                var branch=Ball("Waterlogged driftwood",env,new Vector3(x,Footing(x,z)+.03f,z),new Vector3(Range(rng,.2f,.85f),.054f,.082f),khaki);
                branch.localRotation=Quaternion.Euler(0,Range(rng,0,360),Range(rng,-7,7));
            }
            var boat = BuildBoat(env, out Transform locker, out Transform lid);
            boat.position = new Vector3(-7.6f,WaterlinePlayer.Ground(1.15f)+.14f,1.15f);
            boat.rotation = Quaternion.Euler(4, -65, 9);
            if (islandMode) locker.position = new Vector3(-6.4f,Footing(-6.4f,3.5f)+.20f,3.5f);
            var surf = New("Surf bed", env).gameObject.AddComponent<AudioSource>();
            surf.clip = Clip("Surf"); surf.loop = true; surf.spatialBlend = 0; surf.volume = .7f; surf.playOnAwake = true;
            if(islandMode) PopulateIsland(env);
            BuildPlayer(locker,lid,surf);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene,path)) { Debug.LogError("First Night could not save " + path); return; }
            AssetDatabase.SaveAssets();
            Debug.Log("First Night scene ready: " + path + ". Press Play.");
        }

        static void SetLighting()
        {
            var sky = Mat("Hazy coastal dusk","Skybox/Procedural",Color.white,0);
            sky.SetFloat("_SunSize",.035f); sky.SetFloat("_SunSizeConvergence",5);
            sky.SetFloat("_AtmosphereThickness",1.26f); sky.SetColor("_SkyTint",new Color(.53f,.56f,.63f));
            sky.SetColor("_GroundColor",new Color(.36f,.31f,.29f)); sky.SetFloat("_Exposure",.91f);
            EditorUtility.SetDirty(sky);
            var l = New("Low sun").gameObject.AddComponent<Light>();
            l.type=LightType.Directional; l.transform.rotation=Quaternion.Euler(9,29,0); l.color=new Color(1,.775f,.59f); l.intensity=1.29f;
            l.shadows=LightShadows.Soft; l.shadowStrength=.72f; l.shadowBias=.055f; l.shadowNormalBias=.32f;
            RenderSettings.skybox=sky; RenderSettings.sun=l;
            RenderSettings.ambientMode=AmbientMode.Trilight;
            RenderSettings.ambientSkyColor=new Color(.50f,.55f,.62f);
            RenderSettings.ambientEquatorColor=new Color(.37f,.36f,.35f);
            RenderSettings.ambientGroundColor=new Color(.24f,.226f,.211f);
            RenderSettings.fog=true; RenderSettings.fogMode=FogMode.ExponentialSquared; RenderSettings.fogColor=new Color(.63f,.58f,.52f); RenderSettings.fogDensity=.0085f;
        }

        static void BuildPlayer(Transform locker, Transform lid,AudioSource surf)
        {
            var root=New(islandMode ? "02 | First-person controller" : "02 | First-person body",null,new Vector3(0,WaterlinePlayer.Ground(.02f)+.008f,.02f));
            var p=root.gameObject.AddComponent<WaterlinePlayer>();
            var motor=root.GetComponent<CharacterController>(); motor.center=Vector3.up*.91f; motor.height=1.82f; motor.radius=.27f; motor.stepOffset=.25f; motor.skinWidth=.025f; motor.minMoveDistance=0;
            var audio=root.GetComponent<AudioSource>(); audio.playOnAwake=false; audio.spatialBlend=0;
            var eye=New("Eyes / Camera", root,Vector3.up*1.67f);
            p.eyes=eye.gameObject.AddComponent<Camera>(); p.eyes.nearClipPlane=.045f; p.eyes.farClipPlane=330; p.eyes.fieldOfView=70; p.eyes.allowHDR=true; eye.tag="MainCamera";
            eye.gameObject.AddComponent<AudioListener>();
            p.surf=surf; p.locker=locker;p.lid=lid;
            p.sandStep=Clip("SandStep"); p.wetStep=Clip("WetStep");
            ConfigureFoley(p);
            p.torch=New("Torch beam",eye,new Vector3(.18f,-.12f,.13f)).gameObject.AddComponent<Light>();
            p.torch.type=LightType.Spot; p.torch.range=17; p.torch.spotAngle=48; p.torch.innerSpotAngle=21; p.torch.intensity=2.6f; p.torch.color=new Color(.97f,.97f,1); p.torch.enabled=false;
            if (islandMode) { ConfigureIslandPlayer(p); return; }
            p.torso=MeshObject("Jacket",root,Profile("Torso",new[]{-.345f,-.25f,-.08f,.11f,.22f,.26f},new[]{.126f,.152f,.161f,.197f,.198f,.116f},new[]{.085f,.112f,.120f,.118f,.095f,.067f}),fabric);
            p.hips=Ball("Trouser waist",root,Vector3.zero,new Vector3(.315f,.26f,.221f),denim);
            Ball("Jacket zipper",p.torso,new Vector3(0,-.039f,.109f),new Vector3(.019f,.475f,.017f),cuff);
            var upper=Profile("Upper sleeve",new[]{-.50f,-.37f,.19f,.43f,.5f},new[]{.042f,.061f,.075f,.066f,.035f},new[]{.044f,.059f,.070f,.064f,.035f});
            var lower=Profile("Lower sleeve",new[]{-.50f,-.40f,-.22f,.29f,.50f},new[]{.032f,.040f,.049f,.062f,.038f},new[]{.033f,.037f,.048f,.054f,.038f});
            var legA=Profile("Upper trousers",new[]{-.5f,-.36f,.17f,.40f,.5f},new[]{.056f,.063f,.090f,.097f,.073f},new[]{.056f,.065f,.095f,.092f,.065f});
            var legB=Profile("Lower trousers",new[]{-.5f,-.36f,.14f,.37f,.5f},new[]{.041f,.051f,.071f,.058f,.05f},new[]{.046f,.054f,.068f,.062f,.045f});
            p.upperArm=new Transform[2]; p.forearm=new Transform[2]; p.hand=new Transform[2]; p.thigh=new Transform[2]; p.shin=new Transform[2]; p.shoe=new Transform[2];
            for(int i=0;i<2;i++)
            {
                float s=i==0?-1:1; string side=i==0?"Left ":"Right ";
                p.upperArm[i]=MeshObject(side+"upper sleeve",root,upper,fabric); p.forearm[i]=MeshObject(side+"forearm",root,lower,fabric);
                p.thigh[i]=MeshObject(side+"thigh",root,legA,denim); p.shin[i]=MeshObject(side+"calf",root,legB,denim);
                var foot=p.shoe[i]=New(side+"boot",root);
                Ball("Leather upper",foot,new Vector3(0,-.015f,.056f),new Vector3(.116f,.115f,.226f),cuff);
                Ball("Toe cap",foot,new Vector3(0,-.038f,.141f),new Vector3(.111f,.071f,.128f),rubber);
                Ball("Sole",foot,new Vector3(0,-.062f,.073f),new Vector3(.124f,.033f,.253f),rubber);
                for (int j=0;j<3;j++) Ball("Lace",foot,new Vector3(0,.034f-j*.005f,.024f+j*.024f),new Vector3(.071f,.011f,.014f),steel);
                var hand=p.hand[i]=New(side+"hand",root);
                Ball("Palm",hand,new Vector3(0,-.003f,.034f),new Vector3(.081f,.035f,.102f),skin);
                Ball("Wrist",hand,new Vector3(0,0,-.016f),new Vector3(.060f,.034f,.063f),skin);
                Block("Wet cuff seam",hand,new Vector3(0,.003f,-.042f),new Vector3(.065f,.043f,.032f),cuff);
                for (int j=0;j<4;j++)
                {
                    var finger=Ball("Finger",hand,new Vector3(s*(.027f-.0184f*j),-.006f,.090f+(j==1?.006f:0)-(j==3?.010f:0)),new Vector3(.019f,.021f,j==3?.073f:.085f),skin);
                    finger.localRotation=Quaternion.Euler(9,(j-1.5f)*s*4,0);
                }
                var thumb=Ball("Thumb",hand,new Vector3(-s*.043f,-.001f,.045f),new Vector3(.026f,.028f,.062f),skin);
                thumb.localRotation=Quaternion.Euler(0,-s*31,0);
                if(i==1)
                {
                    p.gripDigits=new Transform[5];
                    for(int j=0;j<4;j++) p.gripDigits[j]=hand.GetChild(3+j);
                    p.gripDigits[4]=thumb;
                    p.heldTorch=New("Held torch",hand,new Vector3(-.003f,-.023f,.061f));
                    TorchModel(p.heldTorch);
                    p.torch.transform.SetParent(p.heldTorch,false);
                    p.torch.transform.localPosition=new Vector3(0,0,.143f);
                    p.heldTorch.gameObject.SetActive(false);
                }
            }
        }

        static Transform BuildBoat(Transform parent,out Transform locker,out Transform lid)
        {
            var boat=New(islandMode ? IslandBoatRoot : "Damaged rescue dinghy",parent);
            var visual = islandMode ? New(IslandBoatFallback,boat) : boat;
            MeshObject("Hull outer skin",visual,Hull("Hull outer",false),orange);
            MeshObject("Molded interior",visual,Hull("Hull inner",true),foam);
            for(int i=0;i<2;i++)
            {
                float side=i==0?-1:1;
                MeshObject("Continuous rubber gunwale",visual,Rail("Gunwale-"+i,side),rubber);
                for(int j=0;j<4;j++)
                {
                    float z=-1.06f+j*.52f;
                    Ball("Fastener",visual,new Vector3(side*(Beam(z)-.067f),.446f,z),new Vector3(.038f,.039f,.038f),steel);
                }
            }
            for(int i=0;i<2;i++)
            {
                Ball("Molded bench",visual,new Vector3(0,.35f,-.88f+i*1.11f),new Vector3(1.25f,.12f,.42f),foam);
                if(i==0) { var cover=Ball("Collapsed wet canvas",visual,new Vector3(-.29f,.404f,-.91f),new Vector3(.57f,.105f,.34f),fabric); cover.localRotation=Quaternion.Euler(8,-21,15); }
            }
            for(int i=0;i<7;i++) Ball("Floor rib",visual,new Vector3(0,.113f,-1.05f+i*.32f),new Vector3(.91f,.048f,.094f),foam);
            var obstacle=New("Hull collision",visual,new Vector3(0,-.045f,0)); var col=obstacle.gameObject.AddComponent<BoxCollider>(); col.size=new Vector3(1.30f,.33f,2.59f);
            locker=New(islandMode ? "Lifeboat equipment locker on the sand" : "Equipment locker under the stern bench",islandMode ? parent : boat,new Vector3(.30f,.15f,-.88f));
            locker.localRotation=Quaternion.Euler(0,-90,0);
            var box=New("Locker shell",locker);
            Block("Locker base",box,new Vector3(0,-.04f,0),new Vector3(.56f,.10f,.40f),darkOrange);
            for(int i=0;i<2;i++)
            {
                float sign=i==0?-1:1;
                Block("Locker side",box,new Vector3(sign*.262f,.061f,0),new Vector3(.037f,.115f,.41f),orange);
                Block("Locker side",box,new Vector3(0,.062f,sign*.185f),new Vector3(.53f,.115f,.040f),orange);
            }
            var torch=New("Waterproof handheld torch",locker,new Vector3(.02f,.039f,.015f));
            torch.localRotation=Quaternion.Euler(0,-37,0);
            TorchModel(torch);
            lid=New("Hinged lid",locker,new Vector3(0,.135f,.19f));
            locker.localScale=Vector3.one*(islandMode ? 1.18f : .77f);
            Block("Low lid",lid,new Vector3(0,0,-.193f),new Vector3(.57f,.037f,.409f),darkOrange);
            Ball("Recessed grip",lid,new Vector3(0,.014f,-.316f),new Vector3(.17f,.018f,.036f),rubber);
            return boat;
        }

        static void TorchModel(Transform torch)
        {
            Ball("Torch handle",torch,Vector3.zero,new Vector3(.061f,.061f,.213f),rubber);
            Ball("Torch head",torch,new Vector3(0,0,.078f),new Vector3(.088f,.088f,.103f),steel);
            Ball("Torch lens",torch,new Vector3(0,0,.126f),new Vector3(.068f,.068f,.022f),foam);
        }
        static float Beam(float z) => .79f*Mathf.Pow(Mathf.Clamp01(1-Mathf.Pow(Mathf.Abs(z/1.83f),2.05f)),.67f);
        static Mesh Rail(string name,float side)
        {
            const int r=9, z=56; var v=new Vector3[(z+1)*(r+1)];
            for(int j=0;j<=z;j++) for(int k=0;k<=r;k++)
            {
                float zz=Mathf.Lerp(-1.83f,1.83f,j/(float)z), a=k*Mathf.PI*2/r;
                v[j*(r+1)+k]=new Vector3(side*Beam(zz)+Mathf.Cos(a)*.039f,.449f+Rake(zz)+Mathf.Sin(a)*.033f,zz);
            }
            return SaveMesh(name,v,Quads(r,z,true));
        }
        static float Rake(float z) => .18f*Mathf.Pow(Mathf.Clamp01(Mathf.Abs(z/1.75f)),6);
        static Mesh Hull(string name, bool inside)
        {
            const int x=18, z=30;
            var verts=new Vector3[(x+1)*(z+1)];
            for(int j=0;j<=z;j++) for(int k=0;k<=x;k++)
            {
                float zz=Mathf.Lerp(-1.83f,1.83f,j/(float)z), s=Mathf.Lerp(-1,1,k/(float)x);
                float b=Mathf.Max(.001f,Beam(zz)-(inside?.036f:0));
                float end=Mathf.Pow(Mathf.Abs(zz/1.83f),8);
                verts[j*(x+1)+k]=new Vector3(b*s,Mathf.Lerp((inside?.078f:.032f)+.41f*Mathf.Pow(Mathf.Abs(s),2.45f),.449f,end)+Rake(zz),zz);
            }
            return SaveMesh(name,verts,Quads(x,z,!inside));
        }

        static Mesh Grid(string name,float x0,float x1,float z0,float z1,int nx,int nz,bool sea)
        {
            var v = new Vector3[(nx+1)*(nz+1)];
            for(int j=0;j<=nz;j++) for(int i=0;i<=nx;i++)
            {
                float u=j/(float)nz;
                float z=sea ? (u<.42f ? Mathf.Lerp(z0,-15,Mathf.Pow(u/.42f,.48f)) : Mathf.Lerp(-15,z1,(u-.42f)/.58f)) : Mathf.Lerp(z0,z1,u);
                float x=Mathf.Lerp(x0,x1,i/(float)nx);
                if(sea)
                {
                    float q=2f*i/nx-1, a=Mathf.Abs(q);
                    x=Mathf.Sign(q)*(a<.50f? a*68:Mathf.Lerp(34,215,(a-.50f)*2));
                }
                v[j*(nx+1)+i]=new Vector3(x,sea?0:WaterlinePlayer.Ground(z),z);
            }
            var mesh=SaveMesh(name,v,Quads(nx,nz,false));
            if(sea) { mesh.bounds=new Bounds(new Vector3(0,0,-130),new Vector3(430,4,264)); EditorUtility.SetDirty(mesh); }
            return mesh;
        }
        static int[] Quads(int nx,int nz,bool flip)
        {
            int[] indices=new int[nx*nz*6]; int t=0;
            for(int j=0;j<nz;j++) for(int i=0;i<nx;i++)
            {
                int a=j*(nx+1)+i, b=a+nx+1;
                indices[t++]=a; indices[t++]=flip?a+1:b; indices[t++]=flip?b:a+1;
                indices[t++]=a+1; indices[t++]=flip?b+1:b; indices[t++]=flip?b:b+1;
            }
            return indices;
        }
        static Mesh Profile(string name,float[] y,float[] rx,float[] rz)
        {
            const int n=22;
            var v=new Vector3[(n+1)*(y.Length+2)];
            for(int j=0;j<y.Length+2;j++) for(int i=0;i<=n;i++)
            {
                float a=i*Mathf.PI*2/n;
                int row=Mathf.Clamp(j-1,0,y.Length-1);
                float taper=j==0||j==y.Length+1?.025f:1;
                v[j*(n+1)+i]=new Vector3(Mathf.Cos(a)*rx[row]*taper,y[row]+(j==0?-.004f:j==y.Length+1?.004f:0),Mathf.Sin(a)*rz[row]*taper);
            }
            var uv=new Vector2[v.Length];
            for(int j=0;j<y.Length+2;j++) for(int i=0;i<=n;i++) uv[j*(n+1)+i]=new Vector2(i/(float)n,j/(float)(y.Length+1));
            return SaveMesh(name,v,Quads(n,y.Length+1,false),uv);
        }
        static Mesh Stone(string name,Random r)
        {
            var v=ball.vertices; var idx=ball.triangles;
            for(int i=0;i<v.Length;i++)
            {
                var p=v[i]; float f=.76f+Mathf.PerlinNoise(p.x*3.22f+rSeed(name),p.z*3.84f+p.y*2.20f)*.54f;
                v[i]=new Vector3(p.x*f, p.y*f*.79f+Mathf.Abs(p.x)*.22f,p.z*f*.89f);
            }
            return SaveMesh(name,v,idx,ball.uv);
        }
        static float rSeed(string n) => (n[n.Length-1]-'0')*19.781f;
        static void ConfigureScans()
        {
            string folder=Root+"Scans/";
            scannedRock=null;
            var model=AssetDatabase.LoadAssetAtPath<GameObject>(folder+"Boulder.obj");
            if (model!=null) scannedRock=model.GetComponentInChildren<MeshFilter>()?.sharedMesh;
            if(scannedRock==null) return;
            string path=folder+"BoulderNormal.jpg";
            if(AssetImporter.GetAtPath(path) is TextureImporter n && n.textureType!=TextureImporterType.NormalMap)
            { n.textureType=TextureImporterType.NormalMap; n.SaveAndReimport(); }
            scannedStone=Lit("Photogrammetry boulder",new Color(.78f,.77f,.70f),.22f);
            scannedStone.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(folder+"BoulderColor.jpg"));
            scannedStone.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>(path));
            scannedStone.EnableKeyword("_NORMALMAP"); EditorUtility.SetDirty(scannedStone);
        }
        static void PlaceRock(Transform p,Mesh m,float x,float z,float s,float angle,float k,bool scan=false)
        {
            bool useScan=scan && scannedRock!=null;
            var t=MeshObject("Sandstone",p,m,rock); t.localScale=new Vector3(s*1.64f,s*k,s*1.43f);
            t.position=new Vector3(x,Footing(x,z)+s*.21f,z); t.rotation=Quaternion.Euler(6,angle,11);
            if (s>.65f) t.gameObject.AddComponent<MeshCollider>().sharedMesh=m;
            if (!useScan) return;
            var visual=MeshObject("Boulder scan",t,scannedRock,scannedStone);
            visual.localScale=new Vector3(.78f,1,.66f); visual.localPosition=new Vector3(.056f,-.45f,.02f);
            var lod=t.gameObject.AddComponent<LODGroup>();
            lod.SetLODs(new[]{new LOD(.10f,new Renderer[]{visual.GetComponent<MeshRenderer>()}),new LOD(.008f,new Renderer[]{t.GetComponent<MeshRenderer>()})});
            lod.RecalculateBounds();
        }
        static Mesh SaveMesh(string name, Vector3[] vertices, int[] tris, Vector2[] uv=null)
        {
            var m=new Mesh{name=name}; m.vertices=vertices;m.triangles=tris; if(uv!=null) m.uv=uv; m.RecalculateNormals();m.RecalculateBounds();
            string path=Gen+name+".asset"; var old=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(old!=null) { EditorUtility.CopySerialized(m,old); UnityEngine.Object.DestroyImmediate(m); return old; }
            AssetDatabase.CreateAsset(m,path);return m;
        }
        static Transform New(string name,Transform p=null,Vector3 pos=default)
        {
            var t=new GameObject(name).transform; t.SetParent(p,false); t.localPosition=pos; return t;
        }
        static Transform MeshObject(string name,Transform p,Mesh mesh,Material m)
        {
            var t=New(name,p); t.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var mr=t.gameObject.AddComponent<MeshRenderer>(); mr.sharedMaterial=m;
            if (m==water) mr.shadowCastingMode=ShadowCastingMode.Off;
            return t;
        }
        static Transform Ball(string name,Transform p,Vector3 pos,Vector3 scale,Material mat)
        {
            var t=MeshObject(name,p,ball,mat); t.localPosition=pos;t.localScale=scale;return t;
        }
        static Transform Block(string name,Transform p,Vector3 pos,Vector3 scale,Material mat)
        {
            var g=GameObject.CreatePrimitive(PrimitiveType.Cube); g.name=name;
            UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());
            var t=g.transform;t.SetParent(p,false);t.localPosition=pos;t.localScale=scale;g.GetComponent<MeshRenderer>().sharedMaterial=mat;return t;
        }
        static void BeamPart(string name,Transform p,Vector3 a,Vector3 b,float width,Material m)
        {
            var t=Block(name,p,(a+b)*.5f,new Vector3(width,width,(a-b).magnitude+.040f),m);t.localRotation=Quaternion.LookRotation(b-a);
        }
        static Material Lit(string name, Color color,float gloss) => Mat(name,"Universal Render Pipeline/Lit",color,gloss);
        static Material Mat(string name,string shader,Color color,float gloss)
        {
            string path=Gen+name+".mat"; var m=AssetDatabase.LoadAssetAtPath<Material>(path); var sh=Shader.Find(shader);
            if(sh==null) throw new InvalidOperationException("Missing shader: "+shader);
            if(m==null) { m=new Material(sh){name=name}; AssetDatabase.CreateAsset(m,path); } else m.shader=sh;
            if(m.HasProperty("_BaseColor")) m.SetColor("_BaseColor",color);
            if(m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness",gloss);
            EditorUtility.SetDirty(m); return m;
        }
        static void Coat(Material m,string file,Vector2 scale)
        {
            m.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"Textures/"+file+".png"));
            m.SetTextureScale("_BaseMap",scale); EditorUtility.SetDirty(m);
        }
        static void ConfigureSand(Material m)
        {
            if (m == null) return;
            string packedPath = Root + "Textures/BeachNormalRough.png";
            if (AssetImporter.GetAtPath(packedPath) is TextureImporter importer && (importer.sRGBTexture || importer.textureCompression != TextureImporterCompression.Uncompressed))
            {
                importer.sRGBTexture = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            var color = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "Textures/BeachAlbedo.jpg");
            var surface = AssetDatabase.LoadAssetAtPath<Texture2D>(packedPath);
            if (color == null || surface == null) return;
            m.SetTexture("_SandColor", color);
            m.SetTexture("_SandSurface", surface);
            m.SetFloat("_SandScan", 1);
            EditorUtility.SetDirty(m);
        }
        static bool ConfigureFoley(WaterlinePlayer p)
        {
            var breath = Clip(islandMode ? "IslandWakeBreath" : "WakeBreath");
            var rise = Clip(islandMode ? "IslandRiseBreath" : "RiseBreath");
            var fa=Clip("WakeVoiceFa"); var en=Clip("WakeVoiceEn");
            bool changed = false;
            if (p.exertion == null && breath != null) { p.exertion=breath; changed=true; }
            if (p.getUpEffort == null && rise != null) { p.getUpEffort=rise; changed=true; }
            if (p.wakeVoiceFa == null && fa != null) { p.wakeVoiceFa=fa; changed=true; }
            if (p.wakeVoiceEn == null && en != null) { p.wakeVoiceEn=en; changed=true; }
            var dry = new[] { Clip("SandStepB"), Clip("SandStepC"), Clip("SandStepD") };
            var wet = new[] { Clip("WetStepB"), Clip("WetStepC"), Clip("WetStepD") };
            if (!SameClips(p.dryAlternates, dry)) { p.dryAlternates = dry; changed = true; }
            if (!SameClips(p.wetAlternates, wet)) { p.wetAlternates = wet; changed = true; }
            if (changed) EditorUtility.SetDirty(p);
            return changed;
        }
        static bool SameClips(AudioClip[] a, AudioClip[] b)
        {
            if (a == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
        static AudioClip Clip(string name)=>AssetDatabase.LoadAssetAtPath<AudioClip>(Root+"Audio/"+name+".wav");
        static float Range(Random r,float a,float b)=>Mathf.Lerp(a,b,(float)r.NextDouble());
    }
}
