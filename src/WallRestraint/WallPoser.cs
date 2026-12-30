using System;
using UnityEngine;
using RestraintHub;
using WallRestraint.Logic;
using NVector3 = System.Numerics.Vector3;

namespace WallRestraint
{
    /// <summary>
    /// Measures her body from the bones and holds her in the <see cref="PoseLayout"/>: every <c>LateUpdate</c> (after the
    /// animator, before skinning) the hips are put in place and each bone is turned so its child points at its target joint,
    /// from the hips outwards. Only directions are set, so the avatar keeps its own bone lengths.
    /// </summary>
    internal static class WallPoser
    {
        /// <summary>Lengths straight from the bones (pose independent); limb radii and back depth estimated from them.
        /// <paramref name="at"/>: where a bone is (null: where it is now; FMF Pose's <c>Hub.Body.RestPoint</c>: where her rest
        /// pose puts it, so the spine's line and the shoulders do not depend on what she was doing).</summary>
        public static bool Measure(Animator anim, out BodyDims b, out string problem, Func<Transform, Vector3> at = null)
        {
            b = default;
            problem = null;
            Vector3 P(Transform t) => at != null ? at(t) : t.position;
            Transform B(HumanBodyBones bone) => anim.GetBoneTransform(bone);
            Transform hips = B(HumanBodyBones.Hips), neck = B(HumanBodyBones.Neck);
            Transform ulL = B(HumanBodyBones.LeftUpperLeg), ulR = B(HumanBodyBones.RightUpperLeg);
            Transform llL = B(HumanBodyBones.LeftLowerLeg), llR = B(HumanBodyBones.RightLowerLeg);
            Transform ftL = B(HumanBodyBones.LeftFoot), ftR = B(HumanBodyBones.RightFoot);
            Transform uaL = B(HumanBodyBones.LeftUpperArm), uaR = B(HumanBodyBones.RightUpperArm);
            Transform laL = B(HumanBodyBones.LeftLowerArm), laR = B(HumanBodyBones.RightLowerArm);
            Transform hdL = B(HumanBodyBones.LeftHand), hdR = B(HumanBodyBones.RightHand);
            if (hips == null || neck == null || ulL == null || ulR == null || llL == null || llR == null || ftL == null || ftR == null
                || uaL == null || uaR == null || laL == null || laR == null || hdL == null || hdR == null)
            {
                problem = "her skeleton is missing a bone";
                return false;
            }
            float D(Transform a, Transform c) => Vector3.Distance(P(a), P(c));
            b.Spine = D(hips, neck);
            b.HipHalf = D(ulL, ulR) / 2f;
            b.HipDrop = Vector3.Distance(P(hips), (P(ulL) + P(ulR)) / 2f);
            b.Thigh = (D(ulL, llL) + D(ulR, llR)) / 2f;
            b.Shin = (D(llL, ftL) + D(llR, ftR)) / 2f;
            b.ShoulderHalf = D(uaL, uaR) / 2f;
            b.ShoulderDrop = Vector3.Distance(P(neck), (P(uaL) + P(uaR)) / 2f) * 0.5f;
            b.UpperArm = (D(uaL, laL) + D(uaR, laR)) / 2f;
            b.Forearm = (D(laL, hdL) + D(laR, hdR)) / 2f;
            // Estimates until the limbs are measured from the mesh (ratios of the 1.5 m character of the first save).
            b.BackDepth = 0.22f * b.Spine;
            // Neck 7 % of the spine (2.9 cm on the first save): 12 % left the collar 2 cm off her neck; screenshots of the Yoke's neck
            // ring put the neck at about 2.7 cm [observed 2026-10-24]. Upper arm near the elbow 7.5 % (12 % was as loose; 9 % still twice her arm).
            b.NeckRadius = 0.07f * b.Spine;
            b.ArmRadius = 0.075f * b.UpperArm;
            b.KneeRadius = 0.15f * b.Thigh;
            if (b.Spine < 0.05f || b.Thigh < 0.05f || b.Shin < 0.05f || b.UpperArm < 0.05f)
            {
                problem = "her proportions could not be measured";
                return false;
            }
            return true;
        }

        // Bone lengths as drawn. Between LateUpdate and the render the bones' local positions change (knee joint 6 cm along the
        // thigh, chest 3 cm; no rotation, the avatar and the PlayerBoneScaleAdjuster nodes unchanged) [observed 2026-10-24,
        // WallController.MovedAfterLateUpdate]. Aiming with the LateUpdate lengths tilted the shins ~9 deg and put the knees
        // 8 cm off. The change builds on the value it finds (restoring the drawn positions in LateUpdate fed back: 22 km in a few
        // seconds), so the offset it adds is recorded instead: drawn - animator, per bone. The aim runs with animator + offset,
        // then the animator's values are put back for the game to adjust as usual.
        private static readonly HumanBodyBones[] Posed = {
            HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.Neck, HumanBodyBones.Head,
            HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg,
            HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm,
            HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm, HumanBodyBones.LeftHand, HumanBodyBones.RightHand };
        private static readonly Vector3[] Animated = new Vector3[Posed.Length], Offset = new Vector3[Posed.Length];
        private static bool _haveAnimated, _haveOffset;

        /// <summary>LateUpdate, before aiming: remember the animator's local positions and, once the offset is known, give the
        /// bones their drawn lengths for the aim.</summary>
        public static void UseDrawnLengths(Animator anim, bool enabled)
        {
            for (int i = 0; i < Posed.Length; i++)
            {
                var t = anim.GetBoneTransform(Posed[i]);
                if (t == null) continue;
                Animated[i] = t.localPosition;
                if (enabled && _haveOffset) t.localPosition = Animated[i] + Offset[i];
            }
            _haveAnimated = true;
        }

        /// <summary>LateUpdate, after aiming: the animator's local positions back (the game adds its offset again).</summary>
        public static void RestoreAnimatedLengths(Animator anim)
        {
            if (!_haveAnimated) return;
            for (int i = 0; i < Posed.Length; i++)
            {
                var t = anim.GetBoneTransform(Posed[i]);
                if (t != null) t.localPosition = Animated[i];
            }
        }

        /// <summary>At render time (onPreCull): the offset the game added since LateUpdate.</summary>
        public static void RecordDrawn(Animator anim)
        {
            if (!_haveAnimated) return;
            for (int i = 0; i < Posed.Length; i++)
            {
                var t = anim.GetBoneTransform(Posed[i]);
                if (t != null) Offset[i] = t.localPosition - Animated[i];
            }
            _haveOffset = true;
        }

        public static void ForgetDrawn() => _haveAnimated = _haveOffset = false;

        /// <summary>
        /// Aiming bones leaves the joints a few cm from their targets (the avatar's own offsets), so the restraints follow the
        /// posed bones: height and sideways from the neck, the upper arms and the knees; the distance from the wall stays the
        /// layout's (the brackets must reach it).
        /// </summary>
        /// <para>Fitted by FMF Pose (2.1, <paramref name="fit"/>): the collar sits <c>CollarAlong</c> up her neck, and each part
        /// follows the middle of its limb (the bone plus the hole's offset) rather than the bone.</para>
        public static void Follow(Animator anim, WallFrame f, PoseLayout o, float cuffOnArm, BodyFit fit = null)
        {
            NVector3 M(Vector3 world) => f.ToModel(WallPlacer.N(world));
            NVector3 Keep(NVector3 at, Vector3 world) { var m = M(world); return new NVector3(at.X, m.Y, m.Z); }
            Transform B(HumanBodyBones bone) => anim.GetBoneTransform(bone);
            Vector3 neck = B(HumanBodyBones.Neck).position;
            if (fit != null) neck = Vector3.Lerp(neck, B(HumanBodyBones.Head).position, fit.CollarAlong) + fit.Offset(Segment.Neck);
            o.CollarAt = Keep(o.CollarAt, neck);
            if (fit != null) cuffOnArm = fit.CuffOnArm;
            Vector3 ArmPoint(HumanBodyBones upper, HumanBodyBones lower) => Vector3.Lerp(B(upper).position, B(lower).position, cuffOnArm);
            o.ArmAtL = Keep(o.ArmAtL, ArmPoint(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm) + (fit?.Offset(Segment.UpperArmL) ?? Vector3.zero));
            o.ArmAtR = Keep(o.ArmAtR, ArmPoint(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm) + (fit?.Offset(Segment.UpperArmR) ?? Vector3.zero));
            o.LegAtL = Keep(o.LegAtL, B(HumanBodyBones.LeftLowerLeg).position + (fit?.Offset(Segment.ShinL) ?? Vector3.zero)) + new NVector3(0, 0, o.TubeLift);
            o.LegAtR = Keep(o.LegAtR, B(HumanBodyBones.RightLowerLeg).position + (fit?.Offset(Segment.ShinR) ?? Vector3.zero)) + new NVector3(0, 0, o.TubeLift);
        }

        /// <summary>Turn <paramref name="bone"/> so that <paramref name="child"/> lies in the direction of <paramref name="target"/>.</summary>
        private static void Aim(Transform bone, Transform child, Vector3 target)
        {
            Vector3 cur = child.position - bone.position, want = target - bone.position;
            if (cur.sqrMagnitude < 1e-8f || want.sqrMagnitude < 1e-8f) return;
            bone.rotation = Quaternion.FromToRotation(cur, want) * bone.rotation;
        }

        /// <summary>The rotation taking direction a1 to b1 exactly and a2 as near to b2 as possible.</summary>
        private static Quaternion Align(Vector3 a1, Vector3 a2, Vector3 b1, Vector3 b2)
        {
            return Quaternion.LookRotation(b1, Vector3.Cross(b1, b2)) * Quaternion.Inverse(Quaternion.LookRotation(a1, Vector3.Cross(a1, a2)));
        }

        public static void Apply(Animator anim, WallFrame f, PoseLayout o, float archBulge)
        {
            Vector3 W(NVector3 p) => WallPlacer.U(f.Point(p));
            Transform B(HumanBodyBones bone) => anim.GetBoneTransform(bone);
            Transform hips = B(HumanBodyBones.Hips), spine = B(HumanBodyBones.Spine), chest = B(HumanBodyBones.Chest);
            Transform neck = B(HumanBodyBones.Neck), head = B(HumanBodyBones.Head);
            Transform ulL = B(HumanBodyBones.LeftUpperLeg), ulR = B(HumanBodyBones.RightUpperLeg);
            Transform llL = B(HumanBodyBones.LeftLowerLeg), llR = B(HumanBodyBones.RightLowerLeg);
            Transform ftL = B(HumanBodyBones.LeftFoot), ftR = B(HumanBodyBones.RightFoot);
            Transform uaL = B(HumanBodyBones.LeftUpperArm), uaR = B(HumanBodyBones.RightUpperArm);
            Transform laL = B(HumanBodyBones.LeftLowerArm), laR = B(HumanBodyBones.RightLowerArm);
            Transform hdL = B(HumanBodyBones.LeftHand), hdR = B(HumanBodyBones.RightHand);

            // Hips: spine direction exactly, the thigh joints' line as near as possible; then moved into place.
            Vector3 spineNow = neck.position - hips.position, legsNow = ulR.position - ulL.position;
            Vector3 spineWant = W(o.Neck) - W(o.Hips), legsWant = W(o.ThighR) - W(o.ThighL);
            hips.rotation = Align(spineNow, legsNow, spineWant, legsWant) * hips.rotation;
            hips.position = W(o.Hips);

            // Spine arched over the rest: the chest pushed out of the wall a little.
            NVector3 chestAt = o.Hips + (o.Neck - o.Hips) * 0.55f + new NVector3(archBulge, 0, 0);
            if (chest != null)
            {
                Aim(spine, chest, W(chestAt));
                Aim(chest, neck, W(o.Neck));
            }
            else Aim(spine, neck, W(o.Neck));
            // Head: up along the spine, tipped a little forward (out of the wall).
            if (head != null)
            {
                Vector3 up = (W(o.Neck) - W(chestAt)).normalized;
                float len = Vector3.Distance(neck.position, head.position);
                Aim(neck, head, neck.position + (up + WallPlacer.U(f.Normal) * 0.35f).normalized * len);
            }

            Aim(ulL, llL, W(o.KneeL));
            Aim(ulR, llR, W(o.KneeR));
            Aim(llL, ftL, W(o.FootL));
            Aim(llR, ftR, W(o.FootR));
            Aim(uaL, laL, W(o.ElbowL));
            Aim(uaR, laR, W(o.ElbowR));
            Aim(laL, hdL, W(o.HandL));
            Aim(laR, hdR, W(o.HandR));
        }
    }
}
