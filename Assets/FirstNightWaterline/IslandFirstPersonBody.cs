using UnityEngine;

namespace FirstNight.Waterline
{
    // Visual-only pose: the original controller still owns movement, camera and interaction.
    [DisallowMultipleComponent, DefaultExecutionOrder(200)]
    public sealed class IslandFirstPersonBody : MonoBehaviour
    {
        public WaterlinePlayer player;
        public Animator body;
        [Range(-.15f, .15f)] public float floorOffset;
        public Vector3 torchGripPoint = new Vector3(.033f, -.006f, -.023f);
        public Vector3 torchHandAngles;
        [Range(.12f, .34f)] public float torsoClearance = .21f;

        class Limb
        {
            public Transform upper, lower, end;
            public Quaternion endRotation, upperRest, lowerRest, endInRoot;
            public Vector3 restEnd;
            public bool Valid => upper && lower && end;
        }
        struct Digit
        {
            public Transform joint;
            public Quaternion rest;
            public Vector3 bendAxis;
            public float angle;
        }
        CharacterController motor;
        SkinnedMeshRenderer[] skins;
        bool[] originalSkinUpdates;
        Limb[] arms, legs;
        Digit[] digits;
        Transform hips, spine;
        Quaternion hipsRest, spineRest;
        readonly Quaternion[] handAxes = { Quaternion.identity, Quaternion.identity };
        Vector3 pelvisRest, lastPosition, motion, introOrigin;
        Quaternion introRotation;
        float phase, walk, grip;
        bool started, introInitialized, updateIntroSkin;

        Transform Bone(HumanBodyBones bone) => body.GetBoneTransform(bone);
        Limb Chain(HumanBodyBones a, HumanBodyBones b, HumanBodyBones c)
        {
            var limb = new Limb { upper = Bone(a), lower = Bone(b), end = Bone(c) };
            if (limb.Valid)
            {
                limb.restEnd = transform.InverseTransformPoint(limb.end.position);
                limb.endRotation = limb.end.localRotation;
                limb.upperRest = limb.upper.localRotation;
                limb.lowerRest = limb.lower.localRotation;
                limb.endInRoot = Quaternion.Inverse(transform.rotation) * limb.end.rotation;
            }
            return limb;
        }
        void Start()
        {
            if (!player) player = GetComponent<WaterlinePlayer>();
            if (!player || !player.eyes || !body || !body.isHuman || !body.avatar || !body.avatar.isValid)
            {
                Debug.LogWarning("Island first-person body: a humanoid avatar and Waterline camera are required.", this);
                enabled = false;
                return;
            }
            body.applyRootMotion = false;
            motor = player.GetComponent<CharacterController>();
            hips = Bone(HumanBodyBones.Hips);
            spine = Bone(HumanBodyBones.Spine);
            if (hips) { hipsRest = hips.localRotation; pelvisRest = hips.localPosition; }
            if (spine) spineRest = spine.localRotation;
            arms = new[] {
                Chain(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand),
                Chain(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand) };
            legs = new[] {
                Chain(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot),
                Chain(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot) };
            handAxes[0] = HandAxes(0, HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftLittleProximal);
            handAxes[1] = HandAxes(1, HumanBodyBones.RightIndexProximal, HumanBodyBones.RightLittleProximal);
            SetupGrip();
            skins = body.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            originalSkinUpdates = new bool[skins.Length];
            for (int i = 0; i < skins.Length; i++) originalSkinUpdates[i] = skins[i].updateWhenOffscreen;
        }
        Quaternion HandAxes(int side, HumanBodyBones indexBone, HumanBodyBones littleBone)
        {
            var wrist = arms[side].end;
            if (!wrist) return Quaternion.identity;
            var index = Bone(indexBone);
            var little = Bone(littleBone);
            if (!index || !little) return Quaternion.identity;
            Vector3 along = (index.position + little.position) * .5f - wrist.position;
            Vector3 across = index.position - little.position;
            Vector3 palm = Vector3.Cross(along, across).normalized * (side == 0 ? -1 : 1);
            return palm.sqrMagnitude > .01f ? Quaternion.Inverse(wrist.rotation) * Quaternion.LookRotation(along, palm) : Quaternion.identity;
        }
        void SetupGrip()
        {
            var wrist = arms[1].end;
            if (!wrist) return;
            Vector3 palm = wrist.rotation * handAxes[1] * Vector3.up;
            var bones = new[] { HumanBodyBones.RightThumbProximal, HumanBodyBones.RightIndexProximal,
                HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightRingProximal, HumanBodyBones.RightLittleProximal };
            digits = new Digit[15];
            for (int f = 0; f < bones.Length; f++)
                for (int j = 0; j < 3; j++)
                {
                    var joint = Bone((HumanBodyBones)((int)bones[f] + j));
                    if (!joint) continue;
                    var next = j < 2 ? Bone((HumanBodyBones)((int)bones[f] + j + 1)) : null;
                    Vector3 direction = next ? next.position - joint.position : joint.position - joint.parent.position;
                    var axis = Vector3.Cross(direction.normalized, palm).normalized;
                    if (axis.sqrMagnitude < .01f) continue;
                    digits[f * 3 + j] = new Digit { joint = joint, rest = joint.localRotation,
                        bendAxis = joint.InverseTransformDirection(axis), angle = f == 0 ? (j == 0 ? 12 : 22) : (j == 0 ? 54 : j == 1 ? 68 : 38) };
                }
        }
        void UpdateSkinBounds(bool opening)
        {
            if (skins == null || opening == updateIntroSkin) return;
            for (int i = 0; i < skins.Length; i++)
                if (skins[i]) skins[i].updateWhenOffscreen = opening || originalSkinUpdates[i];
            updateIntroSkin = opening;
        }
        void OnDisable() => UpdateSkinBounds(false);
        static float Ease(float a, float b, float t) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, t));

        Vector3 SandAnchor(float x, float z, float height)
        {
            Vector3 p = introOrigin + introRotation * new Vector3(x, 0, z);
            p.y = WaterlinePlayer.Ground(p.z) + height;
            return p;
        }

        void LateUpdate()
        {
            if (!motor || arms == null || !player.isActiveAndEnabled) return;
            bool opening = !motor.enabled;
            float t = player.OpeningTime;
            float stand = opening ? Ease(11.32f, 14.90f, t) : 1;
            float kneel = opening ? Ease(7.7f, 9.72f, t) : 0;
            float press = opening ? Ease(2.8f, 3.78f, t) : 0;
            float push = opening ? Ease(3.5f, 4.35f, t) - Ease(4.41f, 5.12f, t) : 0;
            if (opening && !introInitialized)
            {
                introOrigin = transform.position;
                introRotation = transform.rotation;
                introInitialized = true;
            }
            UpdateSkinBounds(opening);
            float dt = Time.deltaTime;
            Vector3 p = transform.position;
            Vector3 displacement = started && !opening ? p - lastPosition : Vector3.zero;
            lastPosition = p;
            started = !opening;
            displacement.y = 0;
            if (displacement.sqrMagnitude > 1f) displacement = Vector3.zero;
            if (dt <= 0) return;
            Vector3 local = transform.InverseTransformDirection(displacement);
            motion = Vector3.Lerp(motion, local / dt, 1 - Mathf.Exp(-dt * 12));
            float speed = Mathf.Clamp01(motion.magnitude / 2.65f);
            walk = Mathf.MoveTowards(walk, motor.isGrounded ? speed : 0, dt * 5);
            phase = Mathf.Repeat(phase + displacement.magnitude / 1.62f, 1);
            float cycle = phase * Mathf.PI * 2;
            Vector3 direction = motion.sqrMagnitude > .01f ? motion.normalized : Vector3.forward;
            float breath = Mathf.Sin(Time.time * 2.35f);

            if (hips)
            {
                Vector3 offset = new Vector3(Mathf.Sin(cycle) * walk * .020f,
                    floorOffset - .033f + Mathf.Cos(cycle * 2) * walk * .023f + breath * .004f, -.046f);
                Vector3 hipAngles = new Vector3(0, Mathf.Sin(cycle) * 6 * walk, Mathf.Sin(cycle) * 3 * walk);
                if (opening && stand < 1)
                {
                    Vector3 rest = transform.InverseTransformPoint(hips.parent.TransformPoint(pelvisRest));
                    Vector3 low = new Vector3(-.10f * (1 - press), .17f + .04f * press + .035f * push + .22f * kneel, -.32f + .035f * kneel);
                    low.y += floorOffset;
                    offset = Vector3.Lerp(low - rest, offset, stand);
                    hipAngles = Vector3.Lerp(new Vector3(78 - 9 * press - 9 * push - 27 * kneel, 0, -40 * (1 - press)), hipAngles, stand);
                }
                hips.localPosition = pelvisRest + hips.parent.InverseTransformVector(transform.TransformVector(offset));
                hips.localRotation = AddRootRotation(hips, hipsRest, hipAngles);
            }
            if (spine) spine.localRotation = AddRootRotation(spine, spineRest,
                new Vector3(3 + walk * 4 + breath * .7f, -Mathf.Sin(cycle) * walk * 8, -Mathf.Sin(cycle) * walk * 2));

            KeepEyesClear(stand, opening ? t : -1);
            Transform torch = player.heldTorch;
            bool held = torch && torch.gameObject.activeInHierarchy;
            grip = Mathf.MoveTowards(grip, held ? 1 : 0, dt * 8);
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1 : 1;
                float angle = cycle + (i == 0 ? 0 : Mathf.PI);
                float swing = Mathf.Cos(angle) * walk;
                var leg = legs[i];
                if (leg.Valid)
                {
                    Vector3 ankle = leg.restEnd - direction * (swing * .34f);
                    ankle.x += side * .018f;
                    ankle.y += floorOffset + Mathf.Max(0, Mathf.Sin(angle)) * walk * .125f;
                    ankle.z -= .028f;
                    Quaternion foot = transform.rotation * Quaternion.Euler(-Mathf.Sin(angle) * walk * 9, 0, 0) *
                        leg.endInRoot;
                    Vector3 footTarget = transform.TransformPoint(ankle);
                    if (opening && stand < 1)
                    {
                        Vector3 lowFoot = SandAnchor(side * .19f, -1.06f + kneel * .30f + stand * .19f, .062f);
                        footTarget = Vector3.Lerp(lowFoot, footTarget, stand);
                        foot = Quaternion.Slerp(transform.rotation * Quaternion.Euler(-35 * (1 - kneel), 0, side * 13) * leg.endInRoot, foot, stand);
                    }
                    Solve(leg, footTarget, transform.forward + transform.right * (side * .18f));
                    leg.end.rotation = foot;
                }
                var arm = arms[i];
                if (!arm.Valid) continue;
                arm.end.localRotation = arm.endRotation;
                var shoulder = transform.InverseTransformPoint(arm.upper.position);
                float length = (Vector3.Distance(arm.upper.position, arm.lower.position) + Vector3.Distance(arm.lower.position, arm.end.position)) /
                    Mathf.Max(.001f, transform.TransformVector(Vector3.up).magnitude);
                Vector3 wrist = transform.TransformPoint(shoulder + new Vector3(side * .075f, -length * .91f + breath * .005f, .10f + swing * .19f));
                Quaternion aim = Quaternion.identity;
                Vector3 gripOffset = Vector3.zero;
                if (i == 1 && held)
                {
                    // Use the existing camera-relative lamp pose as a guide, then make the lamp follow the solved wrist.
                    aim = torch.rotation;
                    gripOffset = aim * torchGripPoint;
                    wrist = Vector3.Lerp(wrist, torch.position + gripOffset, grip);
                }
                Vector3 elbow = transform.right * (side * .8f) - transform.up * .6f - transform.forward * .4f;
                if (opening && stand < 1)
                {
                    Vector3 flat = SandAnchor(i == 0 ? -.29f : .255f, i == 0 ? .75f : .86f, .028f);
                    float release = Ease(i == 0 ? 8.05f : 8.45f, i == 0 ? 9.43f : 9.78f, t);
                    Vector3 brace = transform.TransformPoint(new Vector3(side * .23f, .51f + stand * .29f, .50f - stand * .12f));
                    Vector3 lowWrist = Vector3.Lerp(flat, brace, release);
                    lowWrist.y += Mathf.Sin(release * Mathf.PI) * .06f;
                    float handsDown = Ease(i == 0 ? 12.25f : 12.42f, 14.20f, t);
                    wrist = Vector3.Lerp(lowWrist, wrist, handsDown);
                    elbow = Vector3.Lerp(transform.right * side - transform.forward * .68f, elbow, handsDown);
                    Solve(arm, wrist, elbow);
                    Vector3 sandNormal = new Vector3(0, 1, -.115f).normalized;
                    Vector3 fingers = Vector3.ProjectOnPlane(transform.forward + transform.right * (side * .16f), sandNormal);
                    Quaternion flatPalm = Quaternion.LookRotation(fingers, -sandNormal) * Quaternion.Inverse(handAxes[i]);
                    arm.end.rotation = Quaternion.Slerp(flatPalm, arm.end.rotation, handsDown);
                }
                else Solve(arm, wrist, elbow);
                if (i == 1 && held)
                {
                    Quaternion palm = Quaternion.LookRotation(aim * Vector3.forward, aim * Vector3.left);
                    arm.end.rotation = Quaternion.Slerp(arm.end.rotation, palm * Quaternion.Euler(torchHandAngles) * Quaternion.Inverse(handAxes[1]), grip);
                    torch.position = arm.end.position - gripOffset;
                    torch.rotation = aim;
                }
            }
            if (opening && t < 9.3f) ClearOpeningForearms(t);
            if (digits != null)
                foreach (Digit digit in digits)
                    if (digit.joint) digit.joint.localRotation = digit.rest * Quaternion.AngleAxis(digit.angle * (.16f * stand + grip * .84f), digit.bendAxis);
        }
        void ClearOpeningForearms(float time)
        {
            Transform eye = player.eyes.transform;
            // Check the near plane against the actual solved forearm, not the wrist target.
            Vector3 lens = eye.position + eye.forward * player.eyes.nearClipPlane;
            float lift = 0;
            foreach (var arm in arms)
            {
                if (!arm.Valid) continue;
                Vector3 a = arm.lower.position;
                Vector3 limb = arm.end.position - a;
                float along = Mathf.Clamp01(Vector3.Dot(lens - a, limb) / Mathf.Max(.0001f, limb.sqrMagnitude));
                float distance = Vector3.Distance(lens, a + limb * along);
                lift = Mathf.Max(lift, .16f - distance);
            }
            eye.position += Vector3.up * (lift * (1 - Ease(8.4f, 9.3f, time)));
        }
        void KeepEyesClear(float stand, float introTime)
        {
            Transform eye = player.eyes.transform;
            // The controller rebuilds the camera pose every Update. Correct it in character yaw space,
            // not along the camera ray (which points into the chest when looking down).
            if (stand > 0 && arms[0].Valid && arms[1].Valid)
            {
                Vector3 shoulders = (arms[0].upper.position + arms[1].upper.position) * .5f;
                float ahead = Vector3.Dot(eye.position - shoulders, transform.forward);
                float down = Mathf.Clamp01(-Vector3.Dot(eye.forward, transform.up));
                float clearance = torsoClearance + .055f * down;
                float correction = Mathf.Clamp(clearance - ahead, 0, .36f);
                if (correction > .0001f)
                {
                    // Limit the offset if a solid surface is directly in front of the eyes.
                    if (Physics.Raycast(eye.position, transform.forward, out RaycastHit obstruction, correction + .045f,
                        ~0, QueryTriggerInteraction.Ignore) && !obstruction.transform.IsChildOf(transform))
                        correction = Mathf.Max(0, obstruction.distance - .045f);
                    eye.position += transform.forward * (correction * stand);
                }
            }
            if (introTime >= 0)
            {
                float seeHands = 11 * Ease(1.4f, 2.8f, introTime) * (1 - Ease(8.3f, 9.7f, introTime));
                seeHands += 36 * Ease(8.15f, 9.65f, introTime) * (1 - Ease(12.25f, 14.75f, introTime));
                eye.localRotation *= Quaternion.Euler(seeHands, 0, 0);
            }
        }
        Quaternion AddRootRotation(Transform bone, Quaternion rest, Vector3 angles)
        {
            Quaternion basis = Quaternion.Inverse(bone.parent.rotation) * transform.rotation;
            return basis * Quaternion.Euler(angles) * Quaternion.Inverse(basis) * rest;
        }
        static void Solve(Limb limb, Vector3 target, Vector3 pole)
        {
            limb.upper.localRotation = limb.upperRest;
            limb.lower.localRotation = limb.lowerRest;
            Vector3 from = limb.upper.position;
            float a = Vector3.Distance(from, limb.lower.position);
            float b = Vector3.Distance(limb.lower.position, limb.end.position);
            if (a < .001f || b < .001f) return;
            Vector3 to = target - from;
            if (to.sqrMagnitude < .000001f) return;
            Vector3 axis = to.normalized;
            float reach = Mathf.Clamp(to.magnitude, Mathf.Abs(a - b) + .0001f, (a + b) * .997f);
            Vector3 bend = Vector3.ProjectOnPlane(pole, axis).normalized;
            if (bend.sqrMagnitude < .01f) bend = Vector3.Cross(axis, Mathf.Abs(axis.y) > .9f ? Vector3.forward : Vector3.up).normalized;
            float along = (a * a - b * b + reach * reach) / (2 * reach);
            Vector3 middle = from + axis * along + bend * Mathf.Sqrt(Mathf.Max(0, a * a - along * along));
            limb.upper.rotation = Quaternion.FromToRotation(limb.lower.position - from, middle - from) * limb.upper.rotation;
            limb.lower.rotation = Quaternion.FromToRotation(limb.end.position - limb.lower.position,
                from + axis * reach - limb.lower.position) * limb.lower.rotation;
        }
    }
}
