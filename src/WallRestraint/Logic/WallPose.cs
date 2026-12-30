using System;
using System.Collections.Generic;
using System.Numerics;

namespace WallRestraint.Logic
{
    /// <summary>Her proportions (metres), measured from the bones once per lock; lengths do not depend on the pose.</summary>
    public struct BodyDims
    {
        public float Spine;        // hips bone -> neck bone
        public float HipHalf;      // hips centre -> thigh joint, sideways
        public float HipDrop;      // hips bone above the thigh joints
        public float Thigh, Shin;
        public float ShoulderHalf; // neck -> upper arm joint, sideways
        public float ShoulderDrop; // upper arm joint below the neck bone
        public float UpperArm, Forearm;
        public float BackDepth;    // chest bone -> skin of the back
        public float NeckRadius, ArmRadius, KneeRadius;
        public float ShinRadius;   // the shin where the leg tube closes (0 = not measured: the knee radius is used)
        public float ArmHeight;    // the arm cuffs' height (0 = scaled with their ring)
    }

    /// <summary>Tunable shape of the pose (config).</summary>
    public struct PoseParams
    {
        public float KneeHeight;       // knee centre above the floor (m); see WallPose.MinKneeHeight and WallSpot.Heights
        public float KneeSpread;       // knee centre sideways from the middle, in hip half widths
        public float ThighLean;        // thighs lean out of the wall (radians from vertical)
        public float CuffOnArm;        // arm cuff along the upper arm (0 shoulder .. 1 elbow)
        public float KneeOutside;      // knee joint in front of the tube mouth, in knee radii (the tube closes around the shin below it)
        public float TubeLift;         // tube axis above the shin bone, in knee radii: the shin bone is at the front of the leg, so
                                       // with the shins level the calf (the thick part) is above it
        public float Clearance;        // gap between limb and collar / arm cuff (m)
        public float TubeClearance;    // gap between leg and tube (m): the calf, the leg's thickest part, sits in the tube

        public static PoseParams Default => new PoseParams
        {
            KneeHeight = 1f, KneeSpread = 2.2f, ThighLean = 0.35f, CuffOnArm = 0.8f, Clearance = 0.004f, TubeClearance = 0.01f, KneeOutside = 1.3f, TubeLift = 0.35f,
        };
    }

    /// <summary>Where her joints go and where each restraint goes, in wall coordinates (x out of the wall, y = her right, z up from the floor).</summary>
    public sealed class PoseLayout
    {
        public Vector3 Hips, Neck, Head;
        public Vector3 ThighR, ThighL, KneeR, KneeL, FootR, FootL;
        public Vector3 ShoulderR, ShoulderL, ElbowR, ElbowL, HandR, HandL;
        public Vector3 BackContact;            // the point of her back that lies on the rest
        // Restraints: anchor position (model anchor -> here) and uniform scale per part.
        public Vector3 CollarAt; public float CollarScale;
        public Vector3 ArchAt; public float ArchScale;  // the rest's base on the wall, middle height
        public Vector3 ArmAtR, ArmAtL; public float ArmScale;
        public float ArmHeightScale;
        public float ArmSpread;        // how far the arms were spread out at the cuffs to clear the back rest (m)   // the cuffs' scale up the wall (= ArmScale unless a measured fit widened only the ring)
        public Vector3 LegAtR, LegAtL; public float LegScale;
        public float TubeLift;                 // m above the shin bone (see PoseParams.TubeLift)
        public string Problem;                 // null when everything fits
    }

    public static class WallPose
    {
        /// <summary>
        /// The pose built from the knees up: knees in front of the wall at a height set by the shin, shins straight into the
        /// wall; thighs up to the hip joints, leaning out by <see cref="PoseParams.ThighLean"/>; the spine from the hips back to
        /// the neck, which sits where the collar's bracket reaches; upper arms down and back to the arm cuffs. Each restraint is
        /// scaled to the limb it holds (radius + clearance over the model's hole), the rest so it touches her back.
        /// </summary>
        public static PoseLayout Layout(WallModel m, in BodyDims b, in PoseParams p)
        {
            var o = new PoseLayout();
            // Restraint scales from the limbs.
            o.CollarScale = (b.NeckRadius + p.Clearance) / m.CollarInnerRadius;
            o.ArmScale = (b.ArmRadius + p.Clearance) / m.Arms[0].InnerRadius;
            o.ArmHeightScale = b.ArmHeight > 0f ? b.ArmHeight / (m.Arms[0].Top - m.Arms[0].Bottom) : o.ArmScale;
            o.LegScale = LegScale(m, b, p);

            // Legs: the tubes stand out of the wall as modelled (scaled); the knees just outside their mouths, the shins level
            // through them into the wall.
            float kz = p.KneeHeight;
            float ky = p.KneeSpread * b.HipHalf;
            float mouthX = m.Legs[0].Mouth.X * o.LegScale;
            // 0.8 knee radii put the knee's bulge over the tube's rim (seen through a glass wall) [observed 2026-10-24].
            float kneeX = mouthX + p.KneeOutside * b.KneeRadius;
            o.KneeR = new Vector3(kneeX, ky, kz);
            o.KneeL = new Vector3(kneeX, -ky, kz);
            o.FootR = o.KneeR - new Vector3(b.Shin, 0, 0);
            o.FootL = o.KneeL - new Vector3(b.Shin, 0, 0);
            // Thigh joints: sideways at HipHalf, leaning out by ThighLean, length Thigh.
            float dy = b.HipHalf - ky;
            float dx = b.Thigh * (float)Math.Sin(p.ThighLean);
            float dz2 = b.Thigh * b.Thigh - dx * dx - dy * dy;
            if (dz2 <= 0) { o.Problem = "knees too far apart for the thighs"; dz2 = 1e-4f; }
            float dz = (float)Math.Sqrt(dz2);
            o.ThighR = o.KneeR + new Vector3(dx, dy, dz);
            o.ThighL = o.KneeL + new Vector3(dx, -dy, dz);
            o.Hips = (o.ThighR + o.ThighL) / 2 + new Vector3(0, 0, b.HipDrop);

            // Neck: on the collar ring, whose bracket reaches the wall at the model's distance (scaled).
            float neckX = m.CollarCenter.X * o.CollarScale;
            float rise2 = b.Spine * b.Spine - (o.Hips.X - neckX) * (o.Hips.X - neckX);
            if (rise2 <= 0) { o.Problem = "the neck cannot reach the collar"; rise2 = 1e-4f; }
            o.Neck = new Vector3(neckX, 0, o.Hips.Z + (float)Math.Sqrt(rise2));
            Vector3 spineDir = Vector3.Normalize(o.Neck - o.Hips);
            o.Head = o.Neck + spineDir * 0.05f;
            o.CollarAt = o.Neck;

            // Back rest: under the upper back (60 % up the spine), touching the skin of the back.
            Vector3 chest = o.Hips + (o.Neck - o.Hips) * 0.6f;
            Vector3 backDir = Vector3.Normalize(new Vector3(-spineDir.Z, 0, spineDir.X)); // spine turned 90 deg towards the wall
            if (backDir.X > 0) backDir = -backDir;
            o.BackContact = chest + backDir * b.BackDepth;
            o.ArchScale = o.BackContact.X / m.ArchApexOut;
            if (o.ArchScale < 0.05f) { o.Problem = "her back is against the wall, no room for the rest"; o.ArchScale = 0.05f; }
            o.ArchAt = new Vector3(0, 0, o.BackContact.Z);

            // Arms: shoulders below and beside the neck; the cuff holds the upper arm at CuffOnArm of its length, where the
            // cuff's ring sits on its bracket (model distance from the wall, scaled).
            o.ShoulderR = o.Neck + new Vector3(0, b.ShoulderHalf, -b.ShoulderDrop);
            o.ShoulderL = o.Neck + new Vector3(0, -b.ShoulderHalf, -b.ShoulderDrop);
            // Measured arms (b.ArmHeight > 0, FMF Pose): the upright ring holds a leaning arm, so its hole is the arm's slanted
            // cut plus the arm's drift over the cuff's half height; and the arms spread out until their inner side clears the
            // back rest's frame (a measured arm is thicker than the estimate the rest was laid out for).
            float along = p.CuffOnArm * b.UpperArm;
            Vector3 armDir = default;
            float spread = 0f;
            var arch = b.ArmHeight > 0f ? ArchPoints(m, o) : null;
            for (int round = 0; round < (b.ArmHeight > 0f ? 4 : 1); round++)
            {
                float cuffX = m.Arms[0].Center.X * o.ArmScale;
                float ax = cuffX - o.ShoulderR.X;
                spread = 0f;
                for (int k = 0; ; k++)
                {
                    float az2 = along * along - ax * ax - spread * spread;
                    if (az2 <= 0) { o.Problem = "the arms cannot reach the arm cuffs"; az2 = 1e-4f; }
                    armDir = Vector3.Normalize(new Vector3(ax, spread, -(float)Math.Sqrt(az2)));
                    if (arch == null || k >= 16 || ArmClears(arch, o.ShoulderR, o.ShoulderR + armDir * b.UpperArm, b.ArmRadius + p.Clearance)) break;
                    spread += 0.005f;
                }
                if (b.ArmHeight <= 0f) break;
                float cos = Math.Max(0.5f, Math.Abs(armDir.Z)), tan = (float)Math.Sqrt(1f - cos * cos) / cos;
                o.ArmScale = (b.ArmRadius / cos + b.ArmHeight / 2f * tan + p.Clearance) / m.Arms[0].InnerRadius;
            }
            var mirror = new Vector3(armDir.X, -armDir.Y, armDir.Z);
            o.ArmAtR = o.ShoulderR + armDir * along;
            o.ArmAtL = o.ShoulderL + mirror * along;
            o.ElbowR = o.ShoulderR + armDir * b.UpperArm;
            o.ElbowL = o.ShoulderL + mirror * b.UpperArm;
            o.ArmSpread = spread;
            // Forearms hang straight down.
            o.HandR = o.ElbowR - new Vector3(0, 0, b.Forearm);
            o.HandL = o.ElbowL - new Vector3(0, 0, b.Forearm);

            o.TubeLift = p.TubeLift * b.KneeRadius;
            o.LegAtR = new Vector3(mouthX, ky, kz + o.TubeLift);
            o.LegAtL = new Vector3(mouthX, -ky, kz + o.TubeLift);
            return o;
        }

        /// <summary>The back rest's vertices where the layout puts them (y &gt; 0 half: the right arm's side).</summary>
        private static List<Vector3> ArchPoints(WallModel m, PoseLayout o)
        {
            var anchor = new Vector3(0, 0, (m.ArchBottom + m.ArchTop) / 2f);
            var pts = new List<Vector3>();
            foreach (var part in m.Parts)
                if (part.Kind == PartKind.Arch)
                    foreach (var v in part.Positions)
                        pts.Add(o.ArchAt + (new Vector3(v.X, Math.Abs(v.Y), v.Z) - anchor) * o.ArchScale);
            return pts;
        }

        private static bool ArmClears(List<Vector3> pts, Vector3 a, Vector3 e, float r)
        {
            Vector3 d = e - a;
            float len2 = d.LengthSquared();
            foreach (var w in pts)
            {
                float t = len2 < 1e-9f ? 0f : Math.Min(1f, Math.Max(0.15f, Vector3.Dot(w - a, d) / len2)); // not at her shoulder joint
                if (Vector3.DistanceSquared(w, a + d * t) < r * r) return false;
            }
            return true;
        }

        public static float LegScale(WallModel m, in BodyDims b, in PoseParams p) =>
            ((b.ShinRadius > 0f ? b.ShinRadius : b.KneeRadius) + p.TubeClearance) / m.Legs[0].InnerRadius;

        /// <summary>Kneeling: the lowest knee height, where the leg tubes (lifted by TubeLift) and the knee itself still clear the
        /// floor by 1 cm.</summary>
        public static float MinKneeHeight(WallModel m, in BodyDims b, in PoseParams p) =>
            Math.Max(m.Legs[0].OuterRadius * LegScale(m, b, p) - p.TubeLift * b.KneeRadius, b.KneeRadius) + 0.01f;

        /// <summary>
        /// Every height in the layout moves 1:1 with the knee height (x and y do not change), so the footprint's bottom and top
        /// are fixed offsets from it: (bottom - knee height, top - knee height).
        /// </summary>
        public static (float Below, float Above, float HalfWidth) Span(WallModel m, in BodyDims b, PoseParams p)
        {
            p.KneeHeight = 1f;
            var fp = Footprint(m, Layout(m, b, p));
            return (fp.Bottom - 1f, fp.Top - 1f, fp.HalfWidth);
        }

        /// <summary>
        /// The wall area the restraints cover (half width, bottom, top; m) - the patch that must be flat and free - with the
        /// restraints' outer sizes from the model (scaled).
        /// </summary>
        public static (float HalfWidth, float Bottom, float Top) Footprint(WallModel m, PoseLayout o)
        {
            float legOuter = m.Legs[0].OuterRadius * o.LegScale;
            float armOuter = (m.Arms[0].InnerRadius + 0.02f) * o.ArmScale;
            float half = Math.Max(Math.Abs(o.LegAtR.Y) + legOuter, Math.Max(Math.Abs(o.ArmAtR.Y) + armOuter, Math.Abs(o.ShoulderR.Y)));
            float bottom = o.LegAtR.Z - legOuter;
            float top = Math.Max(o.Neck.Z, o.CollarAt.Z) + 0.02f * o.CollarScale;
            return (half, bottom, top);
        }
    }
}
