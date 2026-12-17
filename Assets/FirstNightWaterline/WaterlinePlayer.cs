using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace FirstNight.Waterline
{
    [RequireComponent(typeof(CharacterController), typeof(AudioSource))]
    public sealed class WaterlinePlayer : MonoBehaviour
    {
        public Camera eyes;
        public Transform torso, hips;
        public Transform[] upperArm, forearm, hand, thigh, shin, shoe;
        public AudioClip sandStep, wetStep, exertion, getUpEffort;
        public AudioClip[] dryAlternates, wetAlternates;
        [Tooltip("Optional recorded dialogue; leave empty for subtitles only.")]
        public AudioClip wakeVoiceFa, wakeVoiceEn;
        public Light torch;
        public Transform locker, lid, heldTorch;
        public Transform[] gripDigits;
        Vector3 lockerRest;
        float lockerSlide, torchLift;
        Vector2 recoverySide;
        bool recovering;
        float recoveryAge;
        public AudioSource surf;
        public bool persian = true;
        [Tooltip("Use the island exploration limits and a camera-mounted torch without the placeholder body.")]
        public bool islandExploration;
        bool lockerReachable;
        const float AwakeTime = 15.2f;
        const float VoiceTime = 5.7f;
        const float OpeningWaveDelay = .56f;
        float age, waveTime, yaw = -148, pitch = 12, vertical, phase, stride, torchPickupAge;
        int lastDry = -1, lastWet = -1;
        bool awake, hasTorch, open, hud = true;
        // Read-only timing for the optional humanoid overlay; skipping still belongs to this controller.
        internal float OpeningTime => Mathf.Min(age, AwakeTime);
        Vector3 velocity;
        CharacterController motor;
        AudioSource foley;
        Texture2D eyelid;
        GUIStyle prompt;

        public static float Ground(float z) => z * .115f;
        public static float Edge(float x, float t) => -1.08f + .75f * Mathf.Sin(t * 1.48f + x * .071f + .23f * Mathf.Sin(x * .24f + t * .29f)) + .18f * Mathf.Sin(t * 3.1f + x * .13f) + .13f * Mathf.Sin(t * .71f - x * .18f) + .05f * Mathf.Sin(x * .92f - t * 1.2f);
        void Start()
        {
            motor = GetComponent<CharacterController>(); foley = GetComponent<AudioSource>();
            if(locker!=null) lockerRest=locker.localPosition;
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            motor.enabled = false;
            waveTime = -OpeningWaveDelay;
            Shader.SetGlobalFloat("_WaterlineTime", waveTime);
            eyelid = new Texture2D(1, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int i = 0; i < 64; i++) eyelid.SetPixel(0, i, new Color(.013f, .009f, .008f, 1f - Mathf.SmoothStep(0, 1, i / 63f)));
            eyelid.Apply();
            WakePose(0);
        }
        void OnDestroy() { if (eyelid != null) Destroy(eyelid); }
        static float Ease(float a, float b, float t) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, t));

        void Update()
        {
            float dt = Time.deltaTime;
            float previousAge = age;
            age += dt;
            // Skipping the wake-up should not jump the water forward by several seconds.
            waveTime += dt;
            Shader.SetGlobalFloat("_WaterlineTime", waveTime);
            if (surf != null) surf.volume = Mathf.Lerp(.76f, .20f, Mathf.InverseLerp(-1, 19, transform.position.z));
            InputSample(out Vector2 move, out Vector2 look, out bool escape, out bool click, out bool use, out bool light, out bool language, out bool interfaceKey, out bool skip);
            if (language) { persian = !persian; prompt = null; }
            if (interfaceKey) hud = !hud;
            if (escape) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            if (click) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
            if (!awake)
            {
                if (skip) { age = AwakeTime; foley.Stop(); }
                else if (age < AwakeTime)
                {
                    if (Crossed(previousAge, age, 1.15f)) WakeSound(exertion, islandExploration ? .72f : .25f);
                    if (Crossed(previousAge, age, VoiceTime)) WakeSound(persian ? wakeVoiceFa : wakeVoiceEn, .82f);
                    if (Crossed(previousAge, age, 11.55f)) WakeSound(getUpEffort, islandExploration ? .85f : .48f);
                }
                WakePose(Mathf.Min(age,AwakeTime));
                if (age >= AwakeTime)
                {
                    awake = true; motor.enabled = true; recovering = !skip; recoveryAge = 0;
                    Vector3 side=transform.right; recoverySide=new Vector2(side.x,side.z);
                }
                return;
            }
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                yaw = Mathf.Repeat(yaw + look.x + 180, 360) - 180;
                pitch = Mathf.Clamp(pitch - look.y, -83, 86);
            }
            else { move = Vector2.zero; use = light = false; }
            transform.rotation = Quaternion.Euler(0, yaw, 0);
            move = Vector2.ClampMagnitude(move, 1);
            float wet = Mathf.InverseLerp(.8f, -2.9f, transform.position.z);
            float balanceDelta=0;
            if(recovering)
            {
                float before=recoveryAge; recoveryAge+=dt;
                balanceDelta=SideStep(recoveryAge)-SideStep(before);
                if(Crossed(before,recoveryAge,.46f)) WakeSound(wetStep,.32f);
                if(recoveryAge>=1.42f) recovering=false;
            }
            Vector3 target = transform.TransformDirection(new Vector3(move.x, 0, move.y)) * Mathf.Lerp(2.65f, 1.65f, wet) * (recovering ? Mathf.Lerp(.40f,1,Ease(.36f,1.29f,recoveryAge)) : 1);
            velocity = Vector3.MoveTowards(velocity, target, (move.sqrMagnitude > .01f ? 7f : 10f) * dt);
            vertical = motor.isGrounded ? -1.7f : Mathf.Max(vertical - 16 * dt, -14);
            Vector3 old = transform.position;
            Vector3 step = velocity * dt + new Vector3(recoverySide.x,0,recoverySide.y)*balanceDelta;
            step.x = Mathf.Clamp(old.x + step.x, islandExploration ? -49 : -37, islandExploration ? 51 : 42) - old.x;
            step.z = Mathf.Clamp(old.z + step.z, -5, islandExploration ? 66 : 35) - old.z;
            step.y = vertical * dt;
            motor.Move(step);
            Vector3 local = transform.InverseTransformDirection(transform.position - old); local.y = 0;
            float speed = dt > 0 ? local.magnitude / dt : 0;
            stride = Mathf.MoveTowards(stride, Mathf.Clamp01(speed / 2.65f), 4.1f * dt);
            int half = Mathf.FloorToInt(phase * 2f);
            phase += local.magnitude / 1.62f;
            if (Mathf.FloorToInt(phase * 2f) != half && motor.isGrounded && speed > .3f)
            {
                float shore = Mathf.Max(.12f, Edge(transform.position.x, waveTime) + (islandExploration ? .76f : .28f));
                bool damp = transform.position.z < shore;
                AudioClip clip = damp ? PickStep(wetStep, wetAlternates, ref lastWet) : PickStep(sandStep, dryAlternates, ref lastDry);
                if (clip != null)
                {
                    foley.pitch = Random.Range(.96f, 1.04f);
                    foley.PlayOneShot(clip, Random.Range(.28f, .35f) * Mathf.Lerp(.55f, 1, stride));
                }
            }
            lockerReachable = !hasTorch && (hud || use) && CanReach();
            if (use && lockerReachable)
            {
                if (!open) open = true;
                else if (lockerSlide >= .99f)
                {
                    hasTorch = true;
                    torchPickupAge = age;
                    if (locker.childCount > 1) locker.GetChild(1).gameObject.SetActive(false);
                    if (heldTorch != null) heldTorch.gameObject.SetActive(true);
                }
            }
            if(open && lid!=null && lockerSlide<1)
            {
                lockerSlide=Mathf.MoveTowards(lockerSlide,1,dt*1.6f);
                if(gripDigits!=null && gripDigits.Length==5)
                    locker.localPosition=lockerRest + Vector3.right * (.28f*Ease(0,.57f,lockerSlide));
                lid.localRotation=Quaternion.Euler(106*Ease(.45f,1,lockerSlide),0,0);
            }
            if (light && hasTorch) torch.enabled = !torch.enabled;
            torchLift=Mathf.MoveTowards(torchLift,hasTorch ? (torch.enabled?1:.62f) : 0,dt*3.5f);
            WalkPose(local.sqrMagnitude > .000001f ? local.normalized : Vector3.forward);
        }

        static bool Crossed(float before, float now, float cue) => before < cue && now >= cue;
        void WakeSound(AudioClip clip, float volume)
        {
            if (clip == null) return;
            foley.pitch = 1;
            foley.PlayOneShot(clip, volume);
        }
        static AudioClip PickStep(AudioClip fallback, AudioClip[] alternates, ref int last)
        {
            int count = 1 + (alternates == null ? 0 : alternates.Length);
            int choice = Random.Range(0, count);
            if (count > 1 && choice == last) choice = (choice + 1) % count;
            last = choice;
            return choice == 0 ? fallback : alternates[choice - 1] ?? fallback;
        }

        bool CanReach()
        {
            if (locker == null) return false;
            if (islandExploration)
            {
                Vector3 origin = eyes.transform.position;
                Vector3 towardLocker = locker.position + Vector3.up * .30f - origin;
                float horizontalDistanceSquared = towardLocker.x * towardLocker.x + towardLocker.z * towardLocker.z;
                float reach = lockerReachable ? 2.6f : 2.35f;
                if (horizontalDistanceSquared > reach * reach || Mathf.Abs(towardLocker.y) > 2.1f) return false;
                Vector3 direction = towardLocker.normalized;
                float aim = lockerReachable ? .62f : .75f;
                if (Vector3.Dot(eyes.transform.forward, direction) < aim) return false;
                // The lid and shell belong to the target; only other geometry blocks access.
                return !Physics.Raycast(origin, direction, out RaycastHit hit, towardLocker.magnitude,
                    ~0, QueryTriggerInteraction.Ignore) || hit.transform.IsChildOf(locker);
            }
            bool revised = gripDigits != null && gripDigits.Length == 5;
            Vector3 toward = locker.position + (revised ? Vector3.up*.10f : Vector3.zero) - eyes.transform.position;
            float aimThreshold = revised ? .957f : .84f;
            return toward.sqrMagnitude < (revised ? 4.20f : 7.3f) && Vector3.Dot(eyes.transform.forward, toward.normalized) > aimThreshold
                && (!revised || !Physics.Raycast(eyes.transform.position,toward.normalized,toward.magnitude-.08f,~0,QueryTriggerInteraction.Ignore));
        }

        void WakePose(float t)
        {
            // Regain focus, try and fail to push up, then rest on the knees before standing.
            float attempt = Ease(3.5f, 4.35f, t) - Ease(4.41f, 5.12f, t);
            float press = .48f * Ease(2.8f, 3.78f, t) + .26f * attempt + .52f * Ease(6.85f, 8.45f, t);
            float kneel = Ease(7.6f, 9.72f, t);
            float stand = Ease(11.32f, 14.90f, t);
            float breath = Mathf.Sin(t * 3.1f) * Ease(.9f, 2.1f, t) * (1 - Ease(13.7f, AwakeTime, t));
            float scan = Ease(5.12f, 5.74f, t) - 1.55f * Ease(6.11f, 6.98f, t) + .55f * Ease(7.31f, 8.08f, t);
            transform.rotation = Quaternion.Euler(0, yaw, 0);
            float z = islandExploration ? Mathf.Lerp(.38f,.69f,kneel) : Mathf.Lerp(-.61f,.02f,kneel);
            transform.position = new Vector3(0, Ground(z)+.008f, z);
            // Lift the head out of the swash before the controller is enabled.
            eyes.transform.localPosition = new Vector3(-.095f * (1 - press), .083f + .242f * press + .61f * kneel + .735f * stand + breath * .010f, .43f * (1 - stand));
            eyes.transform.localRotation = Quaternion.Euler(Mathf.Lerp(12 + 29 * press - 15 * kneel - 9 * scan, pitch, stand), 13 * scan, -26 * (1 - press) + 3 * kneel * (1 - stand) + breath * .4f);
            if (islandExploration)
            {
                // Keep the low viewpoint above the swash and clear of the near forearm.
                float low = 1 - Ease(2.8f, 8.8f, t);
                eyes.transform.localPosition += new Vector3(.055f, .138f, -.072f) * low;
                eyes.transform.localRotation *= Quaternion.Euler(12 * low, 0, 0);
                return;
            }
            for (int i = 0; i < 2; i++)
            {
                float s = i == 0 ? -1 : 1;
                Vector3 shoulder = Vector3.Lerp(new Vector3(s * .178f, .18f + .60f * kneel, .24f), new Vector3(s * .19f, 1.39f, -.14f), stand);
                var plantedPalm = new Vector3(s * (.22f + .10f * press), 0, .71f - .16f * press);
                plantedPalm.y = Ground(transform.TransformPoint(plantedPalm).z) - transform.position.y + .028f;
                float kneelRest = Ease(9.15f, 10.05f, t) * (1 - stand);
                Vector3 kneePalm = new Vector3(s * .202f, .51f, .31f);
                Vector3 palm = Vector3.Lerp(Vector3.Lerp(plantedPalm, kneePalm, kneelRest * .86f), new Vector3(s * .225f, .76f, .02f), stand);
                SetArm(i, shoulder, palm, Vector3.Lerp(Vector3.right * s + Vector3.down * .35f, Vector3.back + Vector3.right * s, stand), Quaternion.Euler(78 * stand, s * 10, s * -6));
                Vector3 hip = Vector3.Lerp(new Vector3(s * .107f, .14f + .36f * kneel, -.38f), new Vector3(s * .108f, .93f, -.16f), stand);
                Vector3 ankle = Vector3.Lerp(new Vector3(s * .12f, .075f, -1.13f + .78f * kneel), new Vector3(s * .125f, .077f, -.10f), stand);
                SetLeg(i, hip, ankle, Vector3.Lerp(Vector3.down, Vector3.forward, Mathf.Max(kneel, stand)));
            }
            SetBody(Mathf.Lerp(.22f + .46f * kneel, 1.19f, stand), Mathf.Lerp(-.035f, -.17f, stand), Mathf.Lerp(-82 + 56 * kneel, 0, stand), Mathf.Lerp(.14f + .36f * kneel, .91f, stand), Mathf.Lerp(-.36f, -.16f, stand));
        }
        static float SideStep(float t) => .24f*Ease(.13f,.60f,t)-.055f*Ease(.64f,1.33f,t);
        void WalkPose(Vector3 direction)
        {
            float wave=phase * Mathf.PI * 2;
            float breathe=Mathf.Sin(age*2.55f)*Ease(0,1.2f,age-AwakeTime);
            float wobble=recovering ? Ease(0,.23f,recoveryAge)-1.36f*Ease(.29f,.65f,recoveryAge)+.36f*Ease(.76f,1.40f,recoveryAge) : 0;
            float brace=recovering ? Ease(.03f,.24f,recoveryAge)-Ease(.57f,1.38f,recoveryAge) : 0;
            // Two small vertical impulses per cycle, without tying mouse pitch to bob.
            float bob = Mathf.Cos(2 * wave) * .016f * stride + breathe*.006f - brace*.045f;
            float sway = Mathf.Sin(wave) * stride;
            eyes.transform.localPosition = new Vector3(sway * .018f + wobble*.082f, 1.67f + bob, -.020f*brace);
            eyes.transform.localRotation = Quaternion.Euler(pitch+brace*2.3f, wobble*1.30f, sway * .64f-wobble*4.0f);
            if (islandExploration)
            {
                if (hasTorch && heldTorch != null)
                {
                    float lift = Ease(0,1,torchLift);
                    heldTorch.localPosition = new Vector3(.27f+sway*.012f, Mathf.Lerp(-.38f,-.235f,lift)+bob*.55f, .43f);
                    heldTorch.localRotation = Quaternion.Euler(Mathf.Lerp(17,-3,lift), Mathf.Lerp(-4,-10,lift), sway*1.3f);
                }
                return;
            }
            SetBody(1.19f + bob * .65f, -.17f, Mathf.Min(6, stride * 6)+brace*5, .91f + bob * .42f, -.16f);
            torso.localRotation *= Quaternion.Euler(0, sway*2.2f, -wobble*7.1f);
            for (int i = 0; i < 2; i++)
            {
                float s = i == 0 ? -1 : 1;
                float theta = wave + i * Mathf.PI;
                float swing = Mathf.Cos(theta) * stride;
                Vector3 hip = new Vector3(s * .108f + sway * .023f, .93f + bob * .52f, -.16f);
                Vector3 ankle = new Vector3(s * .127f,.077f,-.10f) + direction * (.35f * swing);
                Vector3 footWorld = transform.TransformPoint(ankle);
                ankle.y += Mathf.Clamp(Ground(footWorld.z) - transform.position.y, -.10f, .16f) + Mathf.Max(0, Mathf.Sin(theta)) * .16f * stride;
                SetLeg(i, hip, ankle, (Vector3.forward + direction * .42f));
                Vector3 palm = new Vector3(s * (.224f + .045f * Mathf.Abs(swing)), .76f + bob + Mathf.Abs(swing) * .068f, .018f - swing * .25f);
                palm+=new Vector3(s*brace*.235f+wobble*.045f,brace*.19f,.13f*brace);
                Quaternion rotation=Quaternion.Euler(77+swing*18-brace*24,s*8,s*6);
                if (hasTorch && i == 1)
                {
                    float lift=Ease(0,1,torchLift);
                    var aim=Quaternion.Euler(Mathf.Clamp(pitch,-62,72)+2,0,breathe*1.3f);
                    var carry=new Vector3(.238f,1.41f+bob+Mathf.Clamp(-pitch*.0029f,-.20f,.12f),.373f);
                    palm=Vector3.Lerp(palm,carry,lift);
                    rotation=Quaternion.Slerp(rotation,aim,lift);
                    PoseGrip();
                }
                SetArm(i, new Vector3(s * .193f+wobble*.045f, 1.39f + bob, -.157f), palm, Vector3.back + Vector3.right * s * .55f, rotation);
            }
        }
        void PoseGrip()
        {
            if (gripDigits==null || gripDigits.Length!=5) return;
            // The handle sits under the palm. The fingers cross it, rather than extending along it.
            for(int i=0;i<4;i++)
            {
                var digit=gripDigits[i]; if(digit==null) continue;
                digit.localPosition=new Vector3(.016f,-.034f,.093f-.016f*i);
                digit.localRotation=Quaternion.Euler(0,69+i*6,24-i*4);
                digit.localScale=new Vector3(.020f,.021f,.061f-.004f*i);
            }
            if(gripDigits[4]!=null)
            {
                gripDigits[4].localPosition=new Vector3(-.028f,-.018f,.074f);
                gripDigits[4].localRotation=Quaternion.Euler(24,39,0);
            }
        }
        void SetBody(float y, float z, float tilt, float hipY, float hipZ)
        {
            torso.localPosition = new Vector3(0,y,z); torso.localRotation = Quaternion.Euler(tilt,0,0);
            hips.localPosition = new Vector3(0,hipY,hipZ); hips.localRotation = Quaternion.Euler(tilt * .73f,0,0);
        }
        void SetArm(int i, Vector3 shoulder, Vector3 palm, Vector3 hint, Quaternion rotation)
        {
            Vector3 elbow = Bend(shoulder, palm, hint, .326f, .313f);
            Link(upperArm[i], shoulder, elbow); Link(forearm[i], elbow, palm);
            hand[i].localPosition = palm; hand[i].localRotation = rotation;
        }
        void SetLeg(int i, Vector3 hip, Vector3 ankle, Vector3 hint)
        {
            Vector3 knee = Bend(hip, ankle, hint, .456f, .449f);
            Link(thigh[i], hip, knee); Link(shin[i], knee, ankle);
            shoe[i].localPosition = ankle; shoe[i].localRotation = Quaternion.Euler(0, i == 0 ? -7 : 7, 0);
        }
        // Analytic two-bone bend: the pole vector decides which way the joint flexes.
        static Vector3 Bend(Vector3 a, Vector3 b, Vector3 hint, float m, float n)
        {
            Vector3 d = b-a; float raw = Mathf.Max(.001f,d.magnitude); d /= raw;
            float length = Mathf.Clamp(raw, .025f, m+n-.001f);
            float along = (m*m - n*n + length*length) / (2*length);
            Vector3 pole = Vector3.ProjectOnPlane(hint, d).normalized;
            return a + d * along + pole * Mathf.Sqrt(Mathf.Max(0, m*m-along*along));
        }
        static void Link(Transform mesh, Vector3 a, Vector3 b)
        {
            Vector3 delta = b - a;
            mesh.localPosition = (a + b) * .5f;
            mesh.localRotation = Quaternion.FromToRotation(Vector3.up, delta);
            mesh.localScale = new Vector3(1, delta.magnitude + .085f, 1);
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            if (!awake)
            {
                float shut = 1f - .76f * Ease(.22f, .95f, age) - .24f * Ease(1.73f, 2.60f, age);
                shut = Mathf.Max(shut, .96f * Blink(1.02f, 1.29f, 1.52f, 1.95f, age));
                shut = Mathf.Max(shut, .74f * Blink(2.31f, 2.51f, 2.63f, 3.03f, age));
                shut = Mathf.Max(shut, .49f * Blink(4.32f, 4.49f, 4.58f, 4.88f, age));
                shut = Mathf.Max(shut, .38f * Blink(11.51f, 11.69f, 11.79f, 12.08f, age));
                shut = Mathf.Clamp01(shut);
                float h = Screen.height * .5f * shut, feather = Mathf.Min(40, 18 + 22 * shut);
                if (shut > .001f)
                {
                    Color old = GUI.color; GUI.color = new Color(.013f,.009f,.008f,1);
                    GUI.DrawTexture(new Rect(0,0,Screen.width,h), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(0,Screen.height-h,Screen.width,h), Texture2D.whiteTexture);
                    GUI.color = old;
                    GUI.DrawTextureWithTexCoords(new Rect(0,h,Screen.width,feather),eyelid,new Rect(0,1,1,-1),true);
                    GUI.DrawTextureWithTexCoords(new Rect(0,Screen.height-h-feather,Screen.width,feather),eyelid,new Rect(0,0,1,1),true);
                }
            }
            if (!hud) return;
            if (prompt == null)
            {
                prompt = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 19 };
                prompt.normal.textColor = Color.white;
                if (persian) { var font = Resources.Load<Font>("WaterlineFa"); if (font != null) prompt.font = font; }
            }
            if (!awake && age >= VoiceTime && age < VoiceTime + 2.1f)
            {
                DrawCaption(persian ? "؟ﻡﺎﺠﮐ ﻦﻣ…" : "...Where am I?", .86f);
            }
            if (awake && lockerReachable && !hasTorch && (!open || lockerSlide>=.99f))
            {
                string text = !open ? (persian ? "E   |   ﺕﺍﺰﯿﻬﺠﺗ ﻪﻈﻔﺤﻣ ﻥﺩﺮﮐ ﺯﺎﺑ" : "E   |   Open locker") : (persian ? "E   |   ﻩﻮﻗﻍﺍﺮﭼ ﻦﺘﺷﺍﺩﺮﺑ" : "E   |   Take torch");
                DrawCaption(text, .77f);
            }
            else if (awake && islandExploration && !hasTorch && !open && age < AwakeTime+9)
                DrawCaption(persian ? ".ﺩﺮﮕﺑ ﺍﺭ ﺕﺎﺠﻧ ﻖﯾﺎﻗ ﺭﺎﻨﮐ" : "Search beside the lifeboat.", .86f);
            else if (awake && islandExploration && hasTorch && age < torchPickupAge+4)
                DrawCaption(persian ? "F   |   ﻩﻮﻗﻍﺍﺮﭼ ﻥﺩﺮﮐ ﺵﻮﻣﺎﺧ ﻭ ﻦﺷﻭﺭ" : "F   |   Toggle flashlight", .86f);
        }

        static float Blink(float start, float closed, float hold, float end, float t) => Ease(start, closed, t) - Ease(hold, end, t);
        void DrawCaption(string text, float height)
        {
            float width = Mathf.Min(Screen.width - 12, Mathf.Max(180, prompt.CalcSize(new GUIContent(text)).x + 34));
            var rect = new Rect((Screen.width - width) * .5f, Screen.height * height, width, 33);
            Color previous = GUI.color;
            GUI.color = new Color(.015f,.020f,.024f,.80f); GUI.DrawTexture(rect,Texture2D.whiteTexture);
            GUI.color = Color.white; GUI.Label(rect,text,prompt); GUI.color = previous;
        }

        static void InputSample(out Vector2 move, out Vector2 look, out bool esc, out bool click, out bool use, out bool light, out bool language, out bool hud, out bool skip)
        {
            move = look = Vector2.zero; esc = click = use = light = language = hud = skip = false;
#if ENABLE_INPUT_SYSTEM
            var k = Keyboard.current; var m = Mouse.current;
            if (k != null)
            {
                move = new Vector2((k.dKey.isPressed ? 1 : 0) - (k.aKey.isPressed ? 1 : 0), (k.wKey.isPressed ? 1 : 0) - (k.sKey.isPressed ? 1 : 0));
                esc = k.escapeKey.wasPressedThisFrame; use = k.eKey.wasPressedThisFrame; light = k.fKey.wasPressedThisFrame;
                language = k.f2Key.wasPressedThisFrame; hud = k.f3Key.wasPressedThisFrame; skip = k.spaceKey.wasPressedThisFrame;
            }
            if (m != null) { look = m.delta.ReadValue() * .108f; click = m.leftButton.wasPressedThisFrame; }
#elif ENABLE_LEGACY_INPUT_MANAGER
            move = new Vector2((Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0), (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0));
            look = new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y"))*1.75f;
            esc = Input.GetKeyDown(KeyCode.Escape); click = Input.GetMouseButtonDown(0); use = Input.GetKeyDown(KeyCode.E);
            light = Input.GetKeyDown(KeyCode.F); language = Input.GetKeyDown(KeyCode.F2); hud = Input.GetKeyDown(KeyCode.F3); skip = Input.GetKeyDown(KeyCode.Space);
#endif
        }
    }
}
