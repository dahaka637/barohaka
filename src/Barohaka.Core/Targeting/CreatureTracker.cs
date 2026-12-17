using System.Numerics;

namespace Barohaka.Core.Targeting;

/// <summary>
/// A free creature's position and velocity for its lead: an interacting multiple model estimator (Blom and Bar-Shalom)
/// with two modes, each a Kalman filter on [position, velocity] per axis measuring both. Swimming, the velocity the game
/// reports is trusted, so a turn is followed at once; thrashing, the body's swings are measurement noise around a slowly
/// moving point, so it is led at its middle. The modes' probabilities come from how well each explains the readings: no
/// thresholds. The lead takes the velocity the creature's AI drives it at, or what it clings to (<see cref="LeadVelocity"/>). Tuning from synthetic swimming,
/// thrashing and sharp turns (2 s flights). One per tracked creature; world frame; time passed in; allocation-free.
/// </summary>
public sealed class CreatureTracker
{
    /// <summary>Gap after which the history is dropped, seconds.</summary>
    public const float MaxGap = 0.5f;

    /// <summary>A reading this far from where the estimate expected it is a teleport, a respawn or another body, sim units.</summary>
    public const float JumpMetres = 4f;

    /// <summary>Chance per 60 Hz tick of starting to thrash, and of going back to swimming.</summary>
    public const double ToThrash = 0.01, ToSwim = 0.02;

    // Per mode: white acceleration density (m²/s³), and the readings' noise: position (m), velocity (m/s).
    private static readonly double[] Q = [4.0, 0.5];
    private static readonly double[] PositionNoise = [0.05 * 0.05, 1.2 * 1.2];
    private static readonly double[] VelocityNoise = [0.5 * 0.5, 8.0 * 8.0];

    /// <summary>One mode's estimate on one axis: position, velocity and their covariance [[a, b], [b, c]].</summary>
    private struct Axis
    {
        public double P, V, A, B, C;
    }

    private readonly Axis[] modes = new Axis[4]; // [mode * 2 + axis]
    private readonly Axis[] mixed = new Axis[4];
    private double swimming = 0.5;
    private Vector2 measured;
    private double lastTime = double.NaN;

    /// <summary>The estimated position of the body, world sim units.</summary>
    public Vector2 Position { get; private set; }

    /// <summary>The estimated velocity of the body, world sim/s.</summary>
    public Vector2 Velocity { get; private set; }

    /// <summary>How likely the creature is thrashing rather than swimming (0 to 1).</summary>
    public float Thrashing => (float)(1.0 - swimming);

    /// <summary>From the last reading to the estimated position: what the lead adds to the point it aims at.</summary>
    public Vector2 Offset => Position - measured;

    /// <summary>
    /// The velocity to lead: what a latched creature clings to (the game's weld), else <paramref name="driven"/>, the
    /// velocity its AI drives its body at (the collider's). Its limbs swing about that as it swims: the journal's traces of
    /// 31 free creatures (2026-12-17) put the main limb 0.93 m/s off the collider for the median one and 2.3 m/s at the
    /// 90th percentile, about 2 Hz, and replayed through this tracker, leading by the collider instead of the estimate cut
    /// the error 0.5 s ahead from 0.24 to 0.14 m at the median and from 2.8 to 2.6 m at the 90th percentile. The estimate
    /// still gives the position: the point the aim starts from, its swing smoothed.
    /// </summary>
    public Vector2 LeadVelocity(bool latched, Vector2 carrier, Vector2 driven) => latched ? carrier : driven;

    /// <summary>Feeds the body's <paramref name="position"/> and the <paramref name="velocity"/> the game reports, at <paramref name="now"/>.</summary>
    public void Observe(Vector2 position, Vector2 velocity, double now)
    {
        double dt = now - lastTime;
        if (double.IsNaN(lastTime) || dt > MaxGap || dt < 0 || Vector2.Distance(position, Position + Velocity * (float)Math.Max(dt, 0)) > JumpMetres)
        {
            Restart(position, velocity, now);
            return;
        }
        if (dt < 1e-4)
        {
            return;
        }
        double ticks = dt * 60.0;
        double toThrash = 1.0 - Math.Pow(1.0 - ToThrash, ticks), toSwim = 1.0 - Math.Pow(1.0 - ToSwim, ticks);
        double thrashing = 1.0 - swimming;
        // Mixing: the chance each mode was the last one given each is the next.
        double predictedSwim = swimming * (1.0 - toThrash) + thrashing * toSwim;
        double predictedThrash = 1.0 - predictedSwim;
        double swimFromSwim = swimming * (1.0 - toThrash) / predictedSwim, thrashFromSwim = swimming * toThrash / predictedThrash;
        double swimLikelihood = 0.0, thrashLikelihood = 0.0;
        for (int axis = 0; axis < 2; axis++)
        {
            Mix(axis, 0, swimFromSwim);
            Mix(axis, 1, thrashFromSwim);
            double z = axis == 0 ? position.X : position.Y, zv = axis == 0 ? velocity.X : velocity.Y;
            swimLikelihood += Update(ref mixed[axis], 0, dt, z, zv);
            thrashLikelihood += Update(ref mixed[2 + axis], 1, dt, z, zv);
            (modes[axis], modes[2 + axis]) = (mixed[axis], mixed[2 + axis]);
        }
        double top = Math.Max(swimLikelihood, thrashLikelihood);
        double swimWeight = predictedSwim * Math.Exp(swimLikelihood - top), thrashWeight = predictedThrash * Math.Exp(thrashLikelihood - top);
        swimming = Math.Clamp(swimWeight / (swimWeight + thrashWeight), 1e-6, 1.0 - 1e-6);
        Combine();
        measured = position;
        lastTime = now;
    }

    /// <summary>Forgets the history (the target changed).</summary>
    public void Reset() => lastTime = double.NaN;

    /// <summary>The estimate a mode starts its step from: the modes' estimates weighed by the chance each came before it.</summary>
    private void Mix(int axis, int mode, double fromSwim)
    {
        Axis s = modes[axis], t = modes[2 + axis];
        double fromThrash = 1.0 - fromSwim;
        double p = fromSwim * s.P + fromThrash * t.P, v = fromSwim * s.V + fromThrash * t.V;
        double sp = s.P - p, sv = s.V - v, tp = t.P - p, tv = t.V - v;
        mixed[mode * 2 + axis] = new Axis
        {
            P = p,
            V = v,
            A = fromSwim * (s.A + sp * sp) + fromThrash * (t.A + tp * tp),
            B = fromSwim * (s.B + sp * sv) + fromThrash * (t.B + tp * tv),
            C = fromSwim * (s.C + sv * sv) + fromThrash * (t.C + tv * tv),
        };
    }

    /// <summary>One mode's Kalman step on one axis (constant velocity, white acceleration); returns the reading's log-likelihood.</summary>
    private static double Update(ref Axis e, int mode, double dt, double z, double zv)
    {
        double q = Q[mode];
        // Predict: F = [[1, dt], [0, 1]], plus the white-acceleration noise q·[[dt³/3, dt²/2], [dt²/2, dt]].
        double p = e.P + e.V * dt, v = e.V;
        double a = e.A + 2.0 * e.B * dt + e.C * dt * dt + q * dt * dt * dt / 3.0;
        double b = e.B + e.C * dt + q * dt * dt / 2.0;
        double c = e.C + q * dt;
        // Update with the reading [z, zv]: S = P + R, K = P S⁻¹.
        double s11 = a + PositionNoise[mode], s12 = b, s22 = c + VelocityNoise[mode];
        double det = s11 * s22 - s12 * s12;
        double i11 = s22 / det, i12 = -s12 / det, i22 = s11 / det;
        double y1 = z - p, y2 = zv - v;
        double k11 = a * i11 + b * i12, k12 = a * i12 + b * i22, k21 = b * i11 + c * i12, k22 = b * i12 + c * i22;
        e.P = p + k11 * y1 + k12 * y2;
        e.V = v + k21 * y1 + k22 * y2;
        double na = (1 - k11) * a - k12 * b, nb = (1 - k11) * b - k12 * c, nc = -k21 * b + (1 - k22) * c;
        (e.A, e.B, e.C) = (na, nb, nc);
        return -0.5 * (y1 * (i11 * y1 + i12 * y2) + y2 * (i12 * y1 + i22 * y2)) - 0.5 * Math.Log(4.0 * Math.PI * Math.PI * det);
    }

    private void Combine()
    {
        double thrashing = 1.0 - swimming;
        Position = new Vector2((float)(swimming * modes[0].P + thrashing * modes[2].P), (float)(swimming * modes[1].P + thrashing * modes[3].P));
        Velocity = new Vector2((float)(swimming * modes[0].V + thrashing * modes[2].V), (float)(swimming * modes[1].V + thrashing * modes[3].V));
    }

    private void Restart(Vector2 position, Vector2 velocity, double now)
    {
        for (int mode = 0; mode < 2; mode++)
        {
            modes[mode * 2] = new Axis { P = position.X, V = velocity.X, A = 1.0, C = 4.0 };
            modes[mode * 2 + 1] = new Axis { P = position.Y, V = velocity.Y, A = 1.0, C = 4.0 };
        }
        (swimming, Position, Velocity, measured, lastTime) = (0.5, position, velocity, position, now);
    }
}
