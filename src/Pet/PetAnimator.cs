using System;
using DeskNest.Core;
using Godot;

namespace DeskNest.Pet;

/// <summary>Turns a character's animation state into a <see cref="Pose"/> for the current frame.</summary>
public static class PetAnimator
{
    public static double Duration(Act act) => act switch
    {
        Act.Wave => 1.6,
        Act.Jump => 0.9,
        Act.Dance => 3.2,
        Act.Spin => 1.2,
        Act.Sing => 3.0,
        _ => 2.0,
    };

    private static float Sin(double x) => MathF.Sin((float)x);
    private static float Cos(double x) => MathF.Cos((float)x);
    private const float Tau = MathF.Tau;

    /// <param name="s">Current animation state.</param>
    /// <param name="reduceMotion">Softens hops and swings for users who are sensitive to motion.</param>
    public static Pose Evaluate(in PetAnimState s, bool reduceMotion)
    {
        var p = Pose.Identity;
        float m = reduceMotion ? 0.25f : 1f;
        double t = s.Now;

        // Breathing.
        double bw = s.Sleeping ? 1.1 : 2.4;
        p.ScaleY = 1 + 0.014f * m * Sin(t * bw);
        p.ScaleX = 1 - 0.008f * m * Sin(t * bw);
        p.Head = new Vector2(0, -0.9f * m * Sin(t * bw + 0.5));

        // Arms sway a little.
        p.ArmL = 2f * m * Sin(t * 1.3 + 1);
        p.ArmR = 2f * m * Sin(t * 1.3);

        // Impact squash (a pat, a landing).
        p.ScaleY *= 1 - s.Squash * 0.18f;
        p.ScaleX *= 1 + s.Squash * 0.14f;

        // Walking: a light hop cycle.
        if (s.Walking)
        {
            double ph = t * 9;
            p.RigY = -7f * m * MathF.Abs(Sin(ph));
            p.RigTilt = 3f * m * Sin(t * 4.5);
            p.ArmL = 10f * m * Sin(t * 9);
            p.ArmR = 10f * m * Sin(t * 9 + MathF.PI);
        }

        // Typing: a tiny nod whenever a hand strikes.
        if (s.Typing)
        {
            double since = Math.Min(t - s.LastKeyL, t - s.LastKeyR);
            float nod = (float)Math.Clamp(1 - since / 0.18, 0, 1);
            p.Head += new Vector2(0, 3.5f * nod * m);
            p.ScaleY *= 1 - 0.02f * nod;
        }

        if (s.Act is { } act)
        {
            double a = Math.Clamp((t - s.ActStart) / Duration(act), 0, 1);
            switch (act)
            {
                case Act.Wave:
                    p.ArmR = -(125 + 20 * Sin(Tau * 3 * a));
                    p.HeadTilt = 6f * m * Sin(Tau * 1.5f * a);
                    break;
                case Act.Jump:
                    p.RigY = -30f * m * Sin(MathF.PI * a);
                    p.ScaleY *= a < 0.15 ? 0.86f : a > 0.85 ? 0.9f : 1.04f;
                    p.ArmL = 25f * m * (float)Math.Sin(Math.PI * a);
                    p.ArmR = -25f * m * (float)Math.Sin(Math.PI * a);
                    break;
                case Act.Dance:
                    p.RigTilt = 8f * m * Sin(Tau * 2 * a);
                    p.RigY = -5f * m * MathF.Abs(Sin(Tau * 4 * a));
                    p.ArmL = 70 + 50 * Sin(Tau * 2 * a);
                    p.ArmR = -(70 + 50 * Sin(Tau * 2 * a + Math.PI));
                    p.HeadTilt = 10f * m * Sin(Tau * 2 * a + MathF.PI / 2);
                    break;
                case Act.Spin:
                    p.RigScaleX = Cos(Tau * 2 * a);
                    p.RigY = -12f * m * Sin(MathF.PI * a);
                    p.ArmL = 60f * m;
                    p.ArmR = -60f * m;
                    break;
                case Act.Sing:
                    p.ArmL = 40 + 10 * Sin(Tau * 3 * a);
                    p.ArmR = -(40 + 10 * Sin(Tau * 3 * a + Math.PI));
                    p.HeadTilt = 12f * m * Sin(Tau * 1.5 * a);
                    p.Head += new Vector2(0, -4);
                    p.ScaleY *= 1 + 0.02f * Sin(Tau * 3 * a);
                    break;
                case Act.Stretch:
                    float lift = (float)Math.Sin(Math.PI * a);
                    p.ArmL = 150f * lift;
                    p.ArmR = -150f * lift;
                    p.ScaleY *= 1 + 0.06f * lift;
                    p.Head += new Vector2(0, -3 * lift);
                    break;
            }
        }

        if (s.Sleeping)
        {
            p.HeadTilt = 9;
            p.ArmL = 6;
            p.ArmR = -6;
        }

        p.EyeOpen = t < s.BlinkUntil || s.Sleeping ? 0 : 1;
        return p;
    }
}

/// <summary>Animation state for one character, owned by its view. Plain data so it is easy to test.</summary>
public sealed class PetAnimState
{
    public double Now;
    public bool Walking;
    public bool Typing;
    public double LastKeyL = -10;
    public double LastKeyR = -10;
    public Act? Act;
    public double ActStart;
    public float Squash;
    public bool Sleeping;
    public bool Paused;
    public double BlinkUntil = -1;
}
