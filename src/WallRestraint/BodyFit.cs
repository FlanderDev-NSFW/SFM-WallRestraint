using System;
using System.Collections.Generic;
using RestraintHub;
using UnityEngine;
using WallRestraint.Logic;

namespace WallRestraint
{
    /// <summary>
    /// The collar, arm cuffs and leg tubes sized from FMF Pose's measurements of her (2.1) instead of ratios of her bone lengths:
    /// for each part the smallest round hole that clears her limb over the length the part covers (<c>Hub.Body.Hole</c>; its
    /// centre may sit off the bone, so the part follows the limb's middle), and the collar lifted up her neck until its lower
    /// edge clears her shoulders (<c>Hub.Body.Free</c>).
    /// </summary>
    internal sealed class BodyFit
    {
        public float CollarAlong;                                   // the collar's centre, fraction up her neck
        public float CuffOnArm;                                     // the arm cuffs' centre, fraction down her upper arm
        private readonly Dictionary<Segment, (float From, float To)> _range = new Dictionary<Segment, (float, float)>();
        public string Text = "";

        // the head is tipped out of the wall (0.35 of the neck's line, WallController.PoseUpdate): the neck leaves the
        // collar's middle by this share of the collar's height up the neck
        private const float HeadTip = 0.33f;

        public Vector3 Offset(Segment s)
        {
            if (!_range.TryGetValue(s, out var r) || !Hub.Body.Hole(s, r.From, r.To, out var off, out _, Plugin.FitOverClothes.Value)) return Vector3.zero;
            return off;
        }

        /// <summary>Overwrites the estimated radii of <paramref name="b"/> (and the tube lift of <paramref name="p"/>) with measured
        /// ones; null when FMF has not measured her.</summary>
        public static BodyFit Make(WallModel m, ref BodyDims b, ref PoseParams p)
        {
            if (!Hub.Body.Measured) return null;
            bool clothes = Plugin.FitOverClothes.Value;
            var fit = new BodyFit();
            float Hole(Segment s, float from, float to)
            {
                from = Mathf.Clamp01(from);
                to = Mathf.Clamp01(to);
                fit._range[s] = (from, to);
                return Hub.Body.Hole(s, from, to, out _, out float r, clothes) ? r : 0f;
            }
            string est = "estimates neck " + Cm(b.NeckRadius) + " arm " + Cm(b.ArmRadius) + " knee " + Cm(b.KneeRadius);

            // arm cuffs: the hole over the cuff's height where it holds the upper arm (CuffOnArm: higher up, the wider ring meets
            // her chest; at 0.8 it clears her forearm too). Only the ring widens to her arm: the cuff keeps the height the model has
            // for the estimated arm (a cuff twice as wide would be twice as tall, from her chest to her elbow). The layout widens
            // the ring further for the arm's lean (WallPose.Layout).
            float armLen = Hub.Body.Length(Segment.UpperArmL), arm = b.ArmRadius, cuff = p.CuffOnArm;
            float height = (m.Arms[0].Top - m.Arms[0].Bottom) * (b.ArmRadius + p.Clearance) / m.Arms[0].InnerRadius;
            if (armLen > 0.05f)
            {
                float half = height / 2f / armLen;
                float r = Math.Max(Hole(Segment.UpperArmL, cuff - half, cuff + half), Hole(Segment.UpperArmR, cuff - half, cuff + half));
                if (r > 0.005f) arm = r;
            }
            p.CuffOnArm = fit.CuffOnArm = cuff;

            // leg tubes: the shin from the tube's mouth (her knee is KneeOutside knee radii outside it) to the wall's depth
            float shinLen = Hub.Body.Length(Segment.ShinL), shin = 0f;
            if (shinLen > 0.05f)
            {
                float from = p.KneeOutside * b.KneeRadius / shinLen;
                shin = Math.Max(Hole(Segment.ShinL, from, from + 0.6f), Hole(Segment.ShinR, from, from + 0.6f));
            }

            // collar: lifted until its lower edge clears her shoulders, sized to the neck where it then sits
            float neckLen = Hub.Body.Length(Segment.Neck), neck = b.NeckRadius, at = 0f, shoulders = float.NaN;
            var (ringHalf, ringOuter) = m.CollarRing();
            if (neckLen > 0.02f)
            {
                for (int round = 0; round < 4; round++)
                {
                    float scale = (neck + p.Clearance) / m.CollarInnerRadius;
                    float half = ringHalf * scale / neckLen;
                    at = Math.Max(at, half);
                    float r = Hole(Segment.Neck, at - half, at + half);
                    if (r > 0.005f) neck = r;
                    scale = (neck + p.Clearance) / m.CollarInnerRadius;
                    half = ringHalf * scale / neckLen;
                    if (!Hub.Body.Free(Segment.Neck, neck + p.Clearance, ringOuter * scale, out float from, out _)) break;
                    shoulders = from;
                    float next = Mathf.Clamp(from + half + 0.003f / neckLen, half, 0.8f);
                    if (Math.Abs(next - at) < 0.005f) break;
                    at = next;
                }
                neck += at * neckLen * HeadTip; // room for the tipped head's neck to leave the ring's middle
            }

            fit.CollarAlong = at;
            if (arm > 0.005f) { b.ArmRadius = arm; b.ArmHeight = height; }
            if (neck > 0.005f) b.NeckRadius = neck;
            if (shin > 0.005f) { b.ShinRadius = shin; p.TubeLift = 0f; } // the tubes follow the shin's middle instead of a lift
            fit.Text = "fit: measured by FMF Pose (" + (clothes ? "over clothes" : "skin") + "): collar " + F(at) + " up her neck (her shoulders up to "
                       + (float.IsNaN(shoulders) ? "-" : F(shoulders)) + "), holes neck " + Cm(b.NeckRadius) + " upper arm " + Cm(arm) + " shin " + Cm(shin) + " cm (" + est + ")";
            return fit;
        }

        private static string F(float v) => v.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
        private static string Cm(float v) => (v * 100f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
    }
}
