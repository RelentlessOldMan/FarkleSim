namespace FarkleSim;

// Exact single-turn solver: maximize the expected points banked this turn.
//
// State between rolls: (t, n) = points accumulated this turn, dice you would roll next.
// After keeping dice that leave 0 dice, you have "hot dice" and n becomes 6 again.
//
//     W(t, n) = max( t          if banking is allowed,
//                    R(t, n) )  value of rolling
//     R(t, n) = sum over rolls of P(roll) * max over legal keeps of W(t + score, n - kept)
//               (a Farkle roll is worth 0)
//
// Every keep adds at least 50 points, so W at t only depends on larger t: the table is filled from a high cap
// downward (backward induction) and the answer is exact up to the cap. Above the cap we assume you bank,
// which is checked to be harmless (results don't move with the cap).
public sealed class Solver
{
    public const int Step = 50;
    public readonly Scoring Sc;
    public readonly int Cap, N, MinBank;
    public readonly double[,] W, R; // [t / Step, n]

    public Solver(Scoring sc, int cap = 30000, int minBank = 0)
    {
        Sc = sc; Cap = cap; N = cap / Step; MinBank = minBank;
        W = new double[N + 1, 7];
        R = new double[N + 1, 7];
        for (int i = N; i >= 0; i--)
        {
            int t = i * Step;
            for (int n = 1; n <= 6; n++)
            {
                double r = 0;
                foreach (var roll in sc.Rolls[n])
                {
                    if (roll.Opts.Length == 0) continue;
                    double best = double.NegativeInfinity;
                    foreach (var o in roll.Opts) best = Math.Max(best, Value(i + o.Score / Step, n - o.K));
                    r += roll.P * best;
                }
                R[i, n] = r;
                W[i, n] = i == N ? t : CanBank(t) ? Math.Max(t, r) : r;
            }
        }
    }

    public bool CanBank(int t) => t > 0 && t >= MinBank;

    public double Value(int i, int n) => i >= N ? i * Step : W[i, n == 0 ? 6 : n];

    public double TurnEv => R[0, 6];

    // With t points and n dice to roll next (0 or 6 means hot dice), is banking optimal?
    public bool ShouldBank(int t, int n)
    {
        int i = t / Step;
        return i >= N || (CanBank(t) && t >= R[i, n == 0 ? 6 : n]);
    }

    // Best keep for this roll; on a tie, keep fewer dice.
    public Keep BestKeep(int t, int n, Keep[] opts)
    {
        int i = t / Step;
        var best = opts[0];
        double bv = Value(i + best.Score / Step, n - best.K);
        foreach (var o in opts)
        {
            double v = Value(i + o.Score / Step, n - o.K);
            if (v > bv) { best = o; bv = v; }
        }
        return best;
    }

    // Every keep for this roll with its value (played perfectly afterwards), best first.
    public List<(double V, Keep Keep)> Ranked(int t, int n, Keep[] opts) =>
        opts.Select(o => (Value(t / Step + o.Score / Step, n - o.K), o)).OrderByDescending(x => x.Item1).ToList();

    // Exact expected value of any strategy (no simulation noise), as a table like W. [0, 6] = start of a turn.
    public static double[,] Evaluate(IPolicy p, Scoring sc, int cap = 30000, int minBank = 0)
    {
        int top = cap / Step;
        var v = new double[top + 1, 7];
        double V(int i, int n) => i >= top ? i * Step : v[i, n == 0 ? 6 : n];
        for (int i = top - 1; i >= 0; i--)
        {
            int t = i * Step;
            for (int n = 1; n <= 6; n++)
            {
                if (t > 0 && t >= minBank && p.Bank(t, n)) { v[i, n] = t; continue; }
                double r = 0;
                foreach (var roll in sc.Rolls[n])
                    if (roll.Opts.Length > 0)
                    {
                        var k = p.Choose(t, n, roll.Code, roll.Opts);
                        r += roll.P * V(i + k.Score / Step, n - k.K);
                    }
                v[i, n] = r;
            }
        }
        return v;
    }

    public static double TurnValue(IPolicy p, Scoring sc, int cap = 30000, int minBank = 0) =>
        Evaluate(p, sc, cap, minBank)[0, 6];
}
